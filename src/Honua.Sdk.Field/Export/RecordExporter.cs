// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Export;

/// <summary>Exports captured field records to CSV, field-mapped CSV, GeoJSON, KML, and binary formats.</summary>
public static class RecordExporter
{
    private static readonly string[] FixedColumns = ["record_id", "status", "latitude", "longitude"];
    private static readonly char[] CsvQuoteChars = ['"', ',', '\n', '\r'];

    /// <summary>Exports records in the requested text format.</summary>
    public static string Export(FormDefinition form, IEnumerable<FieldRecord> records, ExportFormat format) => format switch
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
    public static byte[] ExportBinary(FormDefinition form, IEnumerable<FieldRecord> records, ExportFormat format) => format switch
    {
        ExportFormat.Xlsx => ExcelExporter.Export(form, records),
        _ => throw new ArgumentException($"{format} is not a binary export format; call {nameof(Export)}.", nameof(format)),
    };

    /// <summary>Exports records to RFC-4180 CSV with a header row and formula-injection neutralization.</summary>
    public static string ToCsv(FormDefinition form, IEnumerable<FieldRecord> records)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(records);

        var fields = form.Sections.SelectMany(s => s.Fields).ToList();
        var builder = new StringBuilder();
        var header = FixedColumns.Concat(fields.Select(f => f.FieldId));
        builder.AppendLine(string.Join(',', header.Select(EscapeCsv)));

        foreach (var record in records)
        {
            var cells = new List<string>
            {
                record.RecordId,
                record.Status.ToString(),
                record.Location?.Latitude.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                record.Location?.Longitude.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            };

            foreach (var field in fields)
            {
                cells.Add(CellText(record, field));
            }

            builder.AppendLine(string.Join(',', cells.Select(EscapeCsv)));
        }

        return builder.ToString();
    }

    /// <summary>Exports records to CSV emitting only the columns and headers specified by a field mapping.</summary>
    public static string ToMappedCsv(FormDefinition form, IEnumerable<FieldRecord> records, ExportFieldMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(mapping);

        if (mapping.Columns.Count == 0)
        {
            throw new ArgumentException("A field mapping must define at least one column.", nameof(mapping));
        }

        var fieldsById = form.Sections.SelectMany(s => s.Fields)
            .GroupBy(f => f.FieldId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var builder = new StringBuilder();
        builder.AppendLine(string.Join(',', mapping.Columns.Select(c => EscapeCsv(c.ResolvedHeader))));

        foreach (var record in records)
        {
            var cells = mapping.Columns.Select(c => MappedCell(record, c.Source, fieldsById));
            builder.AppendLine(string.Join(',', cells.Select(EscapeCsv)));
        }

        return builder.ToString();
    }

    /// <summary>Exports records to an RFC 7946 GeoJSON FeatureCollection.</summary>
    public static string ToGeoJson(FormDefinition form, IEnumerable<FieldRecord> records)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(records);

        var fields = form.Sections.SelectMany(s => s.Fields).ToList();
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "FeatureCollection");
            writer.WriteStartArray("features");

            foreach (var record in records)
            {
                WriteFeature(writer, record, fields);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Exports records to an OGC KML 2.2 document of placemarks.</summary>
    public static string ToKml(FormDefinition form, IEnumerable<FieldRecord> records)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(records);

        var fields = form.Sections.SelectMany(s => s.Fields).ToList();
        using var buffer = new MemoryStream();
        var settings = new XmlWriterSettings
        {
            Indent = true,
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        using (var writer = XmlWriter.Create(buffer, settings))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("kml", "http://www.opengis.net/kml/2.2");
            writer.WriteStartElement("Document");

            foreach (var record in records)
            {
                WritePlacemark(writer, record, fields);
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    internal static string CellText(FieldRecord record, FormField field)
    {
        if (FormFieldTypes.IsMedia(field.Type))
        {
            return string.Join(';', MediaFor(record, field).Select(m => m.FileName));
        }

        if (!record.Values.TryGetValue(field.FieldId, out var value) || value is null)
        {
            return string.Empty;
        }

        return value switch
        {
            string s => s,
            bool b => b ? "true" : "false",
            string[] arr => string.Join(';', arr),
            IEnumerable enumerable and not string => string.Join(';', enumerable.Cast<object?>().Select(ToText)),
            _ => ToText(value),
        };
    }

    internal static string NeutralizeFormula(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var first = value[0];
        if (first is not ('=' or '+' or '-' or '@' or '\t' or '\r' or '\n'))
        {
            return value;
        }

        // Preserve signed numeric literals such as negative coordinates.
        if (first is '+' or '-'
            && double.TryParse(value, NumberStyles.Float | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
        {
            return value;
        }

        return "'" + value;
    }

    private static string MappedCell(FieldRecord record, string source, Dictionary<string, FormField> fieldsById)
    {
        switch (source.ToUpperInvariant())
        {
            case "RECORD_ID":
                return record.RecordId;
            case "STATUS":
                return record.Status.ToString();
            case "LATITUDE":
                return record.Location?.Latitude.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            case "LONGITUDE":
                return record.Location?.Longitude.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            default:
                return fieldsById.TryGetValue(source, out var field) ? CellText(record, field) : string.Empty;
        }
    }

    private static void WritePlacemark(XmlWriter writer, FieldRecord record, List<FormField> fields)
    {
        writer.WriteStartElement("Placemark");
        writer.WriteElementString("name", record.RecordId);

        writer.WriteStartElement("ExtendedData");
        WriteKmlData(writer, "status", record.Status.ToString());
        foreach (var field in fields)
        {
            WriteKmlData(writer, field.FieldId, CellText(record, field));
        }

        writer.WriteEndElement();

        if (record.Location is { } location)
        {
            writer.WriteStartElement("Point");
            writer.WriteElementString(
                "coordinates",
                string.Create(CultureInfo.InvariantCulture, $"{location.Longitude},{location.Latitude}"));
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteKmlData(XmlWriter writer, string name, string value)
    {
        writer.WriteStartElement("Data");
        writer.WriteAttributeString("name", name);
        writer.WriteElementString("value", value);
        writer.WriteEndElement();
    }

    private static void WriteFeature(Utf8JsonWriter writer, FieldRecord record, List<FormField> fields)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "Feature");

        if (record.Location is { } location)
        {
            writer.WriteStartObject("geometry");
            writer.WriteString("type", "Point");
            writer.WriteStartArray("coordinates");
            writer.WriteNumberValue(location.Longitude);
            writer.WriteNumberValue(location.Latitude);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("geometry");
        }

        writer.WriteStartObject("properties");
        writer.WriteString("record_id", record.RecordId);
        writer.WriteString("status", record.Status.ToString());

        foreach (var field in fields)
        {
            writer.WritePropertyName(field.FieldId);
            WriteJsonValue(writer, record, field);
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteJsonValue(Utf8JsonWriter writer, FieldRecord record, FormField field)
    {
        if (FormFieldTypes.IsMedia(field.Type))
        {
            writer.WriteStartArray();
            foreach (var media in MediaFor(record, field))
            {
                writer.WriteStringValue(media.FileName);
            }

            writer.WriteEndArray();
            return;
        }

        if (!record.Values.TryGetValue(field.FieldId, out var value) || value is null)
        {
            writer.WriteNullValue();
            return;
        }

        WriteScalarOrArrayJson(writer, value);
    }

    private static void WriteScalarOrArrayJson(Utf8JsonWriter writer, object value)
    {
        switch (value)
        {
            case JsonElement element:
                element.WriteTo(writer);
                break;
            case bool b:
                writer.WriteBooleanValue(b);
                break;
            case string s:
                writer.WriteStringValue(s);
                break;
            case sbyte or byte or short or ushort or int or uint or long or ulong:
                writer.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                break;
            case float or double or decimal:
                writer.WriteNumberValue(Convert.ToDouble(value, CultureInfo.InvariantCulture));
                break;
            case IEnumerable enumerable:
                writer.WriteStartArray();
                foreach (var item in enumerable)
                {
                    writer.WriteStringValue(ToText(item));
                }

                writer.WriteEndArray();
                break;
            default:
                writer.WriteStringValue(ToText(value));
                break;
        }
    }

    private static IEnumerable<FieldMediaAttachment> MediaFor(FieldRecord record, FormField field)
        => record.Media.Where(m =>
            string.IsNullOrWhiteSpace(m.FieldId) ||
            string.Equals(m.FieldId, field.FieldId, StringComparison.OrdinalIgnoreCase));

    private static string ToText(object? value) => value switch
    {
        null => string.Empty,
        JsonElement element => element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.GetRawText(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static string EscapeCsv(string value)
    {
        var safe = NeutralizeFormula(value);
        if (safe.IndexOfAny(CsvQuoteChars) < 0)
        {
            return safe;
        }

        return $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
