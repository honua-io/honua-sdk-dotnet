// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.OgcFeatures.Models;

/// <summary>Query parameters for OGC API Features H3 hexagonal grid aggregation.</summary>
public sealed record OgcH3Params
{
    /// <summary>Minimum supported H3 grid resolution (inclusive).</summary>
    public const int MinResolution = 0;

    /// <summary>Maximum supported H3 grid resolution (inclusive).</summary>
    public const int MaxResolution = 15;

    /// <summary>H3 hexagonal grid resolution in the range 0 to 15.</summary>
    public required int Resolution { get; init; }

    /// <summary>Optional authentication token query parameter.</summary>
    public string? Token { get; init; }
}
