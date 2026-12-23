// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Xml;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Export;

internal sealed class KmlExport
{
    private static readonly XmlWriterSettings Settings = new()
    {
        Indent = true,
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        NewLineHandling = NewLineHandling.Entitize,
    };

    private readonly List<ExportWarning> _warnings;
    private readonly NamedFields _recordFields;
    private readonly List<NamedSection> _repeatSections;

    private KmlExport(ExportSource source)
    {
        _warnings = source.WarnAboutAnswersOutsideTheForm();
        _recordFields = NameFields(source.RecordFields, TableColumn.Status.Name);
        var sectionNames = XmlNames(source.RepeatSections.Select(section => section.SectionId));
        _repeatSections = source.RepeatSections
            .Select(section => new NamedSection(
                section,
                sectionNames[section.SectionId],
                NameFields(section.Fields, TableColumn.RepeatRowId.Name, $"{section.SectionId}.")))
            .ToList();
    }

    public static RecordTextExport Write(ExportSource source)
    {
        var export = new KmlExport(source);
        using var buffer = new MemoryStream();
        using (var writer = XmlWriter.Create(buffer, Settings))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("kml", "http://www.opengis.net/kml/2.2");
            writer.WriteStartElement("Document");
            foreach (var row in source.Rows)
            {
                export.WritePlacemark(writer, row);
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return new RecordTextExport(Encoding.UTF8.GetString(buffer.ToArray()), export._warnings);
    }

    private void WritePlacemark(XmlWriter writer, ExportRow row)
    {
        var record = row.Record;
        writer.WriteStartElement("Placemark");
        writer.WriteElementString("name", Safe(record, TableColumn.RecordId.Name, record.RecordId));

        writer.WriteStartElement("ExtendedData");
        WriteData(writer, _recordFields.Names[TableColumn.Status.Name], record.Status.ToString());
        WriteAnswers(writer, row, _recordFields);
        foreach (var section in _repeatSections)
        {
            foreach (var answers in CapturedAnswers.OfRepeatRows(section.Section, record))
            {
                WriteRepeatRow(writer, new ExportRow(record, answers), section);
            }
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

    private void WriteRepeatRow(XmlWriter writer, ExportRow row, NamedSection section)
    {
        var prefix = string.Create(CultureInfo.InvariantCulture, $"{section.Name}[{row.Answers.RowIndex}].");
        var names = section.Fields.Names.ToDictionary(entry => entry.Key, entry => prefix + entry.Value, StringComparer.Ordinal);
        if (row.Answers.RepeatRowId is { } rowId)
        {
            var path = row.Answers.PathPrefix + TableColumn.RepeatRowId.Name;
            WriteData(writer, names[TableColumn.RepeatRowId.Name], Safe(row.Record, path, rowId));
        }

        WriteAnswers(writer, row, section.Fields with { Names = names });
    }

    private void WriteAnswers(XmlWriter writer, ExportRow row, NamedFields fields)
    {
        foreach (var field in fields.Fields)
        {
            var text = FieldValue.Text(ExportValue.Cell(row.Answers, field));
            WriteData(writer, fields.Names[field.FieldId], Safe(row.Record, row.Answers.PathPrefix + field.FieldId, text));
        }
    }

    private NamedFields NameFields(IReadOnlyList<FormField> fields, string fixedName, string pathPrefix = "")
        => new(fields, XmlNames([fixedName, .. fields.Select(field => field.FieldId)], pathPrefix));

    // Named once for the whole document, so a name means the same field in every placemark.
    private Dictionary<string, string> XmlNames(IEnumerable<string> names, string pathPrefix = "")
        => ExportValue.XmlNames(names, (name, message) => _warnings.Add(new ExportWarning(null, pathPrefix + name, message)));

    private string Safe(FieldRecord record, string name, string value)
        => ExportValue.XmlSafe(value, message => _warnings.Add(new ExportWarning(record.RecordId, name, message)));

    private static void WriteData(XmlWriter writer, string name, string value)
    {
        writer.WriteStartElement("Data");
        writer.WriteAttributeString("name", name);
        writer.WriteElementString("value", value);
        writer.WriteEndElement();
    }

    private sealed record NamedFields(IReadOnlyList<FormField> Fields, Dictionary<string, string> Names);

    private sealed record NamedSection(FormSection Section, string Name, NamedFields Fields);
}
