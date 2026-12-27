// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.OgcFeatures.Internal;

internal enum OgcSharedTimeSupport
{
    Unsupported,
    OverlapOnly,
}

internal readonly record struct OgcSharedQueryProtocol(
    string VersionSubject,
    string QuerySubject,
    OgcSharedTimeSupport TimeSupport)
{
    internal static readonly OgcSharedQueryProtocol OgcApiFeatures = new(
        "OGC API Features queries",
        "OGC API Features shared queries",
        OgcSharedTimeSupport.OverlapOnly);

    internal static readonly OgcSharedQueryProtocol Wfs = new(
        "WFS feature queries",
        "WFS shared queries",
        OgcSharedTimeSupport.Unsupported);
}

internal static class OgcSharedFeatureQueryGuards
{
    internal static void EnsureSupportedModes(FeatureQueryRequest request, OgcSharedQueryProtocol protocol)
    {
        request.ThrowIfVersion(protocol.VersionSubject);
        if (request.ReturnDistinct is true ||
            request.ReturnCountOnly is true ||
            request.ReturnIdsOnly is true ||
            request.ReturnExtentOnly is true)
        {
            throw new NotSupportedException(
                $"{protocol.QuerySubject} do not support distinct, count-only, IDs-only, or extent-only modes yet.");
        }

        EnsureSupportedGroupingAndTime(request, protocol);

        if (request.SpatialFilter is not null)
        {
            throw new NotSupportedException(
                $"{protocol.QuerySubject} do not support explicit geometry spatial filters yet. Use Bbox for envelope filters.");
        }
    }

    internal static void EnsureKnownAxisOrder(string? responseCrs, string? requestedOutputCrs)
    {
        if (!CrsName.TryParse(responseCrs, out _) && CrsRequestText.AsksForNorthFirst(requestedOutputCrs))
        {
            throw StatedCrs.UnknownAxisOrder(requestedOutputCrs);
        }
    }

    internal static List<string>? CollectDistinctIds(FeatureQueryRequest request)
    {
        if (request.FeatureIds is { Count: > 0 })
        {
            return request.FeatureIds.Distinct().ToList();
        }

        return request.Ids?.Distinct().Select(static id => id.ToString(CultureInfo.InvariantCulture)).ToList();
    }

    private static void EnsureSupportedGroupingAndTime(FeatureQueryRequest request, OgcSharedQueryProtocol protocol)
    {
        var hasAggregation = request.OutStatistics is { Count: > 0 } ||
            request.GroupBy is { Count: > 0 } ||
            !string.IsNullOrWhiteSpace(request.Having);

        if (protocol.TimeSupport == OgcSharedTimeSupport.Unsupported)
        {
            if (request.TimeFilter is not null || hasAggregation)
            {
                throw new NotSupportedException(
                    $"{protocol.QuerySubject} do not support provider-neutral time filters, statistics, group-by, or having clauses yet.");
            }

            return;
        }

        if (hasAggregation)
        {
            throw new NotSupportedException(
                $"{protocol.QuerySubject} do not support provider-neutral statistics, group-by, or having clauses yet.");
        }

        if (request.TimeFilter?.Relation is FeatureTimeRelation.AfterStartWithinEnd or FeatureTimeRelation.Within)
        {
            throw new NotSupportedException(
                "OGC API Features shared time filters support only provider-default or overlap datetime intervals.");
        }
    }
}
