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

            try
            {
                LogSourcePhase(_logger, manifest.PackageId, source.SourceId, OfflineSyncPhase.Pulling);
                await SaveStateAsync(manifest.PackageId, source.SourceId, OfflineSyncPhase.Pulling, null, cancellationToken).ConfigureAwait(false);
                var checkpoint = await _checkpointStore.GetCheckpointAsync(manifest.PackageId, source.SourceId, cancellationToken).ConfigureAwait(false);
                var request = OfflineDownloadPlanner.CreateRequest(manifest, source, checkpoint);
                var remaining = request.MaxFeatureCount;
                var sourceFeatureCount = 0;

                await foreach (var page in _queryClient.QueryPagesAsync(request.Query, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var pageToStore = LimitPage(page, remaining);
                    await _featureStore.SaveFeaturesAsync(new OfflineFeaturePage
                    {
                        PackageId = manifest.PackageId,
                        SourceId = source.SourceId,
                        Source = source.Source,
                        Result = pageToStore,
                        SyncToken = request.LastSyncToken,
                    }, cancellationToken).ConfigureAwait(false);

                    storedPageCount++;
                    storedFeatureCount += pageToStore.NumberReturned;
                    sourceFeatureCount += pageToStore.NumberReturned;

                    if (remaining is null)
                    {
                        continue;
                    }

                    remaining -= pageToStore.NumberReturned;
                    if (remaining <= 0)
                    {
                        break;
                    }
                }

                await _checkpointStore.SaveCheckpointAsync(new OfflineSyncCheckpoint
                {
                    PackageId = manifest.PackageId,
                    SourceId = source.SourceId,
                    // Full-refresh pull has no server-advanced sync token; keep SyncToken null.
                    SyncToken = null,
                    PulledFeatureCount = sourceFeatureCount,
                }, cancellationToken).ConfigureAwait(false);

                LogPullSourceCompleted(_logger, manifest.PackageId, source.SourceId, sourceFeatureCount);
            }
            catch (Exception ex) when (IsRetryableSyncException(ex))
            {
                var diagnostic = FormatException(ex);
                LogPullSourceRetryableFailure(_logger, ex, manifest.PackageId, source.SourceId);
                await SaveStateAsync(manifest.PackageId, source.SourceId, OfflineSyncPhase.Failed, diagnostic, cancellationToken).ConfigureAwait(false);
                failures.Add(new OfflineSyncFailure
                {
                    PackageId = manifest.PackageId,
                    SourceId = source.SourceId,
                    Retryable = true,
                    Reason = diagnostic,
                });
            }
            catch (InvalidOperationException ex)
            {
                // Record provider auto-pagination safety-limit failures per source rather than aborting remaining sources.
                var diagnostic = FormatException(ex);
                LogPullSourceFatalFailure(_logger, ex, manifest.PackageId, source.SourceId);
                await SaveStateAsync(manifest.PackageId, source.SourceId, OfflineSyncPhase.Failed, diagnostic, cancellationToken).ConfigureAwait(false);
                failures.Add(new OfflineSyncFailure
                {
                    PackageId = manifest.PackageId,
                    SourceId = source.SourceId,
                    Retryable = false,
                    Reason = diagnostic,
                });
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
}
