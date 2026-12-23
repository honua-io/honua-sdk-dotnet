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

    private readonly ExportSource _source;
    private readonly List<ExportWarning> _warnings;

    private KmlExport(ExportSource source)
    {
        _source = source;
        _warnings = source.WarnAboutAnswersOutsideTheForm();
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
        var data = DataOf(row).ToList();
        var names = ExportValue.XmlNames(data.Select(entry => entry.Name), (name, message) => _warnings.Add(new ExportWarning(record.RecordId, name, message)));
        foreach (var (name, value) in data)
        {
            WriteData(writer, names[name], Safe(record, name, value));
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

    private IEnumerable<(string Name, string Value)> DataOf(ExportRow row)
    {
        var repeatRows = _source.RepeatSections.SelectMany(section =>
            CapturedAnswers.OfRepeatRows(section, row.Record).SelectMany(answers => RepeatRowData(answers, section)));
        return [(TableColumn.Status.Name, row.Record.Status.ToString()), .. AnswerData(row.Answers, _source.RecordFields), .. repeatRows];
    }

    private static IEnumerable<(string Name, string Value)> RepeatRowData(CapturedAnswers answers, FormSection section)
    {
        var data = AnswerData(answers, section.Fields);
        return answers.RepeatRowId is { } rowId
            ? data.Prepend((answers.PathPrefix + TableColumn.RepeatRowId.Name, rowId))
            : data;
    }

    private static IEnumerable<(string Name, string Value)> AnswerData(CapturedAnswers answers, IReadOnlyList<FormField> fields)
        => fields.Select(field => (answers.PathPrefix + field.FieldId, FieldValue.Text(ExportValue.Cell(answers, field))));

    private string Safe(FieldRecord record, string name, string value)
        => ExportValue.XmlSafe(value, message => _warnings.Add(new ExportWarning(record.RecordId, name, message)));

    private static void WriteData(XmlWriter writer, string name, string value)
    {
        writer.WriteStartElement("Data");
        writer.WriteAttributeString("name", name);
        writer.WriteElementString("value", value);
        writer.WriteEndElement();
    }
}
