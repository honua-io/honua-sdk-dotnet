// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

public sealed partial class ReplicaSyncClient
{
    private const long MinUnixTimeMilliseconds = -62135596800000L;
    private const long MaxUnixTimeMilliseconds = 253402300799999L;

    /// <summary>Queries the owner-scoped read-only resolution receipt for a specific held conflict.</summary>
    public async Task<ReplicaConflictReceipt> GetConflictReceiptAsync(
        ReplicaConflictReceiptRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateServiceId(request.ServiceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ReplicaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ConflictId);

        var serviceSegment = HonuaPathSegment.Escape(request.ServiceId, nameof(request.ServiceId));
        var replicaSegment = HonuaPathSegment.Escape(request.ReplicaId, nameof(request.ReplicaId));
        var conflictSegment = HonuaPathSegment.Escape(request.ConflictId, nameof(request.ConflictId));
        var url = $"rest/services/{serviceSegment}/FeatureServer/replicas/{replicaSegment}/conflicts/{conflictSegment}?f=json";

        using var get = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Relative));
        using var response = await SendAsync(get, url, cancellationToken).ConfigureAwait(false);
        return ReadConflictReceipt(response.RootElement, request);
    }

    private static ReplicaConflictReceipt ReadConflictReceipt(
        JsonElement root,
        ReplicaConflictReceiptRequest request)
    {
        if (!HasUniqueProperties(root) ||
            !Matches(root, "conflictId", request.ConflictId) ||
            !Matches(root, "replicaID", request.ReplicaId) ||
            ReadNumber(root, "layerId") is not long layerId || layerId < 0 || layerId > int.MaxValue ||
            ReadNumber(root, "objectId") is not long objectId || objectId < 0)
        {
            throw new ReplicaSyncException("Replica conflict receipt did not confirm the requested conflict identity.");
        }

        var status = ReadConflictStatus(root);
        var detectedAt = ReadRequiredTimestamp(root, "detectedAt");
        var resolvedAt = ReadOptionalResolvedTimestamp(root, status);
        var resolvedGeneration = ReadOptionalResolvedGeneration(root, status);

        return new ReplicaConflictReceipt
        {
            ConflictId = request.ConflictId,
            ReplicaId = request.ReplicaId,
            LayerId = (int)layerId,
            ObjectId = objectId,
            Status = status,
            DetectedAt = detectedAt,
            ResolvedAt = resolvedAt,
            ResolvedServerGeneration = resolvedGeneration,
        };
    }

    private static ReplicaConflictReceiptStatus ReadConflictStatus(JsonElement root)
    {
        if (!root.TryGetProperty("status", out var statusElement) || statusElement.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("resolved", out var resolvedElement) ||
            resolvedElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new ReplicaSyncException("Replica conflict receipt did not confirm a valid resolution status.");
        }

        var status = statusElement.GetString() switch
        {
            "pending" => ReplicaConflictReceiptStatus.Pending,
            "resolved" => ReplicaConflictReceiptStatus.Resolved,
            "deferred" => ReplicaConflictReceiptStatus.Deferred,
            _ => throw new ReplicaSyncException("Replica conflict receipt reported an unrecognized status."),
        };

        var expectedResolved = status == ReplicaConflictReceiptStatus.Resolved;
        if (resolvedElement.GetBoolean() != expectedResolved)
        {
            throw new ReplicaSyncException("Replica conflict receipt status and resolved flag disagreed.");
        }

        return status;
    }

    private static DateTimeOffset ReadRequiredTimestamp(JsonElement root, string propertyName)
    {
        var epochMs = ReadNumber(root, propertyName);
        if (epochMs is null || epochMs.Value < MinUnixTimeMilliseconds || epochMs.Value > MaxUnixTimeMilliseconds)
        {
            throw new ReplicaSyncException($"Replica conflict receipt did not include a valid '{propertyName}' timestamp.");
        }

        return DateTimeOffset.FromUnixTimeMilliseconds(epochMs.Value);
    }

    private static DateTimeOffset? ReadOptionalResolvedTimestamp(JsonElement root, ReplicaConflictReceiptStatus status)
    {
        if (!root.TryGetProperty("resolvedAt", out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (status != ReplicaConflictReceiptStatus.Resolved)
        {
            throw new ReplicaSyncException("An unresolved conflict receipt must not report a resolvedAt timestamp.");
        }

        return ReadRequiredTimestamp(root, "resolvedAt");
    }

    private static long? ReadOptionalResolvedGeneration(JsonElement root, ReplicaConflictReceiptStatus status)
    {
        if (!root.TryGetProperty("resolvedServerGeneration", out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (status != ReplicaConflictReceiptStatus.Resolved ||
            element.ValueKind != JsonValueKind.Number ||
            !element.TryGetInt64(out var generation) ||
            generation < 0)
        {
            throw new ReplicaSyncException("Replica conflict receipt reported an invalid resolvedServerGeneration.");
        }

        return generation;
    }
}
