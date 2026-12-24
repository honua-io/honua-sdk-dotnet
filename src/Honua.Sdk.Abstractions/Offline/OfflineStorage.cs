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

    /// <summary>Identifier of the full refresh that read this page; every page of one refresh has the same value.</summary>
    public required string RefreshId { get; init; }
}

/// <summary>Identifiers of a feature in a local offline feature store.</summary>
public sealed record OfflineFeatureKey
{
    /// <summary>Provider feature identifier, when the stored feature has one.</summary>
    public string? Id { get; init; }

    /// <summary>Numeric object identifier, when the stored feature has one.</summary>
    public long? ObjectId { get; init; }
}

/// <summary>
/// Local feature storage adapter implemented by mobile, desktop, browser, or test stores.
/// </summary>
public interface IOfflineFeatureStore
{
    /// <summary>Adds or replaces the features of a page and records the page's refresh identifier on each of them.</summary>
    Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default);

    /// <summary>Lists the stored features of a source whose recorded refresh identifier differs from the given one or is missing.</summary>
    Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
        string packageId,
        string sourceId,
        string refreshId,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes the features that match any of the identifiers from a local source cache.</summary>
    Task DeleteFeaturesAsync(
        string packageId,
        string sourceId,
        IReadOnlyList<string> featureIds,
        IReadOnlyList<long> objectIds,
        CancellationToken cancellationToken = default);
}

/// <summary>Journal of local offline edits; every read returns edits in the order they were enqueued.</summary>
public interface IOfflineChangeJournal
{
    /// <summary>
    /// Adds a local edit operation to the change journal.
    /// </summary>
    Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default);

    /// <summary>Claims up to the requested number of edits that are ready to send, oldest first.</summary>
    Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
        string packageId,
        int maxCount,
        CancellationToken cancellationToken = default);

    /// <summary>Lists, oldest first and without claiming them, every edit that has not been uploaded, marked failed or discarded, including claimed edits, edits held for retry and unresolved conflicts.</summary>
    Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(
        string packageId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks an operation as uploaded successfully.
    /// </summary>
    Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>Records a successful provider edit; after an add, replaces the local identifiers of the feature in the store and in later edits with the assigned ones.</summary>
    Task MarkUploadedAsync(string operationId, FeatureEditResponse response, CancellationToken cancellationToken = default)
        => MarkSucceededAsync(operationId, cancellationToken);

    /// <summary>Returns a claimed or conflicted edit to pending at its original position, keeping its attempt count and retry time.</summary>
    Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>Stores what the engine must remember about earlier sends with the edit, without changing its state; every other method leaves it as it is.</summary>
    Task StoreDeliveryAsync(string operationId, OfflineEditDelivery delivery, CancellationToken cancellationToken = default);

    /// <summary>Holds an edit for retry at its original position with the attempt count and retry time of the checkpoint.</summary>
    Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default);

    /// <summary>Records that an edit is not sent any more; the journal keeps its content and the reason until the application retries or discards it.</summary>
    Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default);

    /// <summary>Lists, oldest first, every failed edit with its content and the reason.</summary>
    Task<IReadOnlyList<OfflineFailedEdit>> GetFailedAsync(string packageId, CancellationToken cancellationToken = default);

    /// <summary>Returns a failed edit to pending at its original position, with an attempt count of zero and no retry time.</summary>
    Task RetryFailedAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>Removes a failed, pending or conflicted edit without sending it; the next pull stores the server's version of its feature.</summary>
    Task DiscardAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>Records a conflict; the edit stays unsent until the host returns it to pending or discards it.</summary>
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

/// <summary>Checkpoint store adapter for source-level pull progress.</summary>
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
