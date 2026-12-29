// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.Logging;

namespace Honua.Sdk.Offline.Storage;

/// <summary>Crash-safe, NativeAOT-compatible JSON-file implementation of the offline sync stores.</summary>
public sealed partial class JsonFileOfflineSyncStore :
    IOfflineFeatureStore,
    IOfflineChangeJournal,
    IOfflineSyncCheckpointStore,
    IOfflineSyncStateStore,
    IOfflineConflictStore,
    IDisposable
{
    private static readonly string[] ObjectIdFieldCandidates = ["OBJECTID", "objectid", "FID", "fid"];

    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PersistedOfflineStoreState? _state;
    private bool _disposed;

    /// <summary>Initializes a durable offline store backed by <paramref name="filePath"/>.</summary>
    public JsonFileOfflineSyncStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
    }

    /// <summary>Builds an <see cref="OfflineSyncStores"/> bundle backed by this durable store.</summary>
    public OfflineSyncStores CreateStores(
        OfflineSyncEngineOptions? options = null,
        IReplicaSyncClient? replicaClient = null,
        ILogger<OfflineSyncEngine>? logger = null)
        => new(this, this, this)
        {
            StateStore = this,
            ConflictStore = this,
            Options = options,
            ReplicaClient = replicaClient,
            Logger = logger,
        };

    /// <summary>Adds or replaces a page of downloaded features and persists atomically.</summary>
    public async Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        await MutateAsync(state =>
        {
            foreach (var feature in page.Result.Features)
            {
                UpsertFeature(state, page, feature);
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists stored feature keys for a source whose refresh id differs from <paramref name="refreshId"/>.</summary>
    public async Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
        string packageId,
        string sourceId,
        string refreshId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return await ReadAsync(state => state.Features
            .Where(f => SamePackageSource(f.PackageId, f.SourceId, packageId, sourceId)
                && !string.Equals(f.RefreshId, refreshId, StringComparison.Ordinal))
            .Select(static f => new OfflineFeatureKey { Id = f.Feature.Id, ObjectId = f.ObjectId })
            .ToArray(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes stored features matching any supplied feature or object identifier.</summary>
    public async Task DeleteFeaturesAsync(
        string packageId,
        string sourceId,
        IReadOnlyList<string> featureIds,
        IReadOnlyList<long> objectIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        var filter = new FeatureDeletionFilter(
            packageId,
            sourceId,
            new HashSet<string>(featureIds ?? [], StringComparer.Ordinal),
            new HashSet<long>(objectIds ?? []));
        await MutateAsync(state => state.Features.RemoveAll(f => MatchesDeletedFeature(f, filter)), cancellationToken).ConfigureAwait(false);
    }

    private readonly record struct FeatureDeletionFilter(
        string PackageId,
        string SourceId,
        HashSet<string> FeatureIds,
        HashSet<long> ObjectIds);

    private static bool MatchesDeletedFeature(PersistedOfflineFeature feature, FeatureDeletionFilter filter)
    {
        if (!SamePackageSource(feature.PackageId, feature.SourceId, filter.PackageId, filter.SourceId))
        {
            return false;
        }

        if ((feature.Feature.Id is not null && filter.FeatureIds.Contains(feature.Feature.Id))
            || filter.FeatureIds.Contains(feature.Key))
        {
            return true;
        }

        return feature.ObjectId is { } oid && filter.ObjectIds.Contains(oid);
    }

    /// <summary>Persists a conflict envelope.</summary>
    public async Task SaveConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        await MutateAsync(state => UpsertConflict(state, conflict), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists unresolved conflicts for <paramref name="packageId"/>.</summary>
    public async Task<IReadOnlyList<OfflineConflictEnvelope>> ListConflictsAsync(
        string packageId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        return await ReadAsync(state => state.Conflicts
            .Where(c => string.Equals(c.PackageId, packageId, StringComparison.Ordinal))
            .ToArray(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes a resolved conflict envelope.</summary>
    public async Task ResolveConflictAsync(string operationId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        await MutateAsync(state => state.Conflicts.RemoveAll(
            c => string.Equals(c.OperationId, operationId, StringComparison.Ordinal)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets the last persisted checkpoint for a package source.</summary>
    public async Task<OfflineSyncCheckpoint?> GetCheckpointAsync(
        string packageId,
        string sourceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return await ReadAsync(state => state.Checkpoints.FirstOrDefault(
            c => SamePackageSource(c.PackageId, c.SourceId, packageId, sourceId)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Saves the latest checkpoint for a package source.</summary>
    public async Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        await MutateAsync(state =>
        {
            state.Checkpoints.RemoveAll(c => SamePackageSource(c.PackageId, c.SourceId, checkpoint.PackageId, checkpoint.SourceId));
            state.Checkpoints.Add(checkpoint);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets the last persisted sync state for a package or source.</summary>
    public async Task<OfflineSyncState?> GetStateAsync(
        string packageId,
        string? sourceId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        return await ReadAsync(state => state.States.FirstOrDefault(
            s => string.Equals(s.PackageId, packageId, StringComparison.Ordinal)
                && string.Equals(s.SourceId, sourceId, StringComparison.Ordinal)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Saves sync state for a package or source.</summary>
    public async Task SaveStateAsync(OfflineSyncState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        await MutateAsync(store =>
        {
            store.States.RemoveAll(s => string.Equals(s.PackageId, state.PackageId, StringComparison.Ordinal)
                && string.Equals(s.SourceId, state.SourceId, StringComparison.Ordinal));
            store.States.Add(state);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Releases synchronization resources held by this store.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _gate.Dispose();
    }

    private async Task<T> ReadAsync<T>(Func<PersistedOfflineStoreState, T> reader, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return reader(await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false));
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task MutateAsync(Action<PersistedOfflineStoreState> mutator, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                mutator(state);
                await PersistAtomicAsync(state, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                _state = null;
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<PersistedOfflineStoreState> EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_state is not null)
        {
            return _state;
        }

        if (!File.Exists(_filePath))
        {
            _state = new PersistedOfflineStoreState();
            return _state;
        }

        var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using (stream.ConfigureAwait(false))
        {
            var loaded = await JsonSerializer
                .DeserializeAsync(stream, OfflineStoreJsonContext.Default.PersistedOfflineStoreState, cancellationToken)
                .ConfigureAwait(false)
                ?? throw new InvalidDataException($"Offline store file '{_filePath}' contained null JSON.");
            foreach (var record in loaded.Journal)
            {
                if (record.Status == PersistedJournalStatus.Claimed)
                {
                    record.Status = PersistedJournalStatus.Pending;
                }
            }

            _state = loaded;
        }

        return _state;
    }

    private async Task PersistAtomicAsync(PersistedOfflineStoreState state, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = $"{_filePath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 4096, FileOptions.Asynchronous | FileOptions.WriteThrough);
            await using (stream.ConfigureAwait(false))
            {
                await JsonSerializer
                    .SerializeAsync(stream, state, OfflineStoreJsonContext.Default.PersistedOfflineStoreState, cancellationToken)
                    .ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            throw;
        }
    }

    private static void UpsertFeature(PersistedOfflineStoreState state, OfflineFeaturePage page, FeatureRecord feature)
    {
        var oid = TryExtractObjectId(feature);
        var key = !string.IsNullOrWhiteSpace(feature.Id)
            ? feature.Id!
            : oid?.ToString(CultureInfo.InvariantCulture)
                ?? throw new InvalidOperationException($"Offline feature for source '{page.SourceId}' has neither an Id nor an OBJECTID.");
        var existing = state.Features.FirstOrDefault(f =>
            SamePackageSource(f.PackageId, f.SourceId, page.PackageId, page.SourceId)
            && string.Equals(f.Key, key, StringComparison.Ordinal));
        if (existing is not null)
        {
            existing.RefreshId = page.RefreshId;
            existing.ObjectId = oid;
            existing.Feature = feature;
            return;
        }

        state.Features.Add(new PersistedOfflineFeature
        {
            PackageId = page.PackageId,
            SourceId = page.SourceId,
            RefreshId = page.RefreshId,
            Key = key,
            ObjectId = oid,
            Feature = feature,
        });
    }

    private static void UpsertConflict(PersistedOfflineStoreState state, OfflineConflictEnvelope conflict)
    {
        state.Conflicts.RemoveAll(c => string.Equals(c.OperationId, conflict.OperationId, StringComparison.Ordinal));
        state.Conflicts.Add(conflict);
    }

    private static bool SamePackageSource(string pkgA, string srcA, string pkgB, string srcB)
        => string.Equals(pkgA, pkgB, StringComparison.Ordinal)
            && string.Equals(srcA, srcB, StringComparison.Ordinal);

    private static long? TryExtractObjectId(FeatureRecord feature)
    {
        if (long.TryParse(feature.Id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedId))
        {
            return parsedId;
        }

        foreach (var candidate in ObjectIdFieldCandidates)
        {
            if (feature.Attributes.TryGetValue(candidate, out var element)
                && element.ValueKind == JsonValueKind.Number
                && element.TryGetInt64(out var value))
            {
                return value;
            }
        }

        return null;
    }
}
