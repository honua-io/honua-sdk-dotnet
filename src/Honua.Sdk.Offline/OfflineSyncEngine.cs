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

    private readonly FeatureClientSet<IHonuaFeatureQueryClient> _queryClients;
    private readonly FeatureClientSet<IHonuaFeatureEditClient> _editClients;
    private readonly IOfflineFeatureStore _featureStore;
    private readonly IOfflineChangeJournal _changeJournal;
    private readonly IOfflineSyncCheckpointStore _checkpointStore;
    private readonly IOfflineSyncStateStore? _stateStore;
    private readonly IOfflineConflictStore? _conflictStore;
    private readonly IReplicaSyncClient? _replicaClient;
    private readonly OfflineSyncEngineOptions _options;
    private readonly ILogger<OfflineSyncEngine> _logger;

    /// <summary>Initializes an engine that sends each source's requests to the client whose <c>ProviderName</c> is the source's protocol.</summary>
    public OfflineSyncEngine(
        IEnumerable<IHonuaFeatureQueryClient> queryClients,
        IEnumerable<IHonuaFeatureEditClient> editClients,
        OfflineSyncStores stores)
    {
        ArgumentNullException.ThrowIfNull(queryClients);
        ArgumentNullException.ThrowIfNull(editClients);
        ArgumentNullException.ThrowIfNull(stores);

        _queryClients = new(queryClients, static client => client.ProviderName);
        _editClients = new(editClients, static client => client.ProviderName);
        _featureStore = stores.FeatureStore;
        _changeJournal = stores.ChangeJournal;
        _checkpointStore = stores.CheckpointStore;
        _stateStore = stores.StateStore;
        _conflictStore = stores.ConflictStore;
        _replicaClient = stores.ReplicaClient;
        _logger = stores.Logger ?? NullLogger<OfflineSyncEngine>.Instance;
        _options = stores.Options ?? new OfflineSyncEngineOptions();
        _options.Validate();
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
            ValidateSources(manifest);
            state = await EnterPhaseAsync(state, OfflineSyncPhase.Pushing, cancellationToken).ConfigureAwait(false);
            var protocols = manifest.Sources.ToDictionary(source => source.SourceId, source => source.Source.Protocol);
            var push = await PushAsync(manifest.PackageId, protocols, cancellationToken).ConfigureAwait(false);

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
                result.Succeeded ? ToCompleted(state) : ToFailed(state, "sync completed with failures, unsent edits or failed edits"),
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
                result.Push.PendingChangeCount,
                result.Push.FailedChangeCount);
        }
    }

    private async Task<OfflineSyncState> BeginStateAsync(string packageId, string? sourceId, CancellationToken cancellationToken)
    {
        var state = new OfflineSyncState
        {
            PackageId = packageId,
            SourceId = sourceId,
            LastStartedAtUtc = _options.Clock.GetUtcNow(),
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

    private OfflineSyncState ToCompleted(OfflineSyncState state)
        => state with { Phase = OfflineSyncPhase.Completed, LastSucceededAtUtc = _options.Clock.GetUtcNow() };

    private static OfflineSyncState ToFailed(OfflineSyncState state, string error)
        => state with { Phase = OfflineSyncPhase.Failed, LastError = error };

    private Task SaveStateAsync(OfflineSyncState state, CancellationToken cancellationToken)
        => _stateStore?.SaveStateAsync(state, cancellationToken) ?? Task.CompletedTask;
}
