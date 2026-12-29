// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Grpc.Conversion;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    /// <summary>Applies add, update, and delete edits to a feature layer over gRPC, reprojecting geometries that declare another CRS into the layer's.</summary>
    public async Task<Models.ApplyEditsResponse> ApplyEditsAsync(
        Models.ApplyEditsRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureHasEdits(request);
        var layerRequest = await ToLayerSpatialReferenceAsync(request, cancellationToken).ConfigureAwait(false);
        var protoRequest = ProtoAdapter.ToProtoApplyEditsRequest(layerRequest);
        return await ExecuteEditAsync(
            new UnaryRpcSpec<Proto.ApplyEditsResponse, Models.ApplyEditsResponse>(
                "ApplyEdits",
                (metadata, deadline, token) => _client.ApplyEditsAsync(protoRequest, metadata, deadline, token),
                ProtoAdapter.FromProtoApplyEditsResponse),
            request.IdempotencyKey,
            cancellationToken).ConfigureAwait(false);
    }

    private static void EnsureHasEdits(Models.ApplyEditsRequest request)
    {
        var hasDeletes = request.Deletes is { Count: > 0 } || request.DeleteGlobalIds is { Count: > 0 };
        if (!hasDeletes && request is { Adds: not { Count: > 0 }, Updates: not { Count: > 0 } })
        {
            throw new ArgumentException("At least one add, update, or delete edit is required.", nameof(request));
        }
    }

    /// <summary>Applies provider-neutral feature edits over gRPC.</summary>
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
        request.ThrowIfValidateOnly("gRPC shared edits");
        request.ThrowIfSession("gRPC shared edits");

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
            Adds = request.Adds.Select(ToGrpcAddFeature).ToList(),
            Updates = request.Updates.Select(ToGrpcUpdateFeature).ToList(),
            Deletes = ResolveDeleteObjectIds(request),
            RollbackOnFailure = request.RollbackOnFailure,
            ForceWrite = request.ForceWrite,
        };
    }

    internal static Models.Feature ToGrpcAddFeature(FeatureEditFeature feature)
    {
        ArgumentNullException.ThrowIfNull(feature);
        return ToGrpcEditFeature(feature, ResolveOptionalObjectId(feature));
    }

    internal static Models.Feature ToGrpcUpdateFeature(FeatureEditFeature feature)
    {
        ArgumentNullException.ThrowIfNull(feature);
        if (feature.Geometry is { ValueKind: JsonValueKind.Null })
        {
            throw new NotSupportedException("gRPC feature updates cannot clear a geometry.");
        }

        return ToGrpcEditFeature(feature, RequireObjectId(feature));
    }

    private static Models.Feature ToGrpcEditFeature(FeatureEditFeature feature, long objectId) => new()
    {
        Id = objectId,
        Attributes = feature.Attributes.ToDictionary(
            kvp => kvp.Key,
            kvp => ProtoAdapter.ToEditAttributeValue(kvp.Value)),
        Geometry = ToGrpcGeometry(feature.Geometry),
    };

    private static long ResolveOptionalObjectId(FeatureEditFeature feature)
        => TryParseObjectId(feature, out var objectId) ? objectId : 0;

    private static long RequireObjectId(FeatureEditFeature feature)
        => TryParseObjectId(feature, out var objectId)
            ? objectId
            : throw new ArgumentException("gRPC feature updates require a numeric feature ID or object ID.");

    private static bool TryParseObjectId(FeatureEditFeature feature, out long objectId)
    {
        if (feature.ObjectId.HasValue)
        {
            objectId = feature.ObjectId.Value;
            return true;
        }

        if (!string.IsNullOrWhiteSpace(feature.Id) &&
            long.TryParse(feature.Id, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out objectId))
        {
            return true;
        }

        objectId = 0;
        return false;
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
        if (geometry is null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined })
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
