// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.IO.Compression;
using System.Text;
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
    private const int MaxCellCharacters = 32_767;
    private const int MaxSheetNameLength = 31;
    private const double LargestExactInteger = 999_999_999_999_999;

    /// <summary>Exports records to an .xlsx workbook with one additional sheet per repeatable section.</summary>
    public static RecordBinaryExport Export(FormDefinition form, IEnumerable<FieldRecord> records, string sheetName = "Records")
    {
        var source = new ExportSource(form, records);
        ArgumentException.ThrowIfNullOrWhiteSpace(sheetName);

        var warnings = source.WarnForPointFormat();
        var sheetNames = NameSheets(sheetName, source, warnings);
        ExportTable[] tables =
        [
            source.RecordTable(TableColumn.RecordId, TableColumn.Status, TableColumn.Latitude, TableColumn.Longitude)
                .WithDistinctNames(warnings),
            .. source.RepeatSections.Select(section => source.ChildTable(section).WithDistinctNames(warnings)),
        ];

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(zip, "[Content_Types].xml", ContentTypes(tables.Length));
            AddEntry(zip, "_rels/.rels", RootRelationships());
            AddEntry(zip, "xl/workbook.xml", Workbook(sheetNames));
            AddEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRelationships(tables.Length));
            for (var i = 0; i < tables.Length; i++)
            {
                AddEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", Worksheet(tables[i], warnings));
            }
        }

        return new RecordBinaryExport(buffer.ToArray(), warnings);
    }

    private static List<string> NameSheets(string recordSheetName, ExportSource source, List<ExportWarning> warnings)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new List<string> { UniqueSheetName(recordSheetName, used) };
        foreach (var sectionId in source.RepeatSections.Select(section => section.SectionId))
        {
            var name = UniqueSheetName(sectionId, used);
            names.Add(name);
            if (!string.Equals(name, sectionId, StringComparison.Ordinal))
            {
                warnings.Add(new ExportWarning(null, sectionId, $"The section name is not a usable sheet name, so the sheet is named '{name}'."));
            }
        }

        return names;
    }

    private static string UniqueSheetName(string requested, HashSet<string> used)
    {
        var baseName = SanitizeSheetName(requested);
        var name = baseName;
        for (var suffix = 2; !used.Add(name); suffix++)
        {
            var tag = string.Create(CultureInfo.InvariantCulture, $" {suffix}");
            name = FitSheetName(baseName, MaxSheetNameLength - tag.Length) + tag;
        }

        return name;
    }

    private static void AddEntry(ZipArchive zip, string path, string content)
    {
        using var stream = zip.CreateEntry(path, CompressionLevel.Optimal).Open();
        stream.Write(Encoding.UTF8.GetBytes(content));
    }

    private static string ContentTypes(int sheetCount) =>
        $"""
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
          {ForEachSheet(sheetCount, number => $"<Override PartName=\"/xl/worksheets/sheet{number}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>")}
        </Types>
        """;

    private static string RootRelationships() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
        </Relationships>
        """;

    private static string WorkbookRelationships(int sheetCount) =>
        $"""
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          {ForEachSheet(sheetCount, number => $"<Relationship Id=\"rId{number}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{number}.xml\"/>")}
        </Relationships>
        """;

    private static string ForEachSheet(int sheetCount, Func<int, string> element)
        => string.Concat(Enumerable.Range(1, sheetCount).Select(element));

    private static string Workbook(List<string> sheetNames)
    {
        var output = new StringBuilder();
        using var writer = XmlWriter.Create(output, Settings());
        writer.WriteStartElement(null, "workbook", SpreadsheetMlNamespace);
        writer.WriteAttributeString("xmlns", "r", null, RelationshipsNamespace);
        writer.WriteStartElement("sheets", SpreadsheetMlNamespace);
        for (var number = 1; number <= sheetNames.Count; number++)
        {
            writer.WriteStartElement("sheet", SpreadsheetMlNamespace);
            writer.WriteAttributeString("name", sheetNames[number - 1]);
            writer.WriteAttributeString("sheetId", number.ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("r", "id", RelationshipsNamespace, string.Create(CultureInfo.InvariantCulture, $"rId{number}"));
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.Flush();
        return Declaration + output;
    }

    private static string Worksheet(ExportTable table, List<ExportWarning> warnings)
    {
        var output = new StringBuilder();
        using var writer = XmlWriter.Create(output, Settings());
        writer.WriteStartElement(null, "worksheet", SpreadsheetMlNamespace);
        writer.WriteStartElement("sheetData", SpreadsheetMlNamespace);

        var rowIndex = 1;
        var names = ExportValue.XmlNames(table.Columns.Select(column => column.Name), WarnAboutName);
        WriteRow(writer, rowIndex++, table.Columns.Select(column => Cell.Text(FitCell(names[column.Name], message => WarnAboutName(column.Source, message)))));

        foreach (var row in table.Rows)
        {
            WriteRow(writer, rowIndex++, table.Columns.Select(column => CellFor(row, column, warnings)));
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.Flush();
        return Declaration + output;

        void WarnAboutName(string name, string message) => warnings.Add(new ExportWarning(null, name, message));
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

    private static Cell CellFor(ExportRow row, TableColumn column, List<ExportWarning> warnings)
    {
        var value = FieldValue.Canonical(column.Value(row));
        return value switch
        {
            bool flag => flag ? Cell.True : Cell.False,
            FieldNumber number when IsExactInACell(number.Value) => Cell.Number(number.Value),
            _ => Cell.Text(FitCell(FieldValue.Text(value), Warn)),
        };

        void Warn(string message)
            => warnings.Add(new ExportWarning(row.Record.RecordId, row.Answers.PathPrefix + column.Name, message));
    }

    // Spreadsheets keep 15 significant digits, so a longer identifier is written as text.
    private static bool IsExactInACell(double value)
        => double.IsFinite(value) && (Math.Abs(value) <= LargestExactInteger || !double.IsInteger(value));

    // A text cell is never read as a formula, and a leading sign is common in telephone numbers.
    private static string NeutralizeCell(string value)
        => value is ['+' or '-', ..] ? value : ExportValue.NeutralizeFormula(value);

    private static string FitCell(string value, Action<string> warn)
    {
        var safe = ExportValue.XmlSafe(value, warn);
        var formulaPrefixLength = NeutralizeCell(safe).Length - safe.Length;
        var cut = ExportValue.CutToFit(safe, MaxCellCharacters - formulaPrefixLength, rune => rune.Utf16SequenceLength);
        if (cut.Length < safe.Length)
        {
            warn($"Text of {safe.Length} characters was cut to {cut.Length}, the most a cell holds.");
        }

        return cut;
    }

    private static string SanitizeSheetName(string name)
    {
        var cleaned = new string(name.Select(c => "[]:*?/\\".Contains(c, StringComparison.Ordinal) ? ' ' : c).ToArray());
        cleaned = ExportValue.XmlSafe(cleaned, _ => { }).Trim(' ', '\'');
        if (cleaned.Length == 0)
        {
            cleaned = "Records";
        }

        return FitSheetName(cleaned, MaxSheetNameLength);
    }

    private static string FitSheetName(string name, int length)
        => ExportValue.CutToFit(name, length, rune => rune.Utf16SequenceLength).TrimEnd(' ', '\'');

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
        => new() { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment, Indent = false, NewLineHandling = NewLineHandling.Entitize };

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
            => new(CellKind.InlineText, NeutralizeCell(value));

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
