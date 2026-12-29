// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>Selects and orders the rows of a file or payload while it is read.</summary>
public sealed record VectorPayloadQuery
{
    /// <summary>SQL condition on the columns, such as <c>category = 'park' AND area &gt; 5</c>.</summary>
    public string? Where { get; init; }

    /// <summary>Bounds that the geometry must intersect, in the coordinate reference system of the file with longitude or easting first.</summary>
    public Envelope? Bounds { get; init; }

    /// <summary>Column that holds the time compared with <see cref="TimeFrom"/> and <see cref="TimeTo"/>.</summary>
    public string? TimeField { get; init; }

    /// <summary>Earliest time to return, inclusive.</summary>
    public DateTimeOffset? TimeFrom { get; init; }

    /// <summary>Latest time to return, inclusive.</summary>
    public DateTimeOffset? TimeTo { get; init; }

    /// <summary>Columns to order by, such as <c>area DESC, name</c>; null values sort as the largest.</summary>
    public string? OrderBy { get; init; }

    /// <summary>Number of selected rows to skip.</summary>
    public int Offset { get; init; }

    /// <summary>Maximum number of rows to return, or null for all.</summary>
    public int? Limit { get; init; }
}
