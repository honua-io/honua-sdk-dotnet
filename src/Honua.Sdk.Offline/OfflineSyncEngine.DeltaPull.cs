// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

public sealed partial class OfflineSyncEngine
{
    private const int MaxDeltaWindows = 1_000;
    private const int GeoServicesInvalidReplicaCode = 1003;

    private async Task<OfflineSyncCheckpoint?> TryDeltaPullSourceAsync(
        SourcePullContext context,
        CancellationToken cancellationToken)
    {
        if (_replicaClient is null ||
            string.IsNullOrWhiteSpace(context.Source.Source.Locator.ServiceId) ||
            context.Source.Source.Locator.LayerId is not { } layerId)
        {
            return null;
        }

        var checkpoint = await _checkpointStore
            .GetCheckpointAsync(context.Request.PackageId, context.Request.SourceId, cancellationToken)
            .ConfigureAwait(false);
        if (checkpoint is not { ReplicaId: { } replicaId, ServerGen: { } startingGen } ||
            string.IsNullOrWhiteSpace(replicaId))
        {
            return null;
        }

        var serviceId = context.Source.Source.Locator.ServiceId;
        try
        {
            var finalGen = await PullDeltaWindowsAsync(context, new ReplicaCursor(serviceId, layerId, replicaId, startingGen), cancellationToken)
                .ConfigureAwait(false);
            return checkpoint with
            {
                RecordedAtUtc = _options.Clock.GetUtcNow(),
                PulledFeatureCount = context.Progress.StoredFeatureCount,
                ServerGen = finalGen,
            };
        }
        catch (Exception ex) when (IsExpiredOrUnsupportedReplica(ex))
        {
            return null;
        }
    }

    private async Task<long> PullDeltaWindowsAsync(
        SourcePullContext context,
        ReplicaCursor cursor,
        CancellationToken cancellationToken)
    {
        var currentGen = cursor.ServerGen;
        for (var window = 0; window < MaxDeltaWindows; window++)
        {
            var result = await _replicaClient!
                .ExtractChangesAsync(cursor.ServiceId, cursor.ReplicaId, currentGen.ToString(CultureInfo.InvariantCulture), cancellationToken)
                .ConfigureAwait(false);
            if (result.ExceededTransferLimit && result.ServerGen <= currentGen)
            {
                throw new ReplicaSyncException(
                    $"Replica '{cursor.ReplicaId}' reported more changes without advancing past generation {currentGen}.");
            }

            await ApplyLayerDeltaAsync(context, FindLayerDelta(result, cursor.LayerId), cancellationToken).ConfigureAwait(false);
            currentGen = result.ServerGen;
            if (!result.ExceededTransferLimit)
            {
                return currentGen;
            }
        }

        throw new ReplicaSyncException($"Replica '{cursor.ReplicaId}' exceeded {MaxDeltaWindows} delta pull windows.");
    }

    private async Task ApplyLayerDeltaAsync(
        SourcePullContext context,
        LayerChangeSet? changes,
        CancellationToken cancellationToken)
    {
        if (changes is null)
        {
            return;
        }

        await ProtectLocalEditsAsync(context, cancellationToken).ConfigureAwait(false);
        var upserts = ParseDeltaFeatures(changes);
        if (upserts.Count > 0)
        {
            var page = new FeatureQueryResult
            {
                ProviderName = context.Source.Source.CanonicalProtocol,
                Features = upserts,
                NumberReturned = upserts.Count,
            };
            var safePage = await WithholdEditedFeaturesAsync(context, page, cancellationToken).ConfigureAwait(false);
            await _featureStore.SaveFeaturesAsync(new OfflineFeaturePage
            {
                PackageId = context.Request.PackageId,
                SourceId = context.Request.SourceId,
                Source = context.Source.Source,
                Result = safePage,
                RefreshId = context.Progress.RefreshId,
            }, cancellationToken).ConfigureAwait(false);
            context.Progress.Store(safePage);
        }

        await ApplyDeltaDeletesAsync(context, changes.DeleteIds, cancellationToken).ConfigureAwait(false);
    }

    private async Task ApplyDeltaDeletesAsync(
        SourcePullContext context,
        IReadOnlyList<long>? deleteIds,
        CancellationToken cancellationToken)
    {
        if (deleteIds is not { Count: > 0 })
        {
            return;
        }

        await ProtectLocalEditsAsync(context, cancellationToken).ConfigureAwait(false);
        var allowedDeletes = deleteIds
            .Where(id => !context.Progress.IsProtected(FeatureIdentity.Of(context.Source, new OfflineFeatureKey { Id = id.ToString(CultureInfo.InvariantCulture), ObjectId = id })))
            .ToArray();
        if (allowedDeletes.Length > 0)
        {
            await _featureStore.DeleteFeaturesAsync(
                context.Request.PackageId,
                context.Request.SourceId,
                allowedDeletes.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToArray(),
                allowedDeletes,
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static LayerChangeSet? FindLayerDelta(ExtractChangesResult result, int layerId)
        => result.LayerChanges.FirstOrDefault(layer => layer.LayerId == layerId);

    private static List<FeatureRecord> ParseDeltaFeatures(LayerChangeSet changes)
    {
        var records = new List<FeatureRecord>();
        AppendParsedFeatures(records, changes.AddFeaturesJson);
        AppendParsedFeatures(records, changes.UpdateFeaturesJson);
        return records;
    }

    private static readonly string[] ObjectIdFieldCandidates = ["OBJECTID", "objectid", "FID", "fid", "id"];

    private static void AppendParsedFeatures(List<FeatureRecord> target, IReadOnlyList<string>? payloads)
    {
        if (payloads is null)
        {
            return;
        }

        target.AddRange(payloads.Select(ParseDeltaFeature));
    }

    private static FeatureRecord ParseDeltaFeature(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (root.TryGetProperty("attributes", out var attrEl) && attrEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in attrEl.EnumerateObject())
            {
                attributes[prop.Name] = prop.Value.Clone();
            }
        }

        JsonElement? geometry = root.TryGetProperty("geometry", out var geomEl) && geomEl.ValueKind != JsonValueKind.Null
            ? geomEl.Clone()
            : null;
        return new FeatureRecord
        {
            Id = ExtractFeatureId(attributes),
            Attributes = attributes,
            Geometry = geometry,
        };
    }

    private static string? ExtractFeatureId(Dictionary<string, JsonElement> attributes)
    {
        foreach (var key in ObjectIdFieldCandidates)
        {
            if (attributes.TryGetValue(key, out var value))
            {
                return value.ValueKind switch
                {
                    JsonValueKind.Number => value.GetRawText(),
                    JsonValueKind.String => value.GetString(),
                    _ => null,
                };
            }
        }

        return null;
    }

    private static bool IsExpiredOrUnsupportedReplica(Exception exception) => exception switch
    {
        NotSupportedException => true,
        ReplicaSyncException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Gone } => true,
        ReplicaSyncException { ServerErrorCode: 404 or 410 or GeoServicesInvalidReplicaCode } => true,
        _ => false,
    };

    private readonly record struct ReplicaCursor(string ServiceId, int LayerId, string ReplicaId, long ServerGen);
}
