// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

/// <summary>
/// Maps shared vector payload formats to OGC API Features item formats.
/// </summary>
public static class OgcFeaturesVectorFormats
{
    /// <summary>Vector payload formats supported by OGC API Features typed vector queries.</summary>
    public static IReadOnlyList<VectorPayloadFormat> SupportedFormats { get; } =
        [VectorPayloadFormat.GeoJson, VectorPayloadFormat.Gml, VectorPayloadFormat.FlatGeobuf, VectorPayloadFormat.GeoParquet];

    /// <summary>
    /// Converts a shared vector format to the OGC API Features format value.
    /// </summary>
    public static OgcFeaturesFormat ToOgcFeaturesFormat(VectorPayloadFormat format) => format switch
    {
        VectorPayloadFormat.GeoJson => OgcFeaturesFormat.GeoJson,
        VectorPayloadFormat.Gml => OgcFeaturesFormat.Gml,
        VectorPayloadFormat.FlatGeobuf => OgcFeaturesFormat.FlatGeobuf,
        VectorPayloadFormat.GeoParquet => OgcFeaturesFormat.Parquet,
        VectorPayloadFormat.GeoServicesJson => throw new NotSupportedException("OGC API Features does not expose GeoServices JSON item output."),
        _ => throw new NotSupportedException($"Vector payload format '{format}' is not supported by OGC API Features.")
    };

    /// <summary>
    /// Resolves an OGC API Features item format to the shared vector payload reader format.
    /// </summary>
    public static VectorPayloadFormat FromOgcFeaturesFormat(OgcFeaturesFormat? format) => format switch
    {
        null or OgcFeaturesFormat.GeoJson or OgcFeaturesFormat.Json => VectorPayloadFormat.GeoJson,
        OgcFeaturesFormat.Gml => VectorPayloadFormat.Gml,
        OgcFeaturesFormat.FlatGeobuf => VectorPayloadFormat.FlatGeobuf,
        OgcFeaturesFormat.Parquet => VectorPayloadFormat.GeoParquet,
        OgcFeaturesFormat.Html => throw new NotSupportedException("HTML item output is not a typed vector payload."),
        OgcFeaturesFormat.Csv => throw new NotSupportedException("CSV vector payload parsing is not implemented by this SDK."),
        OgcFeaturesFormat.Arrow => throw new NotSupportedException(
            "Arrow IPC payloads are stream-only in this SDK. Use IHonuaOgcFeaturesClient.GetItemsStreamAsync(..., OgcFeaturesFormat.Arrow) or GetItemsRawAsync and decode with your chosen Arrow reader."),
        _ => throw new NotSupportedException($"OGC API Features format '{format}' is not supported by typed vector queries.")
    };

    internal static VectorPayloadReadOptions ReadOptionsFor(HttpResponseMessage response, OgcItemsParams? query, long maxBytes)
        => new()
        {
            StartIndex = query?.Offset,
            CoordinateCrs = ReadContentCrs(response) ?? CrsRequestText.ToOgcUri(query?.Crs),
            MaxPayloadBytes = maxBytes,
        };

    internal static string? ReadContentCrs(HttpResponseMessage response)
        => response.Headers.TryGetValues("Content-Crs", out var declared)
            ? declared.FirstOrDefault(crs => !string.IsNullOrWhiteSpace(crs))
            : null;
}
