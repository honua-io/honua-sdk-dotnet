// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Grpc.Conversion;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    /// <inheritdoc />
    public Task<Models.ApplyEditsResponse> ApplyEditsAsync(
        Models.ApplyEditsRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var protoRequest = ProtoAdapter.ToProtoApplyEditsRequest(request);
        return ExecuteUnaryAsync(
            new UnaryRpcSpec<Proto.ApplyEditsResponse, Models.ApplyEditsResponse>(
                "ApplyEdits",
                (metadata, deadline, token) => _client.ApplyEditsAsync(protoRequest, metadata, deadline, token),
                ProtoAdapter.FromProtoApplyEditsResponse),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<FeatureEditResponse> ApplyEditsAsync(
        FeatureEditRequest request, CancellationToken cancellationToken = default)
    {
        var response = await ApplyEditsAsync(BuildGrpcEditRequest(request), cancellationToken).ConfigureAwait(false);
        return ToFeatureEditResponse(response);
    }

    /// <summary>Applies shared feature edits over gRPC using the caller's durable replay key.</summary>
    public async Task<FeatureEditResponse> ApplyIdempotentEditsAsync(
        FeatureEditRequest request, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        var edits = BuildGrpcEditRequest(request) with { IdempotencyKey = idempotencyKey };
        var response = await ApplyEditsAsync(edits, cancellationToken).ConfigureAwait(false);
        return ToFeatureEditResponse(response);
    }

    private static Models.ApplyEditsRequest BuildGrpcEditRequest(FeatureEditRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Patches.Count > 0)
        {
            throw new NotSupportedException("gRPC shared edits do not support JSON Merge Patch operations.");
        }

        if (string.IsNullOrWhiteSpace(request.Source.ServiceId))
        {
            throw new ArgumentException("A service ID is required for gRPC feature edits.", nameof(request));
        }

        if (!request.Source.LayerId.HasValue)
        {
            throw new ArgumentException("A layer ID is required for gRPC feature edits.", nameof(request));
        }

        return new Models.ApplyEditsRequest
        {
            ServiceId = request.Source.ServiceId,
            LayerId = request.Source.LayerId.Value,
            Adds = request.Adds.Select(feature => ToGrpcEditFeature(feature, requireObjectId: false)).ToList(),
            Updates = request.Updates.Select(feature => ToGrpcEditFeature(feature, requireObjectId: true)).ToList(),
            Deletes = ResolveDeleteObjectIds(request),
            RollbackOnFailure = request.RollbackOnFailure,
            ForceWrite = request.ForceWrite,
        };
    }

    private static Models.Feature ToGrpcEditFeature(FeatureEditFeature feature, bool requireObjectId)
    {
        ArgumentNullException.ThrowIfNull(feature);

        return new Models.Feature
        {
            Id = ResolveObjectId(feature, requireObjectId),
            Attributes = feature.Attributes.ToDictionary(
                kvp => kvp.Key,
                kvp => ProtoAdapter.UnwrapJsonValue(kvp.Value)),
            Geometry = ToGrpcGeometry(feature.Geometry),
        };
    }

    private static long ResolveObjectId(FeatureEditFeature feature, bool required)
    {
        if (feature.ObjectId.HasValue)
        {
            return feature.ObjectId.Value;
        }

        if (!string.IsNullOrWhiteSpace(feature.Id) &&
            long.TryParse(feature.Id, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var objectId))
        {
            return objectId;
        }

        if (required)
        {
            throw new ArgumentException("gRPC feature updates require a numeric feature ID or object ID.");
        }

        return 0;
    }

    private static List<long> ResolveDeleteObjectIds(FeatureEditRequest request)
    {
        var objectIds = new List<long>(request.DeleteObjectIds);
        foreach (var id in request.DeleteIds)
        {
            if (!long.TryParse(id, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var objectId))
            {
                throw new ArgumentException("gRPC feature deletes require numeric feature IDs.", nameof(request));
            }

            objectIds.Add(objectId);
        }

        return objectIds;
    }

    private static IReadOnlyDictionary<string, object?>? ToGrpcGeometry(JsonElement? geometry)
    {
        if (!geometry.HasValue)
        {
            return null;
        }

        if (ProtoAdapter.UnwrapJsonValue(geometry.Value) is IReadOnlyDictionary<string, object?> dictionary)
        {
            return dictionary;
        }

        throw new ArgumentException("gRPC feature edit geometry must be a JSON object.");
    }

    private FeatureEditResponse ToFeatureEditResponse(Models.ApplyEditsResponse response)
    {
        return new FeatureEditResponse
        {
            ProviderName = ProviderName,
            AddResults = response.AddResults.Select(ToFeatureEditResult).ToList(),
            UpdateResults = response.UpdateResults.Select(ToFeatureEditResult).ToList(),
            DeleteResults = response.DeleteResults.Select(ToFeatureEditResult).ToList(),
            Error = response.Error is not null ? ToFeatureEditError(response.Error) : null,
        };
    }

    private static FeatureEditResult ToFeatureEditResult(Models.EditResult result)
    {
        var id = result.ObjectId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new FeatureEditResult
        {
            Id = id,
            ObjectId = result.ObjectId,
            Succeeded = result.Success,
            Error = result.Error is not null ? ToFeatureEditError(result.Error) : null,
        };
    }

    private static FeatureEditError ToFeatureEditError(Models.EditError error)
    {
        return new FeatureEditError
        {
            Code = error.Code,
            Message = error.Message,
        };
    }
}
