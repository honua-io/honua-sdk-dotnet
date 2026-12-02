// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Export;

/// <summary>Supported portable export formats for captured field records.</summary>
public enum ExportFormat
{
    /// <summary>Comma-separated values with one row per record.</summary>
    Csv,

    /// <summary>RFC 7946 GeoJSON FeatureCollection.</summary>
    GeoJson,

    /// <summary>OGC KML 2.2 document of placemarks.</summary>
    Kml,

    /// <summary>Office Open XML spreadsheet workbook written via ExcelExporter.</summary>
    Xlsx,
}
