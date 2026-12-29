// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.GeoServices.FeatureServer.Models;

/// <summary>
/// Query parameters for FeatureServer query operations.
/// Uses init-only properties; advance paging with <c>record with { ... }</c>.
/// </summary>
public sealed record FeatureServerQueryParams
{
    /// <summary>SQL WHERE clause to filter features.</summary>
    public string? Where { get; init; }

    /// <summary>Comma-separated list of fields to return (default: all with "*").</summary>
    public string? OutFields { get; init; }

    /// <summary>Specific object IDs to return. An empty list selects no rows.</summary>
    public IReadOnlyList<long>? ObjectIds { get; init; }

    /// <summary>Fields to order results by (e.g., "NAME ASC, POP DESC").</summary>
    public string? OrderByFields { get; init; }

    /// <summary>Whether to return geometry (default: true).</summary>
    public bool? ReturnGeometry { get; init; }

    /// <summary>
    /// Whether to return Z values. Sources omit Z unless it is requested, so an import that
    /// must preserve Z sets this to <see langword="true"/>.
    /// </summary>
    public bool? ReturnZ { get; init; }

    /// <summary>
    /// Whether to return M values. Sources omit M unless it is requested, so an import that
    /// must preserve M sets this to <see langword="true"/>.
    /// </summary>
    public bool? ReturnM { get; init; }

    /// <summary>
    /// Whether to request original curve paths and rings instead of densified geometry.
    /// Null leaves the source default unchanged. Raw query responses preserve the source's
    /// curve JSON; this option does not enable linear geometry converters to interpret curves.
    /// </summary>
    public bool? ReturnTrueCurves { get; init; }

    /// <summary>Output format.</summary>
    public FeatureServerFormat? Format { get; init; }

    /// <summary>Number of records to skip (for paging).</summary>
    public int? ResultOffset { get; init; }

    /// <summary>Maximum number of records to return per page.</summary>
    public int? ResultRecordCount { get; init; }

    /// <summary>Number of pages to read at most when paging automatically. When more remain and the server says so, the last page reports that the transfer limit was exceeded.</summary>
    public int? MaxPages
    {
        get;
        init => field = PagingArguments.RequirePositive(value, nameof(MaxPages));
    }

    /// <summary>Spatial filter for the query.</summary>
    public FeatureServerSpatialFilter? SpatialFilter { get; init; }

    /// <summary>Output spatial reference WKID.</summary>
    public int? OutSR { get; init; }

    /// <summary>Input spatial reference WKID for the spatial filter geometry.</summary>
    public int? InSR { get; init; }

    /// <summary>Time instant or range filter (epoch milliseconds, e.g., "1609459200000" or "1609459200000,1640995200000").</summary>
    public string? Time { get; init; }

    /// <summary>Temporal relationship for the time filter.</summary>
    public TimeRelation? TimeRelation { get; init; }

    /// <summary>Statistics definitions as JSON array.</summary>
    public string? OutStatistics { get; init; }

    /// <summary>Comma-separated list of fields to group statistics by.</summary>
    public string? GroupByFieldsForStatistics { get; init; }

    /// <summary>SQL HAVING clause for filtering grouped statistics.</summary>
    public string? Having { get; init; }

    /// <summary>Whether to return only distinct values.</summary>
    public bool? ReturnDistinctValues { get; init; }

    /// <summary>Whether to return only the count of matching features.</summary>
    public bool? ReturnCountOnly { get; init; }

    /// <summary>Whether to return only matching object IDs.</summary>
    public bool? ReturnIdsOnly { get; init; }

    /// <summary>Whether to return only the extent of matching features.</summary>
    public bool? ReturnExtentOnly { get; init; }

    /// <summary>The name or GUID of the branch version to read; the default version when null.</summary>
    public string? GdbVersion { get; init; }
}

internal sealed record FeatureServerStatisticDefinition
{
    public required string StatisticType { get; init; }

    public required string OnStatisticField { get; init; }

    public required string OutStatisticFieldName { get; init; }
}

/// <summary>
/// Spatial filter for FeatureServer queries.
/// </summary>
public sealed record FeatureServerSpatialFilter
{
    /// <summary>Geometry JSON for the spatial filter (GeoServices JSON format).</summary>
    public string? Geometry { get; init; }

    /// <summary>Geometry type (e.g., "esriGeometryEnvelope", "esriGeometryPoint").</summary>
    public string? GeometryType { get; init; }

    /// <summary>Spatial relationship to apply.</summary>
    public SpatialRelationship SpatialRel { get; init; } = SpatialRelationship.Intersects;
}
