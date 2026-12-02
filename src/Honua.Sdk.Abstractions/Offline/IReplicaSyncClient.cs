// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Offline.Abstractions;

/// <summary>
/// Client contract for the server-side replica sync API used to create replicas,
/// extract feature changes, synchronize, and unregister replicas.
/// </summary>
public interface IReplicaSyncClient
{
    /// <summary>
    /// Creates a new server-side replica for the specified service.
    /// </summary>
    /// <param name="serviceId">The feature service identifier.</param>
    /// <param name="replicaName">A name for the new replica.</param>
    /// <param name="layerIds">Optional layer IDs to include. When <see langword="null"/>, all layers are included.</param>
    /// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
    /// <returns>The created replica ID and initial server generation number.</returns>
    Task<CreateReplicaResult> CreateReplicaAsync(
        string serviceId,
        string replicaName,
        IReadOnlyList<int>? layerIds = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Extracts feature changes (adds, updates, deletes) from the server's recorded replica cursor.
    /// </summary>
    /// <param name="serviceId">The feature service identifier.</param>
    /// <param name="replicaId">The replica ID obtained from <see cref="CreateReplicaAsync"/>.</param>
    /// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
    /// <returns>Layer-level changes, delivered generations, and transfer-limit metadata.</returns>
    Task<ExtractChangesResult> ExtractChangesAsync(
        string serviceId,
        string replicaId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Extracts feature changes (adds, updates, deletes) from the server, scoped to the changes
    /// that occurred after the supplied server generation.
    /// </summary>
    /// <remarks>
    /// The GeoServices replica protocol scopes <c>extractChanges</c> by the replica's last-known
    /// server generation. Pass the generation applied locally to extract its subsequent delta.
    /// Omitting it uses the server's recorded replica cursor, which may have advanced after a
    /// download that was not applied locally. The default implementation delegates to the
    /// generation-less overload for backward compatibility with existing implementations.
    /// </remarks>
    /// <param name="serviceId">The feature service identifier.</param>
    /// <param name="replicaId">The replica ID obtained from <see cref="CreateReplicaAsync"/>.</param>
    /// <param name="sinceServerGen">
    /// The server generation the local replica last applied, used as the lower bound
    /// ("since") for the extract. When <see langword="null"/> or whitespace, the server returns
    /// changes since its recorded replica cursor.
    /// </param>
    /// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
    /// <returns>Layer-level changes, delivered generations, and transfer-limit metadata.</returns>
    Task<ExtractChangesResult> ExtractChangesAsync(
        string serviceId,
        string replicaId,
        string? sinceServerGen,
        CancellationToken cancellationToken = default)
        => ExtractChangesAsync(serviceId, replicaId, cancellationToken);

    /// <summary>
    /// Synchronizes a replica and exposes any downloaded feature changes.
    /// </summary>
    /// <remarks>
    /// Download synchronization advances the server's delivery cursor. It is not an acknowledgement
    /// that the caller applied the changes locally. Apply every returned change before persisting
    /// the returned generation; use the generation-aware overload to retry an unapplied delivery.
    /// </remarks>
    /// <param name="serviceId">The feature service identifier.</param>
    /// <param name="replicaId">The replica ID.</param>
    /// <param name="syncDirection">Sync direction (for example, <c>"download"</c>).</param>
    /// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
    /// <returns>The replica ID, delivered generation, changes, and transfer-limit metadata.</returns>
    Task<SynchronizeResult> SynchronizeReplicaAsync(
        string serviceId,
        string replicaId,
        string syncDirection = "download",
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Synchronizes a replica using the generation already received and applied locally as the
    /// download lower bound (<c>replicaServerGen</c>).
    /// </summary>
    /// <remarks>
    /// Pass the generation of the locally applied snapshot or preceding delivery. Apply the
    /// returned changes and save their generation together before continuing. If local application
    /// fails, retry with the preceding applied generation, even if the server cursor advanced.
    /// If <see cref="SynchronizeResult.ExceededTransferLimit"/> is true, repeat after applying
    /// this window. This downloads intervening edits; it does not merely acknowledge an extract.
    /// Implementations that do not support an explicit generation throw rather than ignore it.
    /// </remarks>
    /// <param name="serviceId">The feature service identifier.</param>
    /// <param name="replicaId">The replica ID.</param>
    /// <param name="receivedServerGen">The nonnegative server generation already applied locally.</param>
    /// <param name="syncDirection">Sync direction (for example, <c>"download"</c>).</param>
    /// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
    /// <returns>The replica ID, delivered generation, changes, and transfer-limit metadata.</returns>
    Task<SynchronizeResult> SynchronizeReplicaAsync(
        string serviceId,
        string replicaId,
        long receivedServerGen,
        string syncDirection = "download",
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This replica client does not support an explicit received server generation.");

    /// <summary>
    /// Unregisters a replica from the server, freeing server-side resources.
    /// </summary>
    /// <param name="serviceId">The feature service identifier.</param>
    /// <param name="replicaId">The replica ID to unregister.</param>
    /// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
    Task UnRegisterReplicaAsync(
        string serviceId,
        string replicaId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Result of creating a new server-side replica.
/// </summary>
/// <param name="ReplicaId">The unique identifier assigned to the replica by the server.</param>
/// <param name="ServerGen">The initial server generation number.</param>
public sealed record CreateReplicaResult(string ReplicaId, long ServerGen);

/// <summary>
/// Result of synchronizing a replica.
/// </summary>
/// <param name="ReplicaId">The replica identifier.</param>
/// <param name="ServerGen">
/// The generation delivered through by a download. Persist it locally only after applying all
/// <see cref="SynchronizeResult.LayerChanges"/>; it is not a locally applied acknowledgement.
/// Upload-only synchronization retains the server's preceding download cursor.
/// </param>
public sealed record SynchronizeResult(string ReplicaId, long ServerGen)
{
    /// <summary>Delivered adds, updates, and tombstones, grouped by layer.</summary>
    public IReadOnlyList<LayerChangeSet> LayerChanges { get; init; } = [];

    /// <summary>
    /// Whether more download changes remain. Apply this delivery before requesting the next
    /// window using its <see cref="ServerGen"/>.
    /// </summary>
    public bool ExceededTransferLimit { get; init; }

    /// <summary>Per-layer generations reached by this download delivery.</summary>
    public IReadOnlyList<ReplicaLayerServerGeneration> LayerServerGens { get; init; } = [];
}

/// <summary>Generation reached by a delivered layer change set.</summary>
/// <param name="LayerId">The layer identifier.</param>
/// <param name="ServerGen">The generation delivered through for this layer.</param>
public sealed record ReplicaLayerServerGeneration(int LayerId, long ServerGen);

/// <summary>
/// Contains layer-level change sets extracted from the server.
/// </summary>
public sealed class ExtractChangesResult
{
    /// <summary>
    /// Per-layer change sets containing added, updated, and deleted features.
    /// </summary>
    public required IReadOnlyList<LayerChangeSet> LayerChanges { get; init; }

    /// <summary>
    /// The generation delivered through. Persist it locally only after applying all changes.
    /// A limited delivery may stop before the current server generation.
    /// </summary>
    public long ServerGen { get; init; }

    /// <summary>Whether more changes remain after this delivered window.</summary>
    public bool ExceededTransferLimit { get; init; }

    /// <summary>Per-layer generations reached by this extract delivery.</summary>
    public IReadOnlyList<ReplicaLayerServerGeneration> LayerServerGens { get; init; } = [];
}

/// <summary>
/// Feature changes for a single layer within an <see cref="ExtractChangesResult"/>.
/// </summary>
public sealed class LayerChangeSet
{
    /// <summary>
    /// The numeric layer ID.
    /// </summary>
    public int LayerId { get; init; }

    /// <summary>
    /// JSON representations of newly added features, or <see langword="null"/> if none.
    /// </summary>
    public IReadOnlyList<string>? AddFeaturesJson { get; init; }

    /// <summary>
    /// JSON representations of updated features, or <see langword="null"/> if none.
    /// </summary>
    public IReadOnlyList<string>? UpdateFeaturesJson { get; init; }

    /// <summary>
    /// Object IDs of deleted features, or <see langword="null"/> if none.
    /// </summary>
    public IReadOnlyList<long>? DeleteIds { get; init; }
}

/// <summary>
/// Exception thrown when a replica sync request fails, including server-side error envelopes
/// returned with an HTTP success status.
/// </summary>
public sealed class ReplicaSyncException : HonuaException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReplicaSyncException"/> class.
    /// </summary>
    public ReplicaSyncException()
        : base("Replica sync request failed.")
    {
        FailureReceipt = HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Unknown, "replica_sync_failed");
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReplicaSyncException"/> class.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    public ReplicaSyncException(string message)
        : base(message)
    {
        FailureReceipt = HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Unknown, "replica_sync_failed");
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReplicaSyncException"/> class with an inner exception.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="innerException">The inner exception that caused this exception.</param>
    public ReplicaSyncException(string message, Exception innerException)
        : base(message, innerException)
    {
        FailureReceipt = innerException is HonuaException { FailureReceipt: { } innerReceipt }
            ? innerReceipt
            : HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Unknown, "replica_sync_failed");
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReplicaSyncException"/> class with HTTP and server error details.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="statusCode">The HTTP status code returned by the server, if available.</param>
    /// <param name="serverErrorCode">The server-reported error code, if available.</param>
    public ReplicaSyncException(string message, HttpStatusCode? statusCode, int? serverErrorCode)
        : base(message)
    {
        StatusCode = statusCode;
        ServerErrorCode = serverErrorCode;
        FailureReceipt = BuildFailureReceipt(statusCode, serverErrorCode);
    }

    /// <summary>
    /// The HTTP status code returned by the server, if available.
    /// </summary>
    public HttpStatusCode? StatusCode { get; }

    /// <summary>
    /// The server-reported error code from a GeoServices-style error envelope, if available.
    /// </summary>
    public int? ServerErrorCode { get; }

    /// <summary>True when the registered replica confirmed a different generation before uploading the edit.</summary>
    public bool IsBaselineMismatch { get; init; }

    /// <summary>Normalized HTTP status code associated with this replica sync failure, if available.</summary>
    public override int? HttpStatus => StatusCode.HasValue ? (int)StatusCode.Value : null;

    /// <summary>Normalized machine failure receipt classifying this replica sync failure.</summary>
    public override HonuaFailureReceipt? FailureReceipt { get; }

    private static HonuaFailureReceipt BuildFailureReceipt(HttpStatusCode? statusCode, int? serverErrorCode)
    {
        if (statusCode.HasValue)
        {
            return HonuaFailureReceiptFactory.FromHttpStatus(
                (int)statusCode.Value,
                protocolCode: serverErrorCode?.ToString(CultureInfo.InvariantCulture));
        }

        return serverErrorCode.HasValue
            ? HonuaFailureReceiptFactory.FromHttpStatus(
                serverErrorCode.Value,
                protocolCode: serverErrorCode.Value.ToString(CultureInfo.InvariantCulture))
            : HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Unknown, "replica_sync_failed");
    }
}
