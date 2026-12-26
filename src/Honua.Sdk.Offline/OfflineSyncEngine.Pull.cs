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

        ValidateSources(manifest);
        LogPullStarted(_logger, manifest.PackageId, manifest.Sources.Count);

        foreach (var source in manifest.Sources)
        {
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

    private void ValidateSources(OfflinePackageManifest manifest)
    {
        var sourceIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in manifest.Sources)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(source.SourceId);
            if (!sourceIds.Add(source.SourceId))
            {
                throw new ArgumentException($"The manifest has more than one source '{source.SourceId}'.", nameof(manifest));
            }

            _queryClients.GetFor(source.Source.ToFeatureSource());
        }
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
            var request = OfflineDownloadPlanner.CreateRequest(manifest, source);
            var context = new SourcePullContext(source, request, progress);
            var deltaCheckpoint = await TryDeltaPullSourceAsync(context, cancellationToken).ConfigureAwait(false);
            if (deltaCheckpoint is null)
            {
                await PullSourcePagesAsync(context, cancellationToken).ConfigureAwait(false);
                await RemoveFeaturesDeletedOnServerAsync(context, cancellationToken).ConfigureAwait(false);
                deltaCheckpoint = new OfflineSyncCheckpoint
                {
                    PackageId = manifest.PackageId,
                    SourceId = source.SourceId,
                    PulledFeatureCount = progress.StoredFeatureCount,
                };
            }

            await _checkpointStore.SaveCheckpointAsync(deltaCheckpoint, cancellationToken).ConfigureAwait(false);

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
        var pages = _queryClients.GetFor(query.Source)
            .QueryPagesAsync(query, cancellationToken)
            .TakeRequestedAsync(query, cancellationToken);
        await ProtectLocalEditsAsync(context, cancellationToken).ConfigureAwait(false);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            context.Progress.Receive(page);
            var pageToStore = await WithholdEditedFeaturesAsync(context, page, cancellationToken).ConfigureAwait(false);
            await _featureStore.SaveFeaturesAsync(new OfflineFeaturePage
            {
                PackageId = context.Request.PackageId,
                SourceId = context.Request.SourceId,
                Source = context.Source.Source,
                Result = pageToStore,
                RefreshId = context.Progress.RefreshId,
            }, cancellationToken).ConfigureAwait(false);
            context.Progress.Store(pageToStore);
        }

        context.Progress.EnsureComplete();
    }

    private async Task<FeatureQueryResult> WithholdEditedFeaturesAsync(
        SourcePullContext context,
        FeatureQueryResult page,
        CancellationToken cancellationToken)
    {
        await ProtectLocalEditsAsync(context, cancellationToken).ConfigureAwait(false);
        var features = page.Features
            .Where(feature => !context.Progress.IsProtected(FeatureIdentity.Of(context.Source, feature, page.ObjectIdFieldName)))
            .ToArray();
        return features.Length == page.Features.Count
            ? page
            : page with { Features = features, NumberReturned = features.Length };
    }

    private async Task ProtectLocalEditsAsync(SourcePullContext context, CancellationToken cancellationToken)
    {
        // Reading the failed edits last finds an edit that fails between the two reads.
        var unsent = await _changeJournal.GetUnsentAsync(context.Request.PackageId, cancellationToken).ConfigureAwait(false);
        var failed = await _changeJournal.GetFailedAsync(context.Request.PackageId, cancellationToken).ConfigureAwait(false);
        context.Progress.Protect(unsent.Concat(failed.Select(failure => failure.Edit)));
    }

    private async Task RemoveFeaturesDeletedOnServerAsync(SourcePullContext context, CancellationToken cancellationToken)
    {
        var (packageId, sourceId) = (context.Request.PackageId, context.Request.SourceId);
        var stored = await _featureStore.ListFeaturesOutsideRefreshAsync(
            packageId, sourceId, context.Progress.RefreshId, cancellationToken).ConfigureAwait(false);
        // Reading the edits after the list protects an edit that was enqueued while the list was read.
        await ProtectLocalEditsAsync(context, cancellationToken).ConfigureAwait(false);
        var deleted = context.Progress.SelectDeletedOnServer(stored);
        if (deleted.Count > 0)
        {
            await _featureStore.DeleteFeaturesAsync(
                packageId,
                sourceId,
                deleted.Select(feature => feature.Id).OfType<string>().ToArray(),
                deleted.Select(feature => feature.ObjectId).OfType<long>().ToArray(),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private readonly record struct SourcePullContext(
        OfflineSourceDescriptor Source,
        OfflineDownloadRequest Request,
        SourcePullProgress Progress);

    private readonly record struct SourcePullOutcome(
        int StoredPageCount,
        int StoredFeatureCount,
        OfflineSyncFailure? Failure);
}
