// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.OgcFeatures.Wfs.Models;

/// <summary>
/// A collection of WFS features with paging metadata.
/// </summary>
public sealed class WfsFeatureCollection
{
    /// <summary>The features returned in this page.</summary>
    public IReadOnlyList<WfsFeature> Features { get; init; } = [];

    /// <summary>
    /// Total number of features matching the query, or <c>null</c> if the server returned "unknown".
    /// </summary>
    public long? NumberMatched { get; init; }

    /// <summary>Number of features returned in this response page.</summary>
    public int NumberReturned { get; init; }

    /// <summary>Coordinate reference system of the feature geometry, or null when the server did not state one.</summary>
    public string? Crs { get; internal set; }

    internal int StartIndex { get; set; }

    /// <summary>Whether features remain after this page. True after a non-empty page when the total is unknown.</summary>
    public bool HasMoreResults => RowCount > 0 &&
        (!NumberMatched.HasValue || NumberMatched.Value > (long)StartIndex + RowCount);

    private int RowCount => Features.Count > 0 ? Features.Count : NumberReturned;
}
