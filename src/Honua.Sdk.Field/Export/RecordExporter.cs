// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Export;

/// <summary>Exports captured field records to CSV, field-mapped CSV, GeoJSON, KML, and binary formats.</summary>
public static class RecordExporter
{
    /// <summary>Exports records in the requested text format.</summary>
    public static RecordTextExport Export(FormDefinition form, IEnumerable<FieldRecord> records, ExportFormat format) => format switch
    {
        ExportFormat.Csv => ToCsv(form, records),
        ExportFormat.GeoJson => ToGeoJson(form, records),
        ExportFormat.Kml => ToKml(form, records),
        ExportFormat.Xlsx => throw new ArgumentException(
            $"{nameof(ExportFormat.Xlsx)} is a binary format; call {nameof(ExportBinary)} or {nameof(ExcelExporter)}.{nameof(ExcelExporter.Export)}.",
            nameof(format)),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported export format."),
    };

    /// <summary>Returns whether a format produces binary bytes rather than UTF-8 text.</summary>
    public static bool IsBinary(ExportFormat format) => format is ExportFormat.Xlsx;

    /// <summary>Exports records to a binary format's file bytes.</summary>
    public static RecordBinaryExport ExportBinary(FormDefinition form, IEnumerable<FieldRecord> records, ExportFormat format) => format switch
    {
        ExportFormat.Xlsx => ExcelExporter.Export(form, records),
        _ => throw new ArgumentException($"{format} is not a binary export format; call {nameof(Export)}.", nameof(format)),
    };

    /// <summary>Exports records to RFC-4180 CSV with one child table per repeatable section and formula-injection neutralization.</summary>
    public static RecordTextExport ToCsv(FormDefinition form, IEnumerable<FieldRecord> records)
        => CsvExport.Write(new ExportSource(form, records));

    /// <summary>Exports only the mapped columns to CSV, writing mapped repeat fields to child tables.</summary>
    public static RecordTextExport ToMappedCsv(FormDefinition form, IEnumerable<FieldRecord> records, ExportFieldMapping mapping)
    {
        var source = new ExportSource(form, records);
        ArgumentNullException.ThrowIfNull(mapping);

        if (mapping.Columns.Count == 0)
        {
            throw new ArgumentException("A field mapping must define at least one column.", nameof(mapping));
        }

        return CsvExport.WriteMapped(source, mapping);
    }

    /// <summary>Exports records to an RFC 7946 GeoJSON FeatureCollection with repeat rows as nested arrays.</summary>
    public static RecordTextExport ToGeoJson(FormDefinition form, IEnumerable<FieldRecord> records)
        => GeoJsonExport.Write(new ExportSource(form, records));

    /// <summary>Exports records to an OGC KML 2.2 document, naming repeat answers <c>section[row].field</c>.</summary>
    public static RecordTextExport ToKml(FormDefinition form, IEnumerable<FieldRecord> records)
        => KmlExport.Write(new ExportSource(form, records));
}
