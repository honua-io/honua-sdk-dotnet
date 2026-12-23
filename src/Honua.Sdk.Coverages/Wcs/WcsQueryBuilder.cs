// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Coverages.Internal;
using Honua.Sdk.Coverages.Wcs.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Coverages.Wcs;

internal static class WcsQueryBuilder
{
    public const string WcsVersion = "2.0.1";

    public static string BuildGetCoverageQuery(WcsGetCoverageRequest request)
    {
        var parameters = new List<(string Key, string? Value)>
        {
            ("SERVICE", "WCS"),
            ("VERSION", WcsVersion),
            ("REQUEST", "GetCoverage"),
            ("COVERAGEID", request.CoverageId.Trim()),
            ("FORMAT", string.IsNullOrWhiteSpace(request.Format) ? "image/tiff" : request.Format.Trim()),
        };

        AddSpatialAndRangeParameters(parameters, request);
        AddScalingParameters(parameters, request);
        AddTemporalAndExtraParameters(parameters, request);
        return CoverageQueryHelpers.BuildQueryString(parameters);
    }

    public static string JoinNonEmpty(IReadOnlyList<string> values)
        => string.Join(',', values.Where(static v => !string.IsNullOrWhiteSpace(v)).Select(static v => v.Trim()));

    private static void AddSpatialAndRangeParameters(
        List<(string Key, string? Value)> parameters,
        WcsGetCoverageRequest request)
    {
        if (request.Subsets is { Count: > 0 })
        {
            foreach (var subset in request.Subsets)
            {
                CoverageQueryHelpers.AddIfNotBlank(parameters, "SUBSET", subset);
            }
        }

        CoverageQueryHelpers.AddIfNotBlank(parameters, "SUBSETTINGCRS", CrsRequestText.ToOgcUri(request.SubsettingCrs));
        CoverageQueryHelpers.AddIfNotBlank(parameters, "OUTPUTCRS", CrsRequestText.ToOgcUri(request.OutputCrs));

        if (request.Bbox is { Count: > 0 })
        {
            parameters.Add(("BBOX", CoverageQueryHelpers.FormatBbox(request.Bbox)));
        }

        CoverageQueryHelpers.AddIfNotBlank(parameters, "BBOXCRS", CrsRequestText.ToOgcUri(request.BboxCrs));

        if (request.RangeSubset is { Count: > 0 })
        {
            CoverageQueryHelpers.AddIfNotBlank(parameters, "RANGESUBSET", JoinNonEmpty(request.RangeSubset));
        }
    }

    private static void AddScalingParameters(
        List<(string Key, string? Value)> parameters,
        WcsGetCoverageRequest request)
    {
        AddScaleSizeParameter(parameters, request);

        if (request.ScaleFactor is { } scaleFactor)
        {
            if (!double.IsFinite(scaleFactor) || scaleFactor <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(request),
                    "ScaleFactor must be a finite positive number.");
            }

            parameters.Add(("SCALEFACTOR", scaleFactor.ToString("R", CultureInfo.InvariantCulture)));
        }

        CoverageQueryHelpers.AddIfNotBlank(parameters, "SCALEAXES", request.ScaleAxes);
        CoverageQueryHelpers.AddIfNotBlank(parameters, "SCALEEXTENT", request.ScaleExtent);
    }

    private static void AddScaleSizeParameter(
        List<(string Key, string? Value)> parameters,
        WcsGetCoverageRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.ScaleSize))
        {
            parameters.Add(("SCALESIZE", request.ScaleSize.Trim()));
            return;
        }

        if (!request.ScaleWidth.HasValue && !request.ScaleHeight.HasValue)
        {
            return;
        }

        if (!request.ScaleWidth.HasValue || !request.ScaleHeight.HasValue ||
            request.ScaleWidth.Value <= 0 || request.ScaleHeight.Value <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "ScaleWidth and ScaleHeight must both be positive when specified.");
        }

        var width = request.ScaleWidth.Value.ToString(CultureInfo.InvariantCulture);
        var height = request.ScaleHeight.Value.ToString(CultureInfo.InvariantCulture);
        parameters.Add(("SCALESIZE", $"x({width}),y({height})"));
    }

    private static void AddTemporalAndExtraParameters(
        List<(string Key, string? Value)> parameters,
        WcsGetCoverageRequest request)
    {
        CoverageQueryHelpers.AddIfNotBlank(parameters, "INTERPOLATION", request.Interpolation);
        CoverageQueryHelpers.AddIfNotBlank(parameters, "DATETIME", request.DateTime);
        CoverageQueryHelpers.AddIfNotBlank(parameters, "TIME", request.Time);
        CoverageQueryHelpers.AddIfNotBlank(parameters, "token", request.Token);
        CoverageQueryHelpers.AddAdditionalParameters(parameters, request.AdditionalParameters);
    }
}
