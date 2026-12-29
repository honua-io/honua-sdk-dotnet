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
        var fields = NameFields(source.RecordFields, [TableColumn.RecordId.Name, TableColumn.Status.Name], string.Empty, warnings);
        var sections = NameSections(source, fields, warnings);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "FeatureCollection");
            writer.WriteStartArray("features");
            foreach (var row in source.Rows)
            {
                WriteFeature(writer, row, fields, sections);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return new RecordTextExport(Encoding.UTF8.GetString(buffer.ToArray()), warnings);
    }

    private static List<NamedField> NameFields(
        IReadOnlyList<FormField> fields, string[] taken, string pathPrefix, List<ExportWarning> warnings)
    {
        var names = ExportValue.DistinctNames(
            [.. taken, .. fields.Select(field => field.FieldId)],
            (name, message) => warnings.Add(new ExportWarning(null, pathPrefix + name, message)));
        return fields.Zip(names.Skip(taken.Length), (field, name) => new NamedField(name, field)).ToList();
    }

    private static List<NamedSection> NameSections(ExportSource source, List<NamedField> fields, List<ExportWarning> warnings)
    {
        var used = new HashSet<string>(fields.Select(field => field.Name), StringComparer.OrdinalIgnoreCase)
        {
            TableColumn.RecordId.Name,
            TableColumn.Status.Name,
        };
        return source.RepeatSections
            .Select(section => new NamedSection(
                NameRows(section.SectionId),
                section,
                NameFields(section.Fields, [TableColumn.RepeatRowId.Name], $"{section.SectionId}.", warnings)))
            .ToList();

        string NameRows(string sectionId)
        {
            var name = ExportValue.UniqueName(sectionId, used);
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
        List<NamedField> fields,
        List<NamedSection> sections)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "Feature");
        WriteGeometry(writer, row);

        writer.WriteStartObject("properties");
        writer.WriteString(TableColumn.RecordId.Name, row.Record.RecordId);
        writer.WriteString(TableColumn.Status.Name, row.Record.Status.ToString());
        WriteAnswers(writer, row.Answers, fields);
        foreach (var section in sections)
        {
            WriteRepeatRows(writer, section, CapturedAnswers.OfRepeatRows(section.Section, row.Record));
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteGeometry(Utf8JsonWriter writer, ExportRow row)
    {
        if (row.Record.Geometry is { } geometry)
        {
            writer.WritePropertyName("geometry");
            geometry.WriteTo(writer);
            return;
        }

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

    private static void WriteRepeatRows(Utf8JsonWriter writer, NamedSection section, IEnumerable<CapturedAnswers> rows)
    {
        writer.WriteStartArray(section.Name);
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

    private static void WriteAnswers(Utf8JsonWriter writer, CapturedAnswers answers, List<NamedField> fields)
    {
        foreach (var (name, field) in fields)
        {
            writer.WritePropertyName(name);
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

    private sealed record NamedField(string Name, FormField Field);

    private sealed record NamedSection(string Name, FormSection Section, List<NamedField> Fields);
}
