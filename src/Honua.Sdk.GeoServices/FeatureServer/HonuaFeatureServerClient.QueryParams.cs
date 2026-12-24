// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    private static List<(string Key, string? Value)> BuildQueryParams(FeatureServerQueryParams query)
    {
        var parameters = new List<(string Key, string? Value)>
        {
            ("where", query.ObjectIds is { Count: 0 } ? EmptySelection.SqlWhere : query.Where ?? "1=1"),
            ("f", FormatToString(query.Format)),
        };

        AddQuerySelectionAndGeometryFlags(parameters, query);
        AddQueryPagingAndSpatialParams(parameters, query);
        AddQueryTemporalAndStatsParams(parameters, query);
        AddQueryModeFlags(parameters, query);
        AddVersion(parameters, query.GdbVersion);
        return parameters;
    }

    private static void AddQuerySelectionAndGeometryFlags(
        List<(string Key, string? Value)> parameters, FeatureServerQueryParams query)
    {
        if (query.OutFields is not null)
            parameters.Add(("outFields", query.OutFields));

        if (query.ObjectIds is { Count: > 0 })
            parameters.Add(("objectIds", string.Join(",", query.ObjectIds)));

        if (query.OrderByFields is not null)
            parameters.Add(("orderByFields", query.OrderByFields));

        if (query.ReturnGeometry.HasValue)
            parameters.Add(("returnGeometry", query.ReturnGeometry.Value ? "true" : "false"));

        if (query.ReturnZ.HasValue)
            parameters.Add(("returnZ", query.ReturnZ.Value ? "true" : "false"));

        if (query.ReturnM.HasValue)
            parameters.Add(("returnM", query.ReturnM.Value ? "true" : "false"));

        if (query.ReturnTrueCurves.HasValue)
            parameters.Add(("returnTrueCurves", query.ReturnTrueCurves.Value ? "true" : "false"));
    }

    private static void AddQueryPagingAndSpatialParams(
        List<(string Key, string? Value)> parameters, FeatureServerQueryParams query)
    {
        if (query.ResultOffset.HasValue)
            parameters.Add(("resultOffset", query.ResultOffset.Value.ToString(CultureInfo.InvariantCulture)));

        if (query.ResultRecordCount.HasValue)
            parameters.Add(("resultRecordCount", query.ResultRecordCount.Value.ToString(CultureInfo.InvariantCulture)));

        AddQuerySpatialFilterParams(parameters, query.SpatialFilter);

        if (query.OutSR.HasValue)
            parameters.Add(("outSR", query.OutSR.Value.ToString(CultureInfo.InvariantCulture)));

        if (query.InSR.HasValue)
            parameters.Add(("inSR", query.InSR.Value.ToString(CultureInfo.InvariantCulture)));
    }

    private static void AddQuerySpatialFilterParams(
        List<(string Key, string? Value)> parameters, FeatureServerSpatialFilter? spatialFilter)
    {
        if (spatialFilter is null)
        {
            return;
        }

        if (spatialFilter.Geometry is not null)
            parameters.Add(("geometry", spatialFilter.Geometry));

        if (spatialFilter.GeometryType is not null)
            parameters.Add(("geometryType", spatialFilter.GeometryType));

        parameters.Add(("spatialRel", SpatialRelToString(spatialFilter.SpatialRel)));
    }

    private static void AddQueryTemporalAndStatsParams(
        List<(string Key, string? Value)> parameters, FeatureServerQueryParams query)
    {
        if (query.Time is not null)
            parameters.Add(("time", query.Time));

        if (query.TimeRelation.HasValue)
            parameters.Add(("timeRelation", TimeRelationToString(query.TimeRelation.Value)));

        if (query.OutStatistics is not null)
            parameters.Add(("outStatistics", query.OutStatistics));

        if (query.GroupByFieldsForStatistics is not null)
            parameters.Add(("groupByFieldsForStatistics", query.GroupByFieldsForStatistics));

        if (query.Having is not null)
            parameters.Add(("having", query.Having));
    }

    private static void AddQueryModeFlags(
        List<(string Key, string? Value)> parameters, FeatureServerQueryParams query)
    {
        if (query.ReturnDistinctValues is true)
            parameters.Add(("returnDistinctValues", "true"));

        if (query.ReturnCountOnly is true)
            parameters.Add(("returnCountOnly", "true"));

        if (query.ReturnIdsOnly is true)
            parameters.Add(("returnIdsOnly", "true"));

        if (query.ReturnExtentOnly is true)
            parameters.Add(("returnExtentOnly", "true"));
    }

    private static void AddVersion(List<(string Key, string? Value)> parameters, string? gdbVersion)
    {
        if (gdbVersion is null)
        {
            return;
        }

        // A server reads a blank version as the default version.
        ArgumentException.ThrowIfNullOrWhiteSpace(gdbVersion);
        parameters.Add(("gdbVersion", gdbVersion));
    }

    private static List<(string Key, string? Value)> BuildStatisticsParams(FeatureServerStatisticsParams query)
    {
        var parameters = new List<(string Key, string? Value)>
        {
            ("where", query.Where ?? "1=1"),
            ("f", "json"),
        };

        AddVersion(parameters, query.GdbVersion);

        if (query.OutStatistics is not null)
            parameters.Add(("outStatistics", query.OutStatistics));

        if (query.GroupByFieldsForStatistics is not null)
            parameters.Add(("groupByFieldsForStatistics", query.GroupByFieldsForStatistics));

        if (query.Having is not null)
            parameters.Add(("having", query.Having));

        if (query.OrderByFields is not null)
            parameters.Add(("orderByFields", query.OrderByFields));

        if (query.ResultOffset.HasValue)
            parameters.Add(("resultOffset", query.ResultOffset.Value.ToString(CultureInfo.InvariantCulture)));

        if (query.ResultRecordCount.HasValue)
            parameters.Add(("resultRecordCount", query.ResultRecordCount.Value.ToString(CultureInfo.InvariantCulture)));

        return parameters;
    }

    private static string FormatToString(FeatureServerFormat? format) => format switch
    {
        FeatureServerFormat.GeoJson => "geojson",
        FeatureServerFormat.Pbf => "pbf",
        FeatureServerFormat.FlatGeobuf => "fgb",
        FeatureServerFormat.Parquet => "parquet",
        FeatureServerFormat.Arrow => "arrow",
        _ => "json",
    };

    private static string SpatialRelToString(SpatialRelationship rel) => rel switch
    {
        SpatialRelationship.Contains => "esriSpatialRelContains",
        SpatialRelationship.Crosses => "esriSpatialRelCrosses",
        SpatialRelationship.EnvelopeIntersects => "esriSpatialRelEnvelopeIntersects",
        SpatialRelationship.IndexIntersects => "esriSpatialRelIndexIntersects",
        SpatialRelationship.Overlaps => "esriSpatialRelOverlaps",
        SpatialRelationship.Touches => "esriSpatialRelTouches",
        SpatialRelationship.Within => "esriSpatialRelWithin",
        _ => "esriSpatialRelIntersects",
    };

    private static string TimeRelationToString(TimeRelation rel) => rel switch
    {
        TimeRelation.AfterStartWithinEnd => "esriTimeRelationAfterStartWithinEnd",
        TimeRelation.Within => "esriTimeRelationWithin",
        _ => "esriTimeRelationOverlaps",
    };
}
