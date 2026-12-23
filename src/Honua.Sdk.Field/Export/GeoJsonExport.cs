// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Export;

internal static class GeoJsonExport
{
    public static RecordTextExport Write(ExportSource source)
    {
        var warnings = source.WarnAboutAnswersOutsideTheForm();
        var sections = NameSections(source, warnings);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "FeatureCollection");
            writer.WriteStartArray("features");
            foreach (var row in source.Rows)
            {
                WriteFeature(writer, row, source.RecordFields, sections);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return new RecordTextExport(Encoding.UTF8.GetString(buffer.ToArray()), warnings);
    }

    private static List<(string Name, FormSection Section)> NameSections(ExportSource source, List<ExportWarning> warnings)
    {
        var used = new HashSet<string>(source.RecordFields.Select(field => field.FieldId), StringComparer.OrdinalIgnoreCase)
        {
            TableColumn.RecordId.Name,
            TableColumn.Status.Name,
        };
        return source.RepeatSections.Select(section => (UniqueName(section.SectionId), section)).ToList();

        string UniqueName(string sectionId)
        {
            var name = sectionId;
            while (!used.Add(name))
            {
                name += "_rows";
            }

            if (!string.Equals(name, sectionId, StringComparison.Ordinal))
            {
                warnings.Add(new ExportWarning(null, sectionId, $"Another property has this name, so the rows were exported as '{name}'."));
            }

            return name;
        }
    }

    private static void WriteFeature(
        Utf8JsonWriter writer,
        ExportRow row,
        IReadOnlyList<FormField> fields,
        List<(string Name, FormSection Section)> sections)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "Feature");
        WriteGeometry(writer, row);

        writer.WriteStartObject("properties");
        writer.WriteString(TableColumn.RecordId.Name, row.Record.RecordId);
        writer.WriteString(TableColumn.Status.Name, row.Record.Status.ToString());
        WriteAnswers(writer, row.Answers, fields);
        foreach (var (name, section) in sections)
        {
            WriteRepeatRows(writer, name, CapturedAnswers.OfRepeatRows(section, row.Record), section);
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteGeometry(Utf8JsonWriter writer, ExportRow row)
    {
        if (row.Record.Location is not { } location)
        {
            writer.WriteNull("geometry");
            return;
        }

        writer.WriteStartObject("geometry");
        writer.WriteString("type", "Point");
        writer.WriteStartArray("coordinates");
        writer.WriteNumberValue(location.Longitude);
        writer.WriteNumberValue(location.Latitude);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteRepeatRows(Utf8JsonWriter writer, string name, IEnumerable<CapturedAnswers> rows, FormSection section)
    {
        writer.WriteStartArray(name);
        foreach (var answers in rows)
        {
            writer.WriteStartObject();
            if (answers.RepeatRowId is not null)
            {
                writer.WriteString(TableColumn.RepeatRowId.Name, answers.RepeatRowId);
            }

            WriteAnswers(writer, answers, section.Fields);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteAnswers(Utf8JsonWriter writer, CapturedAnswers answers, IReadOnlyList<FormField> fields)
    {
        foreach (var field in fields)
        {
            writer.WritePropertyName(field.FieldId);
            if (FormFieldTypes.IsMedia(field.Type))
            {
                FieldValue.WriteJson(writer, ExportValue.MediaOf(answers, field).Select(ExportValue.MediaName).ToArray());
            }
            else if (answers.Values.GetValueOrDefault(field.FieldId) is JsonElement { ValueKind: not JsonValueKind.Undefined } element)
            {
                element.WriteTo(writer);
            }
            else
            {
                FieldValue.WriteJson(writer, answers.Values.GetValueOrDefault(field.FieldId));
            }
        }
    }
}
