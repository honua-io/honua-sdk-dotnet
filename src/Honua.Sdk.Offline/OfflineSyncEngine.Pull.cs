// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

public sealed partial class OfflineSyncEngine
{
    /// <summary>Performs a full-refresh pull of remote feature pages into the local feature store; use <see cref="ReplicaSyncClient"/> for server-driven delta sync.</summary>
    public async Task<OfflinePullResult> PullAsync(OfflinePackageManifest manifest, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.PackageId);

        var failures = new List<OfflineSyncFailure>();
        var storedPageCount = 0;
        var storedFeatureCount = 0;

        LogPullStarted(_logger, manifest.PackageId, manifest.Sources.Count);

        foreach (var source in manifest.Sources)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(source.SourceId);
            cancellationToken.ThrowIfCancellationRequested();

            var sourceResult = await PullSourceAsync(manifest, source, cancellationToken).ConfigureAwait(false);
            storedPageCount += sourceResult.StoredPageCount;
            storedFeatureCount += sourceResult.StoredFeatureCount;
            if (sourceResult.Failure is { } failure)
            {
                failures.Add(failure);
            }
        }

        return new OfflinePullResult
        {
            PackageId = manifest.PackageId,
            PlannedSourceCount = manifest.Sources.Count,
            StoredPageCount = storedPageCount,
            StoredFeatureCount = storedFeatureCount,
            Failures = failures,
        };
    }

    private async Task<SourcePullOutcome> PullSourceAsync(
        OfflinePackageManifest manifest,
        OfflineSourceDescriptor source,
        CancellationToken cancellationToken)
    {
        var counts = new PullPageCounts();
        try
        {
            LogSourcePhase(_logger, manifest.PackageId, source.SourceId, OfflineSyncPhase.Pulling);
            await SaveStateAsync(manifest.PackageId, source.SourceId, OfflineSyncPhase.Pulling, null, cancellationToken).ConfigureAwait(false);
            var checkpoint = await _checkpointStore.GetCheckpointAsync(manifest.PackageId, source.SourceId, cancellationToken).ConfigureAwait(false);
            var request = OfflineDownloadPlanner.CreateRequest(manifest, source, checkpoint);

            await PullSourcePagesAsync(
                new SourcePullContext(manifest.PackageId, source, request, counts),
                cancellationToken).ConfigureAwait(false);

            await _checkpointStore.SaveCheckpointAsync(new OfflineSyncCheckpoint
            {
                PackageId = manifest.PackageId,
                SourceId = source.SourceId,
                // Full-refresh pull has no server-advanced sync token; keep SyncToken null.
                SyncToken = null,
                PulledFeatureCount = counts.StoredFeatureCount,
            }, cancellationToken).ConfigureAwait(false);

            LogPullSourceCompleted(_logger, manifest.PackageId, source.SourceId, counts.StoredFeatureCount);
            return new SourcePullOutcome(counts.StoredPageCount, counts.StoredFeatureCount, null);
        }
        catch (Exception ex) when (IsRetryableSyncException(ex))
        {
            var diagnostic = FormatException(ex);
            LogPullSourceRetryableFailure(_logger, ex, manifest.PackageId, source.SourceId);
            await SaveStateAsync(manifest.PackageId, source.SourceId, OfflineSyncPhase.Failed, diagnostic, cancellationToken).ConfigureAwait(false);
            return new SourcePullOutcome(counts.StoredPageCount, counts.StoredFeatureCount, CreateRetryablePullFailure(manifest.PackageId, source.SourceId, diagnostic));
        }
        catch (InvalidOperationException ex)
        {
            // Record provider auto-pagination safety-limit failures per source rather than aborting remaining sources.
            var diagnostic = FormatException(ex);
            LogPullSourceFatalFailure(_logger, ex, manifest.PackageId, source.SourceId);
            await SaveStateAsync(manifest.PackageId, source.SourceId, OfflineSyncPhase.Failed, diagnostic, cancellationToken).ConfigureAwait(false);
            return new SourcePullOutcome(counts.StoredPageCount, counts.StoredFeatureCount, CreateFatalPullFailure(manifest.PackageId, source.SourceId, diagnostic));
        }
    }

    private async Task PullSourcePagesAsync(SourcePullContext context, CancellationToken cancellationToken)
    {
        var remaining = context.Request.MaxFeatureCount;
        await foreach (var page in _queryClient.QueryPagesAsync(context.Request.Query, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var pageToStore = LimitPage(page, remaining);
            await _featureStore.SaveFeaturesAsync(new OfflineFeaturePage
            {
                PackageId = context.PackageId,
                SourceId = context.Source.SourceId,
                Source = context.Source.Source,
                Result = pageToStore,
                SyncToken = context.Request.LastSyncToken,
            }, cancellationToken).ConfigureAwait(false);

            context.Counts.StoredPageCount++;
            context.Counts.StoredFeatureCount += pageToStore.NumberReturned;

            if (remaining is not null)
            {
                remaining -= pageToStore.NumberReturned;
                if (remaining <= 0)
                {
                    break;
                }
            }
        }
    }

    private readonly record struct SourcePullContext(
        string PackageId,
        OfflineSourceDescriptor Source,
        OfflineDownloadRequest Request,
        PullPageCounts Counts);

    private sealed class PullPageCounts
    {
        public int StoredPageCount { get; set; }
        public int StoredFeatureCount { get; set; }
    }

    private static OfflineSyncFailure CreateRetryablePullFailure(string packageId, string sourceId, string reason)
        => new() { PackageId = packageId, SourceId = sourceId, Retryable = true, Reason = reason };

    private static OfflineSyncFailure CreateFatalPullFailure(string packageId, string sourceId, string reason)
        => new() { PackageId = packageId, SourceId = sourceId, Retryable = false, Reason = reason };

    private static FeatureQueryResult LimitPage(FeatureQueryResult page, int? remaining)
    {
        if (remaining is null || page.Features.Count <= remaining.Value)
        {
            return page;
        }

        var limitedFeatures = page.Features.Take(remaining.Value).ToArray();
        return page with
        {
            Features = limitedFeatures,
            NumberReturned = limitedFeatures.Length,
            HasMoreResults = true,
        };
    }

    private readonly record struct SourcePullOutcome(
        int StoredPageCount,
        int StoredFeatureCount,
        OfflineSyncFailure? Failure);
}
