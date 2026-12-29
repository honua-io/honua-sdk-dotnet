// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Honua.Sdk.Field.Export;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Tests.Export;

public sealed class ExcelExporterTests
{
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static FormDefinition Form() => new()
    {
        FormId = "f",
        Name = "f",
        Sections =
        [
            new FormSection
            {
                SectionId = "s",
                Label = "s",
                Fields =
                [
                    new FormField { FieldId = "name", Label = "Name", Type = FormFieldType.Text },
                    new FormField { FieldId = "count", Label = "Count", Type = FormFieldType.Numeric },
                    new FormField { FieldId = "ok", Label = "OK", Type = FormFieldType.YesNo },
                    new FormField { FieldId = "tags", Label = "Tags", Type = FormFieldType.MultipleChoice },
                    new FormField { FieldId = "photo", Label = "Photo", Type = FormFieldType.Photo },
                ],
            },
        ],
    };

    private static FieldRecord Record()
    {
        var r = new FieldRecord { RecordId = "r1", FormId = "f", Status = RecordStatus.Submitted };
        r.Values["name"] = "Bridge, North";
        r.Values["count"] = 3;
        r.Values["ok"] = true;
        r.Values["tags"] = new[] { "a", "b" };
        r.Location = new FieldGeoPoint(45.5, -122.6);
        r.Media.Add(new FieldMediaAttachment { AttachmentId = "m1", FieldId = "photo", FileName = "p.jpg", MediaType = FieldMediaType.Photo });
        return r;
    }

    private static HashSet<string> PartNames(byte[] xlsx)
    {
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        return zip.Entries.Select(e => e.FullName).ToHashSet();
    }

    private static XDocument Part(byte[] xlsx, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        using var stream = zip.GetEntry(name)!.Open();
        return XDocument.Load(stream);
    }

    private static List<(string? Type, string Value)> Row(XDocument sheet, int rowIndex)
    {
        var row = sheet.Descendants(Ns + "row")
            .Single(r => (string?)r.Attribute("r") == rowIndex.ToString(CultureInfo.InvariantCulture));
        return row.Elements(Ns + "c").Select(c =>
        {
            var type = (string?)c.Attribute("t");
            var value = type == "inlineStr"
                ? c.Element(Ns + "is")?.Element(Ns + "t")?.Value ?? string.Empty
                : c.Element(Ns + "v")?.Value ?? string.Empty;
            return (type, value);
        }).ToList();
    }

    [Fact]
    public void Package_contains_required_ooxml_parts()
    {
        var xlsx = ExcelExporter.Export(Form(), [Record()]).Content.ToArray();
        var parts = PartNames(xlsx);

        Assert.Contains("[Content_Types].xml", parts);
        Assert.Contains("_rels/.rels", parts);
        Assert.Contains("xl/workbook.xml", parts);
        Assert.Contains("xl/_rels/workbook.xml.rels", parts);
        Assert.Contains("xl/worksheets/sheet1.xml", parts);

        var workbook = Part(xlsx, "xl/workbook.xml");
        Assert.Equal("Records", (string?)workbook.Descendants(Ns + "sheet").Single().Attribute("name"));
    }

    [Fact]
    public void Header_row_lists_fixed_columns_then_form_fields()
    {
        var sheet = Part(ExcelExporter.Export(Form(), [Record()]).Content.ToArray(), "xl/worksheets/sheet1.xml");
        var header = Row(sheet, 1).Select(c => c.Value).ToArray();

        Assert.Equal(
            new[] { "record_id", "status", "latitude", "longitude", "name", "count", "ok", "tags", "photo" },
            header);
        Assert.All(Row(sheet, 1), c => Assert.Equal("inlineStr", c.Type));
    }

    [Fact]
    public void Cells_are_typed_numbers_booleans_and_strings()
    {
        var sheet = Part(ExcelExporter.Export(Form(), [Record()]).Content.ToArray(), "xl/worksheets/sheet1.xml");
        var cells = Row(sheet, 2);

        Assert.Equal(("inlineStr", "r1"), cells[0]);
        Assert.Equal(("inlineStr", "Submitted"), cells[1]);
        Assert.Null(cells[2].Type);
        Assert.Equal(45.5, double.Parse(cells[2].Value, CultureInfo.InvariantCulture));
        Assert.Equal(-122.6, double.Parse(cells[3].Value, CultureInfo.InvariantCulture));
        Assert.Equal(("inlineStr", "Bridge, North"), cells[4]);
        Assert.Null(cells[5].Type);
        Assert.Equal(3.0, double.Parse(cells[5].Value, CultureInfo.InvariantCulture));
        Assert.Equal(("b", "1"), cells[6]);
        Assert.Equal(("inlineStr", "a;b"), cells[7]);
        Assert.Equal(("inlineStr", "p.jpg"), cells[8]);
    }

    [Fact]
    public void Missing_values_and_formula_injection_are_handled_safely()
    {
        var sparse = new FieldRecord { RecordId = "r2", FormId = "f" };
        sparse.Values["name"] = "=SUM(A1)";
        var sheet = Part(ExcelExporter.Export(Form(), [sparse]).Content.ToArray(), "xl/worksheets/sheet1.xml");
        var cells = Row(sheet, 2);

        Assert.Equal(("inlineStr", "r2"), cells[0]);
        Assert.Equal(("inlineStr", string.Empty), cells[2]);
        Assert.Equal(("inlineStr", string.Empty), cells[3]);
        Assert.Equal(("inlineStr", "'=SUM(A1)"), cells[4]);
    }

    [Fact]
    public void Sheet_name_is_sanitised_and_capped_at_31_chars()
    {
        var workbook = Part(ExcelExporter.Export(Form(), [], "Bad/Name:With*Chars [and a very long suffix here]").Content.ToArray(), "xl/workbook.xml");
        var name = (string)workbook.Descendants(Ns + "sheet").Single().Attribute("name")!;

        Assert.True(name.Length <= 31);
        Assert.DoesNotContain('/', name);
        Assert.DoesNotContain(':', name);
        Assert.DoesNotContain('*', name);
    }

    [Fact]
    public void ExportBinary_routes_xlsx_and_guards_arguments()
    {
        var bytes = RecordExporter.ExportBinary(Form(), [Record()], ExportFormat.Xlsx).Content.ToArray();
        Assert.True(RecordExporter.IsBinary(ExportFormat.Xlsx));
        Assert.Contains("xl/workbook.xml", PartNames(bytes));

        Assert.Throws<ArgumentException>(() => RecordExporter.Export(Form(), [Record()], ExportFormat.Xlsx));
        Assert.Throws<ArgumentException>(() => RecordExporter.ExportBinary(Form(), [Record()], ExportFormat.Csv));
        Assert.Throws<ArgumentNullException>(() => ExcelExporter.Export(null!, []));
        Assert.Throws<ArgumentNullException>(() => ExcelExporter.Export(Form(), null!));
        Assert.Throws<ArgumentException>(() => ExcelExporter.Export(Form(), [], "  "));
    }
}
