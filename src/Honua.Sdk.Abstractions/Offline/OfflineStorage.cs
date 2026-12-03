// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Offline.Abstractions;

/// <summary>
/// Feature page persisted by a local offline feature store.
/// </summary>
public sealed record OfflineFeaturePage
{
    /// <summary>Offline package identifier.</summary>
    public required string PackageId { get; init; }

    /// <summary>Source identifier inside the package.</summary>
    public required string SourceId { get; init; }

    /// <summary>Source descriptor used to query the page.</summary>
    public required SourceDescriptor Source { get; init; }

    /// <summary>Provider-neutral feature page to persist.</summary>
    public required FeatureQueryResult Result { get; init; }

    /// <summary>Provider sync token used for the pull that produced this page.</summary>
    public string? SyncToken { get; init; }
}

/// <summary>
/// Local feature storage adapter implemented by mobile, desktop, browser, or test stores.
/// </summary>
public interface IOfflineFeatureStore
{
    /// <summary>
    /// Persists a feature result page for an offline source.
    /// </summary>
    Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes features from a local source cache.
    /// </summary>
    Task DeleteFeaturesAsync(
        string packageId,
        string sourceId,
        IReadOnlyList<string> featureIds,
        IReadOnlyList<long> objectIds,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Change journal adapter for local offline edit operations.
/// </summary>
public interface IOfflineChangeJournal
{
    /// <summary>
    /// Adds a local edit operation to the change journal.
    /// </summary>
    Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets pending local edit operations for a package.
    /// </summary>
    Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
        string packageId,
        int maxCount,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks an operation as uploaded successfully.
    /// </summary>
    Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>Records a successful provider edit and its response, including any assigned feature identifiers.</summary>
    Task MarkUploadedAsync(string operationId, FeatureEditResponse response, CancellationToken cancellationToken = default)
        => MarkSucceededAsync(operationId, cancellationToken);

    /// <summary>
    /// Releases a claimed operation back to pending state.
    /// </summary>
    Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a retryable upload failure.
    /// </summary>
    Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an unrecoverable upload failure.
    /// </summary>
    Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a conflict that requires review or host-specific resolution.
    /// </summary>
    Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default);
}

/// <summary>
/// Conflict store adapter for hosts that keep conflict review separate from the change journal.
/// </summary>
public interface IOfflineConflictStore
{
    /// <summary>
    /// Persists a conflict envelope.
    /// </summary>
    Task SaveConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists unresolved conflicts for an offline package.
    /// </summary>
    Task<IReadOnlyList<OfflineConflictEnvelope>> ListConflictsAsync(string packageId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a conflict as resolved.
    /// </summary>
    Task ResolveConflictAsync(string operationId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Checkpoint store adapter for provider sync tokens and source-level pull progress.
/// </summary>
public interface IOfflineSyncCheckpointStore
{
    /// <summary>
    /// Gets the last checkpoint for a package source.
    /// </summary>
    Task<OfflineSyncCheckpoint?> GetCheckpointAsync(string packageId, string sourceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the last checkpoint for a package source.
    /// </summary>
    Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default);
}

/// <summary>
/// Sync state store adapter for package and source sync progress.
/// </summary>
public interface IOfflineSyncStateStore
{
    /// <summary>
    /// Gets the last sync state for a package or source.
    /// </summary>
    Task<OfflineSyncState?> GetStateAsync(string packageId, string? sourceId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves sync state for a package or source.
    /// </summary>
    Task SaveStateAsync(OfflineSyncState state, CancellationToken cancellationToken = default);
}

/// <summary>
/// Scheduler-facing contract for hosts that trigger offline sync from UI, background, or service workers.
/// </summary>
public interface IOfflineSyncRunner
{
    /// <summary>
    /// Runs a full push and pull sync for an offline package.
    /// </summary>
    Task<OfflineSyncRunResult> SyncAsync(OfflinePackageManifest manifest, CancellationToken cancellationToken = default);
}
