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
        var progress = new SourcePullProgress(source);
        var state = await BeginStateAsync(manifest.PackageId, source.SourceId, cancellationToken).ConfigureAwait(false);
        try
        {
            LogSourcePhase(_logger, manifest.PackageId, source.SourceId, OfflineSyncPhase.Pulling);
            await SaveStateAsync(state with { Phase = OfflineSyncPhase.Pulling }, cancellationToken).ConfigureAwait(false);
            var checkpoint = await _checkpointStore.GetCheckpointAsync(manifest.PackageId, source.SourceId, cancellationToken).ConfigureAwait(false);
            var request = OfflineDownloadPlanner.CreateRequest(manifest, source, checkpoint);

            await PullSourcePagesAsync(
                new SourcePullContext(manifest.PackageId, source, request, progress),
                cancellationToken).ConfigureAwait(false);

            await _checkpointStore.SaveCheckpointAsync(new OfflineSyncCheckpoint
            {
                PackageId = manifest.PackageId,
                SourceId = source.SourceId,
                // Full-refresh pull has no server-advanced sync token; keep SyncToken null.
                SyncToken = null,
                PulledFeatureCount = progress.StoredFeatureCount,
            }, cancellationToken).ConfigureAwait(false);

            await SaveStateAsync(ToCompleted(state), cancellationToken).ConfigureAwait(false);
            LogPullSourceCompleted(_logger, manifest.PackageId, source.SourceId, progress.StoredFeatureCount);
            return new SourcePullOutcome(progress.StoredPageCount, progress.StoredFeatureCount, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var failure = CreatePullFailure(manifest.PackageId, source.SourceId, ex);
            await SaveStateAsync(ToFailed(state, failure.Reason), cancellationToken).ConfigureAwait(false);
            return new SourcePullOutcome(progress.StoredPageCount, progress.StoredFeatureCount, failure);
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
        var query = context.Request.Query;
        var pages = _queryClient.QueryPagesAsync(query, cancellationToken).TakeRequestedAsync(query, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            context.Progress.Receive(page);
            var pageToStore = await RemoveUnsentFeaturesAsync(context, page, cancellationToken).ConfigureAwait(false);
            await _featureStore.SaveFeaturesAsync(new OfflineFeaturePage
            {
                PackageId = context.PackageId,
                SourceId = context.Source.SourceId,
                Source = context.Source.Source,
                Result = pageToStore,
                SyncToken = context.Request.LastSyncToken,
            }, cancellationToken).ConfigureAwait(false);
            context.Progress.Store(pageToStore);
        }

        context.Progress.EnsureComplete();
    }

    private async Task<FeatureQueryResult> RemoveUnsentFeaturesAsync(
        SourcePullContext context,
        FeatureQueryResult page,
        CancellationToken cancellationToken)
    {
        var unsentEdits = await _changeJournal.GetUnsentAsync(context.PackageId, cancellationToken).ConfigureAwait(false);
        var unsentFeatures = unsentEdits.SelectMany(FeatureIdentity.Of).ToHashSet();
        var features = page.Features
            .Where(feature => !unsentFeatures.Overlaps(FeatureIdentity.Of(context.Source, feature, page.ObjectIdFieldName)))
            .ToArray();
        return features.Length == page.Features.Count
            ? page
            : page with { Features = features, NumberReturned = features.Length };
    }

    private readonly record struct SourcePullContext(
        string PackageId,
        OfflineSourceDescriptor Source,
        OfflineDownloadRequest Request,
        SourcePullProgress Progress);

    private readonly record struct SourcePullOutcome(
        int StoredPageCount,
        int StoredFeatureCount,
        OfflineSyncFailure? Failure);
}
