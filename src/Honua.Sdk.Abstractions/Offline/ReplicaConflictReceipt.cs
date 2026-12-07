// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Offline.Abstractions;

/// <summary>Identifies a replica conflict whose owner-scoped resolution receipt should be queried.</summary>
public sealed class ReplicaConflictReceiptRequest
{
    /// <summary>The published feature service identifier.</summary>
    public required string ServiceId { get; init; }

    /// <summary>The identifier of the replica that produced the conflict.</summary>
    public required string ReplicaId { get; init; }

    /// <summary>The durable conflict identifier returned when the upload was withheld.</summary>
    public required string ConflictId { get; init; }
}

/// <summary>Resolution status reported for a replica conflict.</summary>
public enum ReplicaConflictReceiptStatus
{
    /// <summary>The conflict is awaiting operator resolution.</summary>
    Pending = 0,

    /// <summary>The conflict was finalized as resolved by an operator.</summary>
    Resolved = 1,

    /// <summary>The conflict was deferred by an operator and remains unresolved.</summary>
    Deferred = 2,
}

/// <summary>Owner-scoped, read-only status receipt for a single replica conflict.</summary>
public sealed class ReplicaConflictReceipt
{
    /// <summary>The durable conflict identifier confirmed by the server.</summary>
    public required string ConflictId { get; init; }

    /// <summary>The owning replica identifier confirmed by the server.</summary>
    public required string ReplicaId { get; init; }

    /// <summary>The service-local layer identifier of the conflicting feature.</summary>
    public required int LayerId { get; init; }

    /// <summary>The object identifier of the conflicting feature.</summary>
    public required long ObjectId { get; init; }

    /// <summary>The current resolution status reported by the server.</summary>
    public required ReplicaConflictReceiptStatus Status { get; init; }

    /// <summary>True only when the server confirms the operator resolution has finalized.</summary>
    public bool IsResolved => Status == ReplicaConflictReceiptStatus.Resolved;

    /// <summary>The timestamp when the conflict was detected.</summary>
    public required DateTimeOffset DetectedAt { get; init; }

    /// <summary>The timestamp when the conflict was finalized as resolved, if resolved.</summary>
    public DateTimeOffset? ResolvedAt { get; init; }

    /// <summary>The committed server generation produced by resolution, if available.</summary>
    public long? ResolvedServerGeneration { get; init; }
}
