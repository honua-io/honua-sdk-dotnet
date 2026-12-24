// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Grpc.Models;

/// <summary>Starts or continues a layer snapshot or delta.</summary>
public sealed class DownloadReplicaPageRequest
{
    /// <summary>Service containing the layer.</summary>
    public required string ServiceId { get; init; }

    /// <summary>Layer identifier.</summary>
    public required int LayerId { get; init; }

    /// <summary>Completed snapshot or delta checkpoint from which to request changes.</summary>
    public string? Checkpoint { get; init; }

    /// <summary>Continuation of an unfinished snapshot or delta.</summary>
    public string? PageToken { get; init; }

    /// <summary>Requested maximum number of changes in one page. Zero uses the server default. A page has at most 500 changes, so a larger value is read in more pages.</summary>
    public int PageSize { get; init; }

    /// <summary>Maximum number of pages streamed by <see cref="ReplicaPageExtensions.DownloadReplicaPagesAsync"/>. When pages remain, the last one reports <see cref="DownloadReplicaPageResponse.HasMoreResults"/>.</summary>
    public int? MaxPages { get; init; }
}

/// <summary>Complete feature upserts and tombstones to apply atomically with the returned token.</summary>
public sealed class DownloadReplicaPageResponse
{
    /// <summary>Complete visible rows.</summary>
    public IReadOnlyList<Feature> Upserts { get; init; } = [];

    /// <summary>Object identifiers of deleted rows.</summary>
    public IReadOnlyList<long> DeletedObjectIds { get; init; } = [];

    /// <summary>Opaque token for the next page of this download.</summary>
    public string? NextPageToken { get; init; }

    /// <summary>True when this download has more pages.</summary>
    public bool HasMoreResults => !string.IsNullOrWhiteSpace(NextPageToken);

    /// <summary>Opaque checkpoint for the next delta, present only on the final page.</summary>
    public string? Checkpoint { get; init; }

    /// <summary>Spatial reference of the page geometries.</summary>
    public SpatialReference? SpatialReference { get; init; }
}
