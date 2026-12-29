// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    /// <summary>Applies provider-neutral feature edits to a FeatureServer layer.</summary>
    public Task<FeatureEditResponse> ApplyEditsAsync(
        FeatureEditRequest request, CancellationToken cancellationToken = default)
        => ApplySharedEditsAsync(request, idempotencyKey: null, cancellationToken);

    /// <summary>Applies provider-neutral feature edits with a key that lets the client and the caller send them again without applying them twice.</summary>
    public Task<FeatureEditResponse> ApplyIdempotentEditsAsync(
        FeatureEditRequest request, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        return ApplySharedEditsAsync(request, idempotencyKey, cancellationToken);
    }

    private async Task<FeatureEditResponse> ApplySharedEditsAsync(
        FeatureEditRequest request, string? idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.ThrowIfValidateOnly("GeoServices FeatureServer edits");
        ThrowIfUpdateClearsGeometry(request);
        var (serviceId, layerId) = GetEditSource(request);
        var objectIdField = await ResolveObjectIdFieldAsync(serviceId, layerId, request, cancellationToken).ConfigureAwait(false);
        var response = await ApplyEditsAsync(
            serviceId,
            layerId,
            BuildFeatureServerEditRequest(request, objectIdField) with { IdempotencyKey = idempotencyKey },
            cancellationToken).ConfigureAwait(false);

        return ToFeatureEditResponse(response);
    }

    // The server accepts a null geometry in applyEdits, reports success and keeps the stored geometry.
    private static void ThrowIfUpdateClearsGeometry(FeatureEditRequest request)
    {
        if (request.Updates.Any(update => update.Geometry is { ValueKind: JsonValueKind.Null }))
        {
            throw new NotSupportedException("GeoServices FeatureServer updates cannot clear a geometry.");
        }
    }

    private static (string ServiceId, int LayerId) GetEditSource(FeatureEditRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Source.ServiceId))
        {
            throw new ArgumentException("A service ID is required for FeatureServer edits.", nameof(request));
        }

        if (!request.Source.LayerId.HasValue)
        {
            throw new ArgumentException("A layer ID is required for FeatureServer edits.", nameof(request));
        }

        return (request.Source.ServiceId, request.Source.LayerId.Value);
    }

    private async Task<string?> ResolveObjectIdFieldAsync(
        string serviceId,
        int layerId,
        FeatureEditRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.Updates.Any(HasFeatureObjectId))
        {
            return null;
        }

        var key = (serviceId, layerId);
        if (_objectIdFieldCache.TryGetValue(key, out var cachedObjectIdField))
        {
            return cachedObjectIdField;
        }

        var layer = await GetLayerInfoAsync(serviceId, layerId, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(layer.ObjectIdField))
        {
            throw new HonuaFeatureServerException(
                "FeatureServer layer metadata does not expose an object ID field required for shared updates.",
                HonuaHttpFailure.FromClient(HonuaFailureKind.Configuration, "object_id_field_missing"));
        }

        _objectIdFieldCache.TryAdd(key, layer.ObjectIdField);
        return layer.ObjectIdField;
    }

    private static FeatureServerEditRequest BuildFeatureServerEditRequest(
        FeatureEditRequest request,
        string? objectIdField)
    {
        return new FeatureServerEditRequest
        {
            Adds = request.Adds.Select(feature => ToFeatureServerFeature(feature, objectIdField: null)).ToList(),
            Updates = request.Updates.Select(feature => ToFeatureServerFeature(feature, objectIdField)).ToList(),
            Deletes = ResolveDeleteObjectIds(request),
            RollbackOnFailure = request.RollbackOnFailure,
            ForceWrite = request.ForceWrite,
            GdbVersion = request.Session is { } session ? VersionOf(session) : null,
        };
    }

    private static string VersionOf(FeatureEditSession session)
    {
        var version = session.VersionName ?? session.BranchName;
        ArgumentException.ThrowIfNullOrWhiteSpace(version, nameof(session.VersionName));
        return version;
    }

    private static FeatureServerFeature ToFeatureServerFeature(FeatureEditFeature feature, string? objectIdField)
    {
        ArgumentNullException.ThrowIfNull(feature);

        var attributes = feature.Attributes.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone());
        if (!string.IsNullOrWhiteSpace(objectIdField))
        {
            AssignObjectIdAttribute(attributes, objectIdField, feature);
        }

        return new FeatureServerFeature
        {
            Attributes = attributes,
            Geometry = feature.Geometry.HasValue ? feature.Geometry.Value.Clone() : null,
        };
    }

    private static void AssignObjectIdAttribute(
        Dictionary<string, JsonElement> attributes,
        string objectIdField,
        FeatureEditFeature feature)
    {
        if (ResolveFeatureObjectId(feature) is not { } objectId)
        {
            return;
        }

        foreach (var (key, value) in feature.Attributes)
        {
            if (!string.Equals(key, objectIdField, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (value.ValueKind is not (JsonValueKind.Number or JsonValueKind.String) ||
                !long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var attributeId) ||
                attributeId != objectId)
            {
                throw new ArgumentException($"The {objectIdField} attribute must match the update's object ID.", nameof(feature));
            }

            attributes.Remove(key);
        }

        attributes[objectIdField] = JsonSerializer.SerializeToElement(objectId, FeatureServerJsonContext.Default.Int64);
    }

    private static List<long> ResolveDeleteObjectIds(FeatureEditRequest request)
    {
        var objectIds = new List<long>(request.DeleteObjectIds);
        foreach (var id in request.DeleteIds)
        {
            if (!long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var objectId))
            {
                throw new ArgumentException("FeatureServer feature deletes require numeric feature IDs.", nameof(request));
            }

            objectIds.Add(objectId);
        }

        return objectIds;
    }

    private static bool HasFeatureObjectId(FeatureEditFeature feature)
        => feature.ObjectId.HasValue || !string.IsNullOrWhiteSpace(feature.Id);

    private static long? ResolveFeatureObjectId(FeatureEditFeature feature)
    {
        if (feature.ObjectId.HasValue)
        {
            return feature.ObjectId.Value;
        }

        if (string.IsNullOrWhiteSpace(feature.Id))
        {
            return null;
        }

        if (long.TryParse(feature.Id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var objectId))
        {
            return objectId;
        }

        throw new ArgumentException("FeatureServer feature updates require numeric feature IDs.");
    }

    private FeatureEditResponse ToFeatureEditResponse(FeatureServerEditResponse response)
    {
        return new FeatureEditResponse
        {
            ProviderName = ProviderName,
            AddResults = (response.AddResults ?? []).Select(ToFeatureEditResult).ToList(),
            UpdateResults = (response.UpdateResults ?? []).Select(ToFeatureEditResult).ToList(),
            DeleteResults = (response.DeleteResults ?? []).Select(ToFeatureEditResult).ToList(),
        };
    }

    private static FeatureEditResult ToFeatureEditResult(FeatureServerEditResult result)
    {
        var id = result.ObjectId?.ToString(CultureInfo.InvariantCulture) ?? result.GlobalId;
        return new FeatureEditResult
        {
            Id = id,
            ObjectId = result.ObjectId,
            Succeeded = result.Success,
            Error = result.Error is not null ? ToFeatureEditError(result.Error) : null,
        };
    }

    private static FeatureEditError ToFeatureEditError(FeatureServerEditError error)
    {
        return new FeatureEditError
        {
            Code = error.Code,
            Message = error.Description ?? error.Message ?? "FeatureServer edit failed.",
        };
    }
}
