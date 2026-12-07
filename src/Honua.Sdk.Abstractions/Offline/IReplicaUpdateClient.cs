// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Offline.Abstractions;

/// <summary>Registers a feature for offline editing and uploads an edit against its acknowledged generation.</summary>
public interface IReplicaUpdateClient
{
    /// <summary>Registers a replica filtered to one object ID and returns its initial snapshot.</summary>
    Task<ReplicaFeatureSnapshot> CreateFeatureReplicaAsync(ReplicaFeatureRequest request, CancellationToken cancellationToken = default);

    /// <summary>Applies an update or returns the durable conflict withheld for manual review.</summary>
    Task<ReplicaUpdateResult> UploadUpdateAsync(ReplicaUpdateRequest request, CancellationToken cancellationToken = default);

    /// <summary>Queries the owner-scoped read-only resolution receipt for a specific held conflict.</summary>
    Task<ReplicaConflictReceipt> GetConflictReceiptAsync(
        ReplicaConflictReceiptRequest request,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This replica client does not support conflict receipt lookup.");
}

/// <summary>An edit to an existing feature downloaded by a GeoServices replica.</summary>
public sealed class ReplicaUpdateRequest
{
    /// <summary>The published feature service identifier.</summary>
    public required string ServiceId { get; init; }

    /// <summary>The identifier returned when creating the replica.</summary>
    public required string ReplicaId { get; init; }

    /// <summary>The registered snapshot generation. The caller serializes access to this edit replica and defers downloads until the upload settles.</summary>
    public required long BaseGeneration { get; init; }

    /// <summary>The service-local layer identifier.</summary>
    public required int LayerId { get; init; }

    /// <summary>The name of the object ID attribute published by this layer.</summary>
    public string ObjectIdField { get; init; } = "objectid";

    /// <summary>A unique key persisted with this edit. Retry the same payload only within the server receipt retention window.</summary>
    public required string UploadId { get; init; }

    /// <summary>The update, including its numeric object ID, attributes and optional Esri JSON geometry.</summary>
    public required FeatureEditFeature Feature { get; init; }
}

/// <summary>Result of uploading one replica update. A null conflict ID means the server applied the update.</summary>
public sealed class ReplicaUpdateResult
{
    /// <summary>Creates a result from the server's durable conflict identifier, if present.</summary>
    public ReplicaUpdateResult(string? conflictId) => ConflictId = conflictId;

    /// <summary>The withheld conflict identifier, or null when the update was applied.</summary>
    public string? ConflictId { get; }
}
