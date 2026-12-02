// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Export;

/// <summary>Exports captured field records to a dependency-free Office Open XML (.xlsx) workbook.</summary>
public static class ExcelExporter
{
    private const string SpreadsheetMlNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";
    private static readonly string[] FixedColumns = ["record_id", "status", "latitude", "longitude"];

    /// <summary>Exports records to an .xlsx workbook byte array.</summary>
    public static byte[] Export(FormDefinition form, IEnumerable<FieldRecord> records, string sheetName = "Records")
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentException.ThrowIfNullOrWhiteSpace(sheetName);

        var fields = form.Sections.SelectMany(s => s.Fields).ToList();
        var headers = FixedColumns.Concat(fields.Select(f => f.FieldId)).ToList();

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(zip, "[Content_Types].xml", ContentTypes());
            AddEntry(zip, "_rels/.rels", RootRelationships());
            AddEntry(zip, "xl/workbook.xml", Workbook(sheetName));
            AddEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRelationships());
            AddEntry(zip, "xl/worksheets/sheet1.xml", Worksheet(fields, headers, records));
        }

        return buffer.ToArray();
    }

    private static void AddEntry(ZipArchive zip, string path, string content)
    {
        using var stream = zip.CreateEntry(path, CompressionLevel.Optimal).Open();
        stream.Write(Encoding.UTF8.GetBytes(content));
    }

    private static string ContentTypes() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
          <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
        </Types>
        """;

    private static string RootRelationships() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
        </Relationships>
        """;

    private static string WorkbookRelationships() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
        </Relationships>
        """;

    private static string Workbook(string sheetName)
    {
        var safe = SanitizeSheetName(sheetName);
        var output = new StringBuilder();
        using var writer = XmlWriter.Create(output, Settings());
        writer.WriteStartElement(null, "workbook", SpreadsheetMlNamespace);
        writer.WriteAttributeString("xmlns", "r", null, RelationshipsNamespace);
        writer.WriteStartElement("sheets", SpreadsheetMlNamespace);
        writer.WriteStartElement("sheet", SpreadsheetMlNamespace);
        writer.WriteAttributeString("name", safe);
        writer.WriteAttributeString("sheetId", "1");
        writer.WriteAttributeString("r", "id", RelationshipsNamespace, "rId1");
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.Flush();
        return Declaration + output;
    }

    private static string Worksheet(List<FormField> fields, List<string> headers, IEnumerable<FieldRecord> records)
    {
        var output = new StringBuilder();
        using var writer = XmlWriter.Create(output, Settings());
        writer.WriteStartElement(null, "worksheet", SpreadsheetMlNamespace);
        writer.WriteStartElement("sheetData", SpreadsheetMlNamespace);

        var rowIndex = 1;
        WriteRow(writer, rowIndex++, headers.Select(Cell.Text));

        foreach (var record in records)
        {
            var cells = new List<Cell>
            {
                Cell.Text(record.RecordId),
                Cell.Text(record.Status.ToString()),
                NumberOrBlank(record.Location?.Latitude),
                NumberOrBlank(record.Location?.Longitude),
            };

            foreach (var field in fields)
            {
                cells.Add(CellFor(record, field));
            }

            WriteRow(writer, rowIndex++, cells);
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.Flush();
        return Declaration + output;
    }

    private static void WriteRow(XmlWriter writer, int rowIndex, IEnumerable<Cell> cells)
    {
        writer.WriteStartElement("row", SpreadsheetMlNamespace);
        writer.WriteAttributeString("r", rowIndex.ToString(CultureInfo.InvariantCulture));

        var column = 0;
        foreach (var cell in cells)
        {
            var reference = string.Create(CultureInfo.InvariantCulture, $"{ColumnName(column++)}{rowIndex}");
            cell.Write(writer, reference);
        }

        writer.WriteEndElement();
    }

    private static Cell CellFor(FieldRecord record, FormField field)
    {
        if (record.Values.TryGetValue(field.FieldId, out var value)
            && value is not null
            && !FormFieldTypes.IsMedia(field.Type))
        {
            switch (value)
            {
                case bool b:
                    return b ? Cell.True : Cell.False;
                case JsonElement { ValueKind: JsonValueKind.Number } element:
                    return Cell.Number(element.GetDouble());
                case JsonElement { ValueKind: JsonValueKind.True }:
                    return Cell.True;
                case JsonElement { ValueKind: JsonValueKind.False }:
                    return Cell.False;
                case sbyte or byte or short or ushort or int or uint or long or ulong:
                    return Cell.Number(Convert.ToDouble(value, CultureInfo.InvariantCulture));
                case float or double or decimal:
                    return Cell.Number(Convert.ToDouble(value, CultureInfo.InvariantCulture));
                case string or IEnumerable:
                    break;
            }
        }

        return Cell.Text(RecordExporter.CellText(record, field));
    }

    private static Cell NumberOrBlank(double? value)
        => value is { } v ? Cell.Number(v) : Cell.Text(string.Empty);

    private static string SanitizeSheetName(string name)
    {
        var cleaned = new string(name.Select(c => "[]:*?/\\".Contains(c, StringComparison.Ordinal) ? ' ' : c).ToArray()).Trim();
        if (cleaned.Length == 0)
        {
            cleaned = "Records";
        }

        return cleaned.Length <= 31 ? cleaned : cleaned[..31];
    }

    private static string ColumnName(int index)
    {
        Span<char> buffer = stackalloc char[16];
        var position = buffer.Length;
        for (var i = index; ; i = (i / 26) - 1)
        {
            buffer[--position] = (char)('A' + (i % 26));
            if (i < 26)
            {
                break;
            }
        }

        return new string(buffer[position..]);
    }

    private static XmlWriterSettings Settings()
        => new() { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment, Indent = false };

    private enum CellKind
    {
        Number,
        Boolean,
        InlineText,
    }

    private readonly struct Cell
    {
        private readonly CellKind _kind;
        private readonly string _value;

        private Cell(CellKind kind, string value)
        {
            _kind = kind;
            _value = value;
        }

        public static Cell Number(double value)
            => new(CellKind.Number, value.ToString("R", CultureInfo.InvariantCulture));

        public static Cell True => new(CellKind.Boolean, "1");

        public static Cell False => new(CellKind.Boolean, "0");

        public static Cell Text(string value)
            => new(CellKind.InlineText, RecordExporter.NeutralizeFormula(value));

        public void Write(XmlWriter writer, string reference)
        {
            writer.WriteStartElement("c", SpreadsheetMlNamespace);
            writer.WriteAttributeString("r", reference);

            if (_kind == CellKind.InlineText)
            {
                writer.WriteAttributeString("t", "inlineStr");
                writer.WriteStartElement("is", SpreadsheetMlNamespace);
                writer.WriteStartElement("t", SpreadsheetMlNamespace);
                writer.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
                writer.WriteString(_value);
                writer.WriteEndElement();
                writer.WriteEndElement();
            }
            else
            {
                if (_kind == CellKind.Boolean)
                {
                    writer.WriteAttributeString("t", "b");
                }

                writer.WriteElementString("v", SpreadsheetMlNamespace, _value);
            }

            writer.WriteEndElement();
        }
    }
}
