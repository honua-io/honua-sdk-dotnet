// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Offline.Abstractions;

/// <summary>
/// Type of local edit stored in an offline change journal.
/// </summary>
public enum OfflineEditOperationKind
{
    /// <summary>Add a new feature.</summary>
    Add,

    /// <summary>Change the listed attributes and geometry of an existing feature.</summary>
    Update,

    /// <summary>Delete an existing feature.</summary>
    Delete,
}

/// <summary>
/// Local edit operation queued while offline.
/// </summary>
public sealed record OfflineChangeJournalEntry
{
    /// <summary>Stable operation identifier.</summary>
    public required string OperationId { get; init; }

    /// <summary>Offline package identifier.</summary>
    public required string PackageId { get; init; }

    /// <summary>Source identifier inside the package.</summary>
    public required string SourceId { get; init; }

    /// <summary>Provider-specific feature source for the edit operation.</summary>
    public FeatureSource Source { get; init; } = new();

    /// <summary>Operation kind.</summary>
    public OfflineEditOperationKind OperationKind { get; init; }

    /// <summary>Feature payload for add or update operations.</summary>
    public FeatureEditFeature? Feature { get; init; }

    /// <summary>String feature identifiers for delete operations.</summary>
    public IReadOnlyList<string> DeleteIds { get; init; } = [];

    /// <summary>Numeric object identifiers for delete operations.</summary>
    public IReadOnlyList<long> DeleteObjectIds { get; init; } = [];

    /// <summary>Every version of the updated or deleted features that this edit may replace: as downloaded, and as earlier unsent edits left them. Any other value on the server is a conflict. Without a version the edit is sent unchecked.</summary>
    public IReadOnlyList<FeatureRecord> BaseFeatures { get; init; } = [];

    /// <summary>Time when the operation was queued.</summary>
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Number of times the server has answered this edit without accepting or refusing it; an outage does not count.</summary>
    public int AttemptCount { get; init; }

    /// <summary>What the engine must remember about earlier sends of this edit.</summary>
    public OfflineEditDelivery Delivery { get; init; } = new();

    /// <summary>Application metadata associated with the operation.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>();
}

/// <summary>What the engine must remember between two sends of an edit.</summary>
public sealed record OfflineEditDelivery
{
    /// <summary>Number of results in which the server did not apply the edit; after each one the engine uses a new idempotency key.</summary>
    public int RefusalCount { get; init; }

    /// <summary>Whether the server refused the add under its current idempotency key without ruling out that it stored the feature; when it refuses that key again, the engine uses a new one.</summary>
    public bool HasUnclearRefusal { get; init; }

    /// <summary>When the engine sent an add that the server may have stored without confirming it; null when there is no such send.</summary>
    public DateTimeOffset? UnconfirmedSinceUtc { get; init; }

    /// <summary>When the engine last sent the edit without getting an answer; the next push sends the other edits first. Null when there is no such send.</summary>
    public DateTimeOffset? LastUnansweredUtc { get; init; }
}

/// <summary>A local edit that is not sent any more, with the reason; the journal keeps it until the application retries or discards it.</summary>
public sealed record OfflineFailedEdit
{
    /// <summary>The edit with its content, as it was queued.</summary>
    public required OfflineChangeJournalEntry Edit { get; init; }

    /// <summary>Why the edit is not sent any more.</summary>
    public required string Reason { get; init; }
}

/// <summary>
/// Retry checkpoint recorded after a retryable offline sync failure.
/// </summary>
public sealed record OfflineRetryCheckpoint
{
    /// <summary>Operation identifier that should be retried.</summary>
    public required string OperationId { get; init; }

    /// <summary>Offline package identifier.</summary>
    public required string PackageId { get; init; }

    /// <summary>Source identifier inside the package.</summary>
    public required string SourceId { get; init; }

    /// <summary>Attempt count to store with the edit; unchanged when the server did not answer the edit.</summary>
    public int AttemptCount { get; init; }

    /// <summary>Time before which the operation should not be retried.</summary>
    public DateTimeOffset? RetryAfterUtc { get; init; }

    /// <summary>Failure reason returned by the provider or sync engine.</summary>
    public string? Reason { get; init; }
}

/// <summary>
/// Conflict envelope emitted when a local offline edit cannot be reconciled automatically.
/// </summary>
public sealed record OfflineConflictEnvelope
{
    /// <summary>Operation identifier that produced the conflict.</summary>
    public required string OperationId { get; init; }

    /// <summary>Offline package identifier.</summary>
    public required string PackageId { get; init; }

    /// <summary>Source identifier inside the package.</summary>
    public required string SourceId { get; init; }

    /// <summary>Local edit operation that conflicted with the server state.</summary>
    public required OfflineChangeJournalEntry LocalOperation { get; init; }

    /// <summary>The feature on the server when the engine found that it had changed.</summary>
    public FeatureRecord? ServerFeature { get; init; }

    /// <summary>Provider edit error that produced the conflict.</summary>
    public FeatureEditError? Error { get; init; }

    /// <summary>Human-readable conflict reason.</summary>
    public string? Reason { get; init; }

    /// <summary>Time when the conflict was detected.</summary>
    public DateTimeOffset DetectedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
