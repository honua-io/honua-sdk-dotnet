// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.GeoServices.FeatureServer.Models;

/// <summary>Parameters for FeatureServer H3 hexagonal grid aggregation queries.</summary>
public sealed record FeatureServerH3Params
{
    /// <summary>Minimum supported H3 grid resolution (inclusive).</summary>
    public const int MinResolution = 0;

    /// <summary>Maximum supported H3 grid resolution (inclusive).</summary>
    public const int MaxResolution = 15;

    /// <summary>Maximum supported k-ring neighbor expansion distance (inclusive).</summary>
    public const int MaxKRingDistance = 20;

    /// <summary>H3 hexagonal grid resolution in the range 0 to 15.</summary>
    public required int Resolution { get; init; }

    /// <summary>Optional SQL WHERE clause to filter features before H3 aggregation.</summary>
    public string? Where { get; init; }

    /// <summary>Optional k-ring neighbor expansion distance in the range 0 to 20.</summary>
    public int? KRingDistance { get; init; }

    /// <summary>Optional GeoServices statistics definitions JSON array aggregated per H3 cell.</summary>
    public string? OutStatistics { get; init; }

    /// <summary>Optional authentication token query parameter.</summary>
    public string? Token { get; init; }

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("FeatureServerH3Params { ");
        (this with { Token = HonuaAuthenticationSupport.RedactSecret(Token) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}
