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

        LogSyncStarted(_logger, manifest.PackageId);
        var state = await BeginStateAsync(manifest.PackageId, sourceId: null, cancellationToken).ConfigureAwait(false);

        try
        {
            state = await EnterPhaseAsync(state, OfflineSyncPhase.Pushing, cancellationToken).ConfigureAwait(false);
            var push = await PushAsync(manifest.PackageId, cancellationToken).ConfigureAwait(false);

            state = state with { PendingChangeCount = push.PendingChangeCount };
            state = await EnterPhaseAsync(state, OfflineSyncPhase.Pulling, cancellationToken).ConfigureAwait(false);
            var pull = await PullAsync(manifest, cancellationToken).ConfigureAwait(false);

            var result = new OfflineSyncRunResult
            {
                PackageId = manifest.PackageId,
                Push = push,
                Pull = pull,
            };

            await SaveStateAsync(
                result.Succeeded ? ToCompleted(state) : ToFailed(state, "sync completed with failures or unsent edits"),
                cancellationToken).ConfigureAwait(false);
            LogSyncResult(result);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogSyncCanceled(_logger, manifest.PackageId, state.Phase);
            throw;
        }
        catch (Exception ex)
        {
            LogSyncFailed(_logger, ex, manifest.PackageId, state.Phase);
            await SaveStateAsync(ToFailed(state, FormatException(ex)), cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private void LogSyncResult(OfflineSyncRunResult result)
    {
        if (result.Succeeded)
        {
            LogSyncCompleted(_logger, result.PackageId, result.Push.Succeeded, result.Pull.StoredFeatureCount);
        }
        else
        {
            LogSyncCompletedWithFailures(
                _logger,
                result.PackageId,
                result.Push.Failures.Count,
                result.Pull.Failures.Count,
                result.Push.PendingChangeCount);
        }
    }

    private async Task<OfflineSyncState> BeginStateAsync(string packageId, string? sourceId, CancellationToken cancellationToken)
    {
        var state = new OfflineSyncState
        {
            PackageId = packageId,
            SourceId = sourceId,
            LastStartedAtUtc = DateTimeOffset.UtcNow,
        };
        if (_stateStore is null)
        {
            return state;
        }

        var previous = await _stateStore.GetStateAsync(packageId, sourceId, cancellationToken).ConfigureAwait(false);
        var unsent = await _changeJournal.GetUnsentAsync(packageId, cancellationToken).ConfigureAwait(false);
        return state with
        {
            LastSucceededAtUtc = previous?.LastSucceededAtUtc,
            LastSyncToken = previous?.LastSyncToken,
            PendingChangeCount = unsent.Count(edit => sourceId is null || edit.SourceId == sourceId),
        };
    }

    private async Task<OfflineSyncState> EnterPhaseAsync(
        OfflineSyncState state,
        OfflineSyncPhase phase,
        CancellationToken cancellationToken)
    {
        LogPackagePhase(_logger, state.PackageId, phase);
        var entered = state with { Phase = phase };
        await SaveStateAsync(entered, cancellationToken).ConfigureAwait(false);
        return entered;
    }

    private static OfflineSyncState ToCompleted(OfflineSyncState state)
        => state with { Phase = OfflineSyncPhase.Completed, LastSucceededAtUtc = DateTimeOffset.UtcNow };

    private static OfflineSyncState ToFailed(OfflineSyncState state, string error)
        => state with { Phase = OfflineSyncPhase.Failed, LastError = error };

    private Task SaveStateAsync(OfflineSyncState state, CancellationToken cancellationToken)
        => _stateStore?.SaveStateAsync(state, cancellationToken) ?? Task.CompletedTask;
}
