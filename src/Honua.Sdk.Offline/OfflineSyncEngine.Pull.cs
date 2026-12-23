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
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var failure = CreatePullFailure(manifest.PackageId, source.SourceId, ex);
            await SaveStateAsync(manifest.PackageId, source.SourceId, OfflineSyncPhase.Failed, failure.Reason, cancellationToken).ConfigureAwait(false);
            return new SourcePullOutcome(counts.StoredPageCount, counts.StoredFeatureCount, failure);
        }
    }

    private OfflineSyncFailure CreatePullFailure(string packageId, string sourceId, Exception exception)
    {
        var retryable = IsRetryableSyncException(exception);
        if (retryable)
        {
            LogPullSourceRetryableFailure(_logger, exception, packageId, sourceId);
        }
        else
        {
            LogPullSourceFatalFailure(_logger, exception, packageId, sourceId);
        }

        return new OfflineSyncFailure
        {
            PackageId = packageId,
            SourceId = sourceId,
            Retryable = retryable,
            Reason = FormatException(exception),
        };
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
