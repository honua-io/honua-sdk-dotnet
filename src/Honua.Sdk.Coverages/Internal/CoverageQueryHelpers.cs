// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Data;

namespace Honua.Sdk.Coverages.Internal;

internal static class CoverageQueryHelpers
{
    public static void RejectNoDataAndSelector(RasterWindowReadRequest request, string service)
    {
        var option = request switch
        {
            { NoData: { } noData } when !string.IsNullOrWhiteSpace(noData) => nameof(request.NoData),
            { Selector: { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } } => nameof(request.Selector),
            _ => null,
        };
        if (option is not null)
        {
            throw new NotSupportedException($"{service} window reads do not support {option}: the request has no parameter for it.");
        }
    }

    public static string BuildQueryString(IReadOnlyList<(string Key, string? Value)> parameters)
    {
        if (parameters.Count == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>(parameters.Count);
        foreach (var (key, value) in parameters)
        {
            if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrEmpty(value))
            {
                parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
            }
        }

        return parts.Count == 0 ? string.Empty : "?" + string.Join('&', parts);
    }

    public static void AddIfNotBlank(
        List<(string Key, string? Value)> parameters,
        string key,
        string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parameters.Add((key, value.Trim()));
        }
    }

    public static void AddAdditionalParameters(
        List<(string Key, string? Value)> parameters,
        IReadOnlyDictionary<string, string?>? additional)
    {
        if (additional is null)
        {
            return;
        }

        foreach (var (key, value) in additional)
        {
            if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrEmpty(value))
            {
                parameters.Add((key, value));
            }
        }
    }

    public static string FormatBbox(IReadOnlyList<double> bbox)
    {
        ArgumentNullException.ThrowIfNull(bbox);

        if (bbox.Count is not (4 or 6))
        {
            throw new ArgumentException(
                "Bounding box must contain 4 (2D) or 6 (3D) finite coordinates.",
                nameof(bbox));
        }

        for (var i = 0; i < bbox.Count; i++)
        {
            if (!double.IsFinite(bbox[i]))
            {
                throw new ArgumentException(
                    "Bounding box coordinates must be finite numbers.",
                    nameof(bbox));
            }
        }

        var is3D = bbox.Count == 6;
        var minY = bbox[1];
        var maxY = is3D ? bbox[4] : bbox[3];
        if (minY > maxY)
        {
            throw new ArgumentException(
                "Bounding box minY must be less than or equal to maxY.",
                nameof(bbox));
        }

        if (is3D && bbox[2] > bbox[5])
        {
            throw new ArgumentException(
                "Bounding box minZ must be less than or equal to maxZ.",
                nameof(bbox));
        }

        return string.Join(',', bbox.Select(static d => d.ToString("R", CultureInfo.InvariantCulture)));
    }

    public static IReadOnlyList<double>? TryParseBboxHeader(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length is not (4 or 6))
        {
            return null;
        }

        var coords = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out coords[i]) ||
                !double.IsFinite(coords[i]))
            {
                return null;
            }
        }

        return coords;
    }

    public static RasterPixelType ParsePixelType(string? pixelType)
    {
        if (string.IsNullOrWhiteSpace(pixelType))
        {
            return RasterPixelType.Unknown;
        }

        return pixelType.Trim().ToUpperInvariant() switch
        {
            "1BB" or "2BUI" or "4BUI" or "8BUI" or "U1" or "U2" or "U4" or "U8" or "UINT8" or "BYTE" => RasterPixelType.UnsignedByte,
            "8BSI" or "S8" or "INT8" => RasterPixelType.SignedByte,
            "16BUI" or "U16" or "UINT16" => RasterPixelType.UnsignedShort,
            "16BSI" or "S16" or "INT16" => RasterPixelType.SignedShort,
            "32BUI" or "U32" or "UINT32" => RasterPixelType.UnsignedInteger,
            "32BSI" or "S32" or "INT32" => RasterPixelType.SignedInteger,
            "32BF" or "F32" or "FLOAT32" => RasterPixelType.SinglePrecision,
            "64BF" or "F64" or "FLOAT64" => RasterPixelType.DoublePrecision,
            "C64" or "CFLOAT32" => RasterPixelType.ComplexSinglePrecision,
            "C128" or "CFLOAT64" => RasterPixelType.ComplexDoublePrecision,
            _ => RasterPixelType.Unknown,
        };
    }

    public static IReadOnlyList<string> FormatBandNames(IReadOnlyList<int> bandIndexes, string prefix)
    {
        var names = new string[bandIndexes.Count];
        for (var i = 0; i < bandIndexes.Count; i++)
        {
            var index = bandIndexes[i];
            if (index < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(bandIndexes),
                    "Band indexes for OGC Coverages and WCS must be 1-based (greater than or equal to 1).");
            }

            names[i] = prefix + index.ToString(CultureInfo.InvariantCulture);
        }

        return names;
    }

    public static string? GetFirstHeaderValue(HttpResponseMessage response, string name)
    {
        if (response.Headers.TryGetValues(name, out var headerValues))
        {
            var joined = string.Join(", ", headerValues.Where(static v => !string.IsNullOrWhiteSpace(v)));
            if (!string.IsNullOrEmpty(joined))
            {
                return joined;
            }
        }

        if (response.Content.Headers.TryGetValues(name, out var contentValues))
        {
            var joined = string.Join(", ", contentValues.Where(static v => !string.IsNullOrWhiteSpace(v)));
            if (!string.IsNullOrEmpty(joined))
            {
                return joined;
            }
        }

        return null;
    }
}
