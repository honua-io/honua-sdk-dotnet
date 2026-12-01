// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Abstractions.Routing;

/// <summary>Output geometry mode for NAServer origin-destination cost matrix solves.</summary>
public enum OriginDestinationOutputType
{
    /// <summary>Returns OD cost matrix attributes without line geometry (<c>esriNAODOutputNoLines</c>).</summary>
    NoLines = 0,

    /// <summary>Returns straight-line polyline geometry connecting each origin and destination (<c>esriNAODOutputStraightLines</c>).</summary>
    StraightLines = 1
}

/// <summary>Options for origin-destination cost matrix network-analysis requests.</summary>
public sealed class OriginDestinationCostMatrixOptions
{
    /// <summary>Override for the routing service id.</summary>
    public string? ServiceId { get; init; }

    /// <summary>Override for the OD cost matrix layer name.</summary>
    public string? OriginDestinationLayerName { get; init; }

    /// <summary>REST response format; defaults to <c>json</c>.</summary>
    public string ResponseFormat { get; init; } = "json";

    /// <summary>Output line geometry mode; defaults to <see cref="OriginDestinationOutputType.NoLines"/>.</summary>
    public OriginDestinationOutputType OutputType { get; init; } = OriginDestinationOutputType.NoLines;

    /// <summary>Optional travel impedance cutoff in minutes beyond which pairs are omitted.</summary>
    public double? DefaultCutoff { get; init; }

    /// <summary>Optional maximum number of ranked destinations returned per origin.</summary>
    public int? TargetDestinationCount { get; init; }

    /// <summary>Optional output spatial reference WKID sent as <c>outSR</c>.</summary>
    public int? OutSpatialReferenceWkid { get; init; }

    /// <summary>Optional server travel mode name or JSON travel-mode payload.</summary>
    public string? TravelMode { get; init; }

    /// <summary>Optional point barriers applied to the solve.</summary>
    public IReadOnlyList<RoutingLocation>? PointBarriers { get; init; }

    /// <summary>Additional raw provider parameters for server-specific routing extensions.</summary>
    public IReadOnlyDictionary<string, string?>? AdditionalParameters { get; init; }
}

/// <summary>Request to solve an origins-by-destinations cost matrix.</summary>
public sealed record OriginDestinationCostMatrixRequest
{
    /// <summary>Origin locations.</summary>
    public required IReadOnlyList<RoutingLocation> Origins { get; init; }

    /// <summary>Destination locations.</summary>
    public required IReadOnlyList<RoutingLocation> Destinations { get; init; }

    /// <summary>Origin-destination cost matrix solve options.</summary>
    public OriginDestinationCostMatrixOptions Options { get; init; } = new();
}

/// <summary>Single origin-to-destination pair returned from an OD cost matrix solve.</summary>
public sealed record OriginDestinationCostEntry
{
    /// <summary>1-based origin identifier (<c>OriginID</c>).</summary>
    public int OriginId { get; init; }

    /// <summary>1-based destination identifier (<c>DestinationID</c>).</summary>
    public int DestinationId { get; init; }

    /// <summary>1-based rank of the destination for its origin (<c>DestinationRank</c>).</summary>
    public int DestinationRank { get; init; }

    /// <summary>Total travel time parsed from <c>Total_Time</c> minutes, when present.</summary>
    public TimeSpan? TotalTime { get; init; }

    /// <summary>Total travel distance in meters parsed from <c>Total_Distance</c>, when present.</summary>
    public double? TotalDistance { get; init; }

    /// <summary>Optional polyline paths when straight-line geometry is requested and returned.</summary>
    public IReadOnlyList<IReadOnlyList<RoutingCoordinate>>? Paths { get; init; }
}

/// <summary>Diagnostic message returned by a NAServer OD cost matrix response.</summary>
public sealed record OriginDestinationCostMatrixMessage(int? Type, string? Description);

/// <summary>Result returned from an origin-destination cost matrix solve.</summary>
public sealed record OriginDestinationCostMatrixResult
{
    /// <summary>Raw provider JSON response.</summary>
    public JsonElement RawResponse { get; init; }

    /// <summary>Parsed origin-destination cost entries.</summary>
    public IReadOnlyList<OriginDestinationCostEntry> Entries { get; init; } = [];

    /// <summary>Diagnostic messages returned by the solver.</summary>
    public IReadOnlyList<OriginDestinationCostMatrixMessage> Messages { get; init; } = [];

    /// <summary>Spatial reference WKID reported on <c>odLines</c> when geometry is returned.</summary>
    public int? SpatialReferenceWkid { get; init; }
}
