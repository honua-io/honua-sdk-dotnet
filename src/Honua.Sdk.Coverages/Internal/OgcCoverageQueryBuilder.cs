// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Coverages.Internal;
using Honua.Sdk.Coverages.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Coverages;

internal static class OgcCoverageQueryBuilder
{
    public static string Build(OgcCoverageRequest? request)
    {
        if (request is null)
        {
            return string.Empty;
        }

        var parameters = new List<(string Key, string? Value)>();
        AddFormatAndSpatialParameters(parameters, request);
        AddScalingParameters(parameters, request);
        AddTemporalAndExtraParameters(parameters, request);
        return CoverageQueryHelpers.BuildQueryString(parameters);
    }

    private static void AddFormatAndSpatialParameters(
        List<(string Key, string? Value)> parameters,
        OgcCoverageRequest request)
    {
        var formatValue = !string.IsNullOrWhiteSpace(request.FormatOverride)
            ? request.FormatOverride.Trim()
            : request.Format switch
            {
                OgcCoverageFormat.GeoTiff => "geotiff",
                OgcCoverageFormat.Png => "png",
                _ => null,
            };
        CoverageQueryHelpers.AddIfNotBlank(parameters, "f", formatValue);

        if (request.Bbox is { Count: > 0 })
        {
            parameters.Add(("bbox", CoverageQueryHelpers.FormatBbox(request.Bbox)));
        }

        CoverageQueryHelpers.AddIfNotBlank(parameters, "bbox-crs", CrsRequestText.ToOgcUri(request.BboxCrs));
        CoverageQueryHelpers.AddIfNotBlank(parameters, "crs", CrsRequestText.ToOgcUri(request.Crs));

        if (request.Properties is { Count: > 0 })
        {
            var props = request.Properties.Where(static p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (props.Length > 0)
            {
                parameters.Add(("properties", string.Join(',', props)));
            }
        }
    }

    private static void AddScalingParameters(
        List<(string Key, string? Value)> parameters,
        OgcCoverageRequest request)
    {
        if (request.Resolution is { Count: > 0 })
        {
            parameters.Add(("resolution", FormatResolution(request.Resolution)));
        }

        if (request.ScaleFactor is { } scaleFactor)
        {
            if (!double.IsFinite(scaleFactor) || scaleFactor <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(request),
                    "ScaleFactor must be a finite positive number.");
            }

            parameters.Add(("scale-factor", scaleFactor.ToString("R", CultureInfo.InvariantCulture)));
        }

        AddScaleSizeParameter(parameters, request);
        CoverageQueryHelpers.AddIfNotBlank(parameters, "scale-axes", request.ScaleAxes);
    }

    private static void AddScaleSizeParameter(
        List<(string Key, string? Value)> parameters,
        OgcCoverageRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.ScaleSize))
        {
            parameters.Add(("scale-size", request.ScaleSize.Trim()));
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
        parameters.Add(("scale-size", $"{width},{height}"));
    }

    private static void AddTemporalAndExtraParameters(
        List<(string Key, string? Value)> parameters,
        OgcCoverageRequest request)
    {
        CoverageQueryHelpers.AddIfNotBlank(parameters, "datetime", request.DateTime);

        if (request.Subsets is { Count: > 0 })
        {
            foreach (var subset in request.Subsets)
            {
                CoverageQueryHelpers.AddIfNotBlank(parameters, "subset", subset);
            }
        }

        CoverageQueryHelpers.AddIfNotBlank(parameters, "token", request.Token);
        CoverageQueryHelpers.AddAdditionalParameters(parameters, request.AdditionalParameters);
    }

    private static string FormatResolution(IReadOnlyList<double> resolution)
    {
        if (resolution.Count is not (1 or 2))
        {
            throw new ArgumentException("Resolution must contain 1 or 2 positive finite values.", nameof(resolution));
        }

        for (var i = 0; i < resolution.Count; i++)
        {
            if (!double.IsFinite(resolution[i]) || resolution[i] <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(resolution), "Resolution values must be positive finite numbers.");
            }
        }

        return string.Join(',', resolution.Select(static r => r.ToString("R", CultureInfo.InvariantCulture)));
    }
}
