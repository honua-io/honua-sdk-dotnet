// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Honua.Sdk.Offline;

/// <summary>Provider-neutral offline sync engine for pushing local edits and pulling feature pages.</summary>
public sealed partial class OfflineSyncEngine : IOfflineSyncRunner
{
    private const string MaxAttemptsReason = "max attempts reached";

    private readonly IHonuaFeatureQueryClient _queryClient;
    private readonly IHonuaFeatureEditClient _editClient;
    private readonly IHonuaIdempotentFeatureEditClient? _idempotentEditClient;
    private readonly IOfflineFeatureStore _featureStore;
    private readonly IOfflineChangeJournal _changeJournal;
    private readonly IOfflineSyncCheckpointStore _checkpointStore;
    private readonly IOfflineSyncStateStore? _stateStore;
    private readonly IOfflineConflictStore? _conflictStore;
    private readonly OfflineSyncEngineOptions _options;
    private readonly ILogger<OfflineSyncEngine> _logger;

    /// <summary>Initializes a new <see cref="OfflineSyncEngine"/> using a grouped <see cref="OfflineSyncStores"/> bundle.</summary>
    public OfflineSyncEngine(
        IHonuaFeatureQueryClient queryClient,
        IHonuaFeatureEditClient editClient,
        OfflineSyncStores stores)
        : this(
            queryClient,
            editClient,
            (stores ?? throw new ArgumentNullException(nameof(stores))).FeatureStore,
            stores.ChangeJournal,
            stores.CheckpointStore,
            stores.Options,
            stores.StateStore,
            stores.ConflictStore,
            stores.Logger)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="OfflineSyncEngine"/> class.</summary>
    public OfflineSyncEngine(
        IHonuaFeatureQueryClient queryClient,
        IHonuaFeatureEditClient editClient,
        IOfflineFeatureStore featureStore,
        IOfflineChangeJournal changeJournal,
        IOfflineSyncCheckpointStore checkpointStore,
        OfflineSyncEngineOptions? options = null,
        IOfflineSyncStateStore? stateStore = null,
        IOfflineConflictStore? conflictStore = null)
        : this(
            queryClient,
            editClient,
            featureStore,
            changeJournal,
            checkpointStore,
            options,
            stateStore,
            conflictStore,
            null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="OfflineSyncEngine"/> class with a logger.</summary>
    public OfflineSyncEngine(
        IHonuaFeatureQueryClient queryClient,
        IHonuaFeatureEditClient editClient,
        IOfflineFeatureStore featureStore,
        IOfflineChangeJournal changeJournal,
        IOfflineSyncCheckpointStore checkpointStore,
        OfflineSyncEngineOptions? options,
        IOfflineSyncStateStore? stateStore,
        IOfflineConflictStore? conflictStore,
        ILogger<OfflineSyncEngine>? logger)
    {
        _queryClient = queryClient ?? throw new ArgumentNullException(nameof(queryClient));
        _editClient = editClient ?? throw new ArgumentNullException(nameof(editClient));
        _featureStore = featureStore ?? throw new ArgumentNullException(nameof(featureStore));
        _changeJournal = changeJournal ?? throw new ArgumentNullException(nameof(changeJournal));
        _checkpointStore = checkpointStore ?? throw new ArgumentNullException(nameof(checkpointStore));
        _stateStore = stateStore;
        _conflictStore = conflictStore;
        _logger = logger ?? NullLogger<OfflineSyncEngine>.Instance;
        _options = options ?? new OfflineSyncEngineOptions();
        _options.Validate();
        if (_options.RequireIdempotentEdits)
        {
            _idempotentEditClient = editClient as IHonuaIdempotentFeatureEditClient
                ?? throw new ArgumentException("Keyed offline sync requires an idempotent feature edit client.", nameof(editClient));
        }
    }

    /// <inheritdoc />
    public async Task<OfflineSyncRunResult> SyncAsync(OfflinePackageManifest manifest, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.PackageId);

        var currentPhase = OfflineSyncPhase.Pushing;
        LogSyncStarted(_logger, manifest.PackageId);

        try
        {
            LogPackagePhase(_logger, manifest.PackageId, OfflineSyncPhase.Pushing);
            await SaveStateAsync(manifest.PackageId, null, OfflineSyncPhase.Pushing, null, cancellationToken).ConfigureAwait(false);
            var push = await PushAsync(manifest.PackageId, cancellationToken).ConfigureAwait(false);

            currentPhase = OfflineSyncPhase.Pulling;
            LogPackagePhase(_logger, manifest.PackageId, OfflineSyncPhase.Pulling);
            await SaveStateAsync(manifest.PackageId, null, OfflineSyncPhase.Pulling, null, cancellationToken).ConfigureAwait(false);
            var pull = await PullAsync(manifest, cancellationToken).ConfigureAwait(false);

            var result = new OfflineSyncRunResult
            {
                PackageId = manifest.PackageId,
                Push = push,
                Pull = pull,
            };

            await SaveStateAsync(
                manifest.PackageId,
                null,
                result.Succeeded ? OfflineSyncPhase.Completed : OfflineSyncPhase.Failed,
                result.Succeeded ? null : "sync completed with failures",
                cancellationToken).ConfigureAwait(false);

            if (result.Succeeded)
            {
                LogSyncCompleted(_logger, manifest.PackageId, push.Succeeded, pull.StoredFeatureCount);
            }
            else
            {
                LogSyncCompletedWithFailures(
                    _logger,
                    manifest.PackageId,
                    push.Failures.Count,
                    pull.Failures.Count);
            }

            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogSyncCanceled(_logger, manifest.PackageId, currentPhase);
            throw;
        }
        catch (HttpRequestException ex)
        {
            var diagnostic = FormatException(ex);
            LogSyncFailed(_logger, ex, manifest.PackageId, currentPhase);
            await SaveStateAsync(manifest.PackageId, null, OfflineSyncPhase.Failed, diagnostic, cancellationToken).ConfigureAwait(false);
            throw;
        }
        catch (TimeoutException ex)
        {
            var diagnostic = FormatException(ex);
            LogSyncFailed(_logger, ex, manifest.PackageId, currentPhase);
            await SaveStateAsync(manifest.PackageId, null, OfflineSyncPhase.Failed, diagnostic, cancellationToken).ConfigureAwait(false);
            throw;
        }
        catch (Exception ex)
        {
            // Drive any unexpected failure to a terminal Failed state so operators are not left stuck in-progress.
            var diagnostic = FormatException(ex);
            LogSyncFailed(_logger, ex, manifest.PackageId, currentPhase);
            await SaveStateAsync(manifest.PackageId, null, OfflineSyncPhase.Failed, diagnostic, cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private async Task SaveStateAsync(
        string packageId,
        string? sourceId,
        OfflineSyncPhase phase,
        string? error,
        CancellationToken cancellationToken)
    {
        if (_stateStore is null)
        {
            return;
        }

        await _stateStore.SaveStateAsync(new OfflineSyncState
        {
            PackageId = packageId,
            SourceId = sourceId,
            Phase = phase,
            LastStartedAtUtc = DateTimeOffset.UtcNow,
            LastSucceededAtUtc = phase == OfflineSyncPhase.Completed ? DateTimeOffset.UtcNow : null,
            LastError = error,
        }, cancellationToken).ConfigureAwait(false);
    }
}
