// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Field.Export;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;
using static Honua.Sdk.Field.Tests.FormRuleTestSupport;

namespace Honua.Sdk.Field.Tests.Export;

public sealed class RepeatRowExportTests
{
    private static readonly string[] ExpectedRows =
    [
        "r1|0|row-a|ʻōhiʻa lehua|12.5|true|2026-03-10|red;tall|a.jpg",
        "r1|1||koa, \"old\"\nstand|7|false|||",
        "r1|2|row-c|māmane|||||c.jpg",
    ];

    private static readonly string[] RowFields = ["species", "height", "alive", "seen", "tags", "photo"];

    private static readonly FormDefinition Inspection = Form(
        Section("site", false, Field("name")),
        Section(
            "trees",
            true,
            Field("species"),
            Field("height", FormFieldType.Numeric),
            Field("alive", FormFieldType.YesNo),
            Field("seen", FormFieldType.Date),
            Field("tags", FormFieldType.MultipleChoice),
            Field("photo", FormFieldType.Photo)));

    public static TheoryData<bool> BeforeAndAfterReload => new(false, true);

    [Theory]
    [MemberData(nameof(BeforeAndAfterReload))]
    public void Csv_WritesRepeatRowsToAChildTable(bool reloaded)
    {
        var export = RecordExporter.ToCsv(Inspection, Records(reloaded));

        Assert.Equal(["r1", "r2"], ExportReaders.Csv(export.Content).Select(row => row["record_id"]));
        Assert.DoesNotContain("species", export.Content, StringComparison.Ordinal);
        var trees = Assert.Single(export.ChildTables);
        Assert.Equal("trees", trees.SectionId);
        Assert.Equal(ExpectedRows, ExportReaders.Csv(trees.Content).Select(FlattenTableRow));
        Assert.Empty(export.Warnings);
    }

    [Theory]
    [MemberData(nameof(BeforeAndAfterReload))]
    public void MappedCsv_WritesMappedRepeatFieldsToAChildTable(bool reloaded)
    {
        var mapping = ExportFieldMapping.Of(("record_id", "ID"), ("name", "Site"), ("species", "Tree"), ("height", "Metres"));

        var export = RecordExporter.ToMappedCsv(Inspection, Records(reloaded), mapping);

        Assert.StartsWith("ID,Site", export.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Tree", export.Content, StringComparison.Ordinal);
        Assert.Equal(
            ["r1|0|row-a|ʻōhiʻa lehua|12.5", "r1|1||koa, \"old\"\nstand|7", "r1|2|row-c|māmane|"],
            ExportReaders.Csv(Assert.Single(export.ChildTables).Content)
                .Select(row => string.Join('|', row["ID"], row["row_index"], row["row_id"], row["Tree"], row["Metres"])));
        Assert.Empty(export.Warnings);
    }

    [Fact]
    public void MappedCsv_OnlyRepeatFields_KeepsTheRecordKeyInTheRecordTable()
    {
        var export = RecordExporter.ToMappedCsv(Inspection, Records(false), ExportFieldMapping.Of(("species", "Tree")));

        Assert.Equal(["r1", "r2"], ExportReaders.Csv(export.Content).Select(row => row["record_id"]));
        Assert.Equal(3, ExportReaders.Csv(Assert.Single(export.ChildTables).Content).Count);
    }

    [Fact]
    public void MappedCsv_UnknownSource_IsReported()
    {
        var warning = Assert.Single(RecordExporter.ToMappedCsv(Inspection, Records(false), ExportFieldMapping.Of(("colour", "Colour"))).Warnings);

        Assert.Equal("colour", warning.FieldId);
    }

    [Theory]
    [MemberData(nameof(BeforeAndAfterReload))]
    public void GeoJson_NestsRepeatRows(bool reloaded)
    {
        var export = RecordExporter.ToGeoJson(Inspection, Records(reloaded));

        using var document = JsonDocument.Parse(export.Content);
        var features = document.RootElement.GetProperty("features");
        var rows = features[0].GetProperty("properties").GetProperty("trees").EnumerateArray().ToArray();
        Assert.Equal(ExpectedRows, rows.Select((row, index) => string.Join('|',
            [
                "r1",
                index,
                row.TryGetProperty("row_id", out var rowId) ? rowId.GetString() : null,
                .. RowFields.Select(field => Flatten(row.GetProperty(field))),
            ])));
        Assert.Equal(JsonValueKind.Number, rows[0].GetProperty("height").ValueKind);
        Assert.Empty(features[1].GetProperty("properties").GetProperty("trees").EnumerateArray());
        Assert.Empty(export.Warnings);
    }

    [Theory]
    [MemberData(nameof(BeforeAndAfterReload))]
    public void Kml_NamesRepeatAnswersByRow(bool reloaded)
    {
        var export = RecordExporter.ToKml(Inspection, Records(reloaded));

        var data = ExportReaders.Placemarks(export.Content)[0];
        Assert.Equal(ExpectedRows, Enumerable.Range(0, 3).Select(index => string.Join('|',
            ["r1", index, data.GetValueOrDefault($"trees[{index}].row_id"), .. RowFields.Select(field => data[$"trees[{index}].{field}"])])));
        Assert.Empty(export.Warnings);
    }

    [Theory]
    [MemberData(nameof(BeforeAndAfterReload))]
    public void Workbook_WritesRepeatRowsToTheirOwnSheet(bool reloaded)
    {
        var export = ExcelExporter.Export(Inspection, Records(reloaded));

        var sheets = ExportReaders.Workbook(export.Content);
        Assert.Equal(["Records", "trees"], sheets.Keys);
        Assert.DoesNotContain("species", sheets["Records"][0].Keys);
        Assert.Equal(
            ExpectedRows.Select(row => row.Replace("|true|", "|1|").Replace("|false|", "|0|")),
            sheets["trees"].Select(FlattenTableRow));
        Assert.Empty(export.Warnings);
    }

    [Fact]
    public void Workbook_DeclaresEverySheetPart()
    {
        var parts = ExportReaders.Unzip(ExcelExporter.Export(Inspection, Records(false)).Content);

        Assert.Contains("/xl/worksheets/sheet2.xml", System.Text.Encoding.UTF8.GetString(parts["[Content_Types].xml"]), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(BeforeAndAfterReload))]
    public void Shapefile_WritesRepeatRowsToAnAttributeTable(bool reloaded)
    {
        var records = Records(reloaded);
        records[0].Repeats["trees"][0].Values["species"] = "koa";
        records[0].Repeats["trees"][2].Values["species"] = "mamane";

        var export = ShapefileExporter.Export(Inspection, records);

        var files = ExportReaders.Unzip(export.Content);
        Assert.DoesNotContain("species", ExportReaders.Dbf(files["records.dbf"])[0].Keys);
        Assert.Equal(
            ["r1|0|row-a|koa|12.5|true|2026-03-10|red;tall|a.jpg", ExpectedRows[1], "r1|2|row-c|mamane|||||c.jpg"],
            ExportReaders.Dbf(files["records_trees.dbf"]).Select(FlattenTableRow));
        Assert.Empty(export.Warnings);
    }

    [Fact]
    public void EveryFormat_ReportsAnswersTheFormDoesNotDeclare()
    {
        var record = Record(("name", "Hilo"), ("species", "koa"), ("retired", 4), ("blank", ""));
        record.Repeats["trees"] = [new FieldRepeatInstance { Values = { ["girth"] = 3 }, Media = { Photo("x1", "girth", "x.jpg") } }];
        record.Repeats["roads"] = [new FieldRepeatInstance { Values = { ["surface"] = "gravel" } }];
        record.Media.Add(new FieldMediaAttachment { AttachmentId = "x2", FieldId = "photo", RepeatFieldId = "trees", RepeatRowId = "gone" });

        IReadOnlyList<ExportWarning>[] warnings =
        [
            RecordExporter.ToCsv(Inspection, [record]).Warnings,
            RecordExporter.ToGeoJson(Inspection, [record]).Warnings,
            RecordExporter.ToKml(Inspection, [record]).Warnings,
            ExcelExporter.Export(Inspection, [record]).Warnings,
            ShapefileExporter.Export(Inspection, [record]).Warnings,
        ];

        Assert.All(warnings, reported =>
        {
            Assert.Equal(["girth", "photo", "retired", "roads", "species", "trees[0].girth"], reported.Select(warning => warning.FieldId).Order(StringComparer.Ordinal));
            Assert.All(reported, warning => Assert.Equal("r1", warning.RecordId));
        });
    }

    [Fact]
    public void GeoJson_SectionNamedLikeAField_KeepsBothAndReportsTheRename()
    {
        var form = Form(Section("site", false, Field("trees", FormFieldType.Numeric)), Section("trees", true, Field("species")));
        var record = Record(("trees", 2));
        record.Repeats["trees"] = [new FieldRepeatInstance { Values = { ["species"] = "koa" } }];

        var export = RecordExporter.ToGeoJson(form, [record]);

        using var document = JsonDocument.Parse(export.Content);
        var properties = document.RootElement.GetProperty("features")[0].GetProperty("properties");
        Assert.Equal(2, properties.GetProperty("trees").GetInt32());
        Assert.Equal("koa", properties.GetProperty("trees_rows")[0].GetProperty("species").GetString());
        Assert.Contains("trees_rows", Assert.Single(export.Warnings).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Workbook_SectionNamesThatClashOrAreTooLong_GetUniqueSheets()
    {
        var form = Form(
            Section("records", true, Field("a")),
            Section("defects/on the north side of the bridge", true, Field("b")),
            Section("defects on the north side of the bridge", true, Field("c")),
            Section("'quoted'", true, Field("d")),
            Section(new string('a', 30) + "🌳", true, Field("e")));

        var export = ExcelExporter.Export(form, []);

        var names = ExportReaders.Workbook(export.Content).Keys.ToArray();
        Assert.Equal(6, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(names, name => Assert.True(name.Length <= 31));
        Assert.Contains("quoted", names);
        Assert.Contains(new string('a', 30), names);
        Assert.Equal(5, export.Warnings.Count);
    }

    [Fact]
    public void Workbook_TextLongerThanACell_IsCutAndReported()
    {
        var record = Record(("name", "=" + new string('a', 32_765) + "😀"));

        var export = ExcelExporter.Export(Inspection, [record]);

        Assert.Equal("'=" + new string('a', 32_765), ExportReaders.Workbook(export.Content)["Records"][0]["name"]);
        var warning = Assert.Single(export.Warnings);
        Assert.Equal(("r1", "name"), (warning.RecordId, warning.FieldId));
    }

    [Fact]
    public void Workbook_NumberLongerThanACellKeeps_IsWrittenAsText()
    {
        var export = ExcelExporter.Export(Inspection, [Record(("name", 9007199254740993L))]);

        Assert.Equal("9007199254740993", ExportReaders.Workbook(export.Content)["Records"][0]["name"]);
    }

    [Fact]
    public void XmlFormats_ReplaceCharactersXmlDoesNotAllowAndReportThem()
    {
        var record = Record(("name", "01\u001d17\r\n😀"));

        var kml = RecordExporter.ToKml(Inspection, [record]);
        var workbook = ExcelExporter.Export(Inspection, [record]);

        Assert.Equal("01\uFFFD17\r\n😀", ExportReaders.Placemarks(kml.Content)[0]["name"]);
        Assert.Equal("01\uFFFD17\r\n😀", ExportReaders.Workbook(workbook.Content)["Records"][0]["name"]);
        Assert.Equal("name", Assert.Single(kml.Warnings).FieldId);
        Assert.Equal("name", Assert.Single(workbook.Warnings).FieldId);
    }

    [Fact]
    public void XmlFormats_KeepNamesDistinctWhenTheirReplacedCharactersMatch()
    {
        var form = FormOf(Field("a\u0001b"), Field("a\u0002b"), Field("a\uFFFDb"));
        var record = Record(("a\u0001b", "first"), ("a\u0002b", "second"), ("a\uFFFDb", "third"));

        var placemark = ExportReaders.Placemarks(RecordExporter.ToKml(form, [record]).Content)[0];
        var row = ExportReaders.Workbook(ExcelExporter.Export(form, [record]).Content)["Records"][0];

        Assert.Equal(("first", "second", "third"), (placemark["a\uFFFDb_2"], placemark["a\uFFFDb_3"], placemark["a\uFFFDb"]));
        Assert.Equal(("first", "second", "third"), (row["a\uFFFDb_2"], row["a\uFFFDb_3"], row["a\uFFFDb"]));
    }

    [Fact]
    public void Kml_KeepsRepeatRowNamesDistinctAndStableWhenTheirReplacedCharactersMatch()
    {
        var form = Form(Section("s\u0001", true, Field("note")), Section("s\u0002", true, Field("note")));
        var full = Record();
        full.Repeats["s\u0001"] = [new FieldRepeatInstance { Values = { ["note"] = "first" } }];
        full.Repeats["s\u0002"] = [new FieldRepeatInstance { Values = { ["note"] = "second" } }];
        var partial = Record();
        partial.Repeats["s\u0002"] = [new FieldRepeatInstance { Values = { ["note"] = "only second" } }];

        var placemarks = ExportReaders.Placemarks(RecordExporter.ToKml(form, [full, partial]).Content);

        Assert.Equal(("first", "second"), (placemarks[0]["s\uFFFD[0].note"], placemarks[0]["s\uFFFD_2[0].note"]));
        Assert.Equal("only second", placemarks[1]["s\uFFFD_2[0].note"]);
    }

    [Fact]
    public void TextFormats_CarryControlCharactersInFieldNames()
    {
        var form = FormOf(Field("a\u0001b"), Field("a\u0002b"));
        var record = Record(("a\u0001b", "first"), ("a\u0002b", "second"));

        var csv = ExportReaders.Csv(RecordExporter.ToCsv(form, [record]).Content)[0];
        using var geoJson = JsonDocument.Parse(RecordExporter.ToGeoJson(form, [record]).Content);
        var properties = geoJson.RootElement.GetProperty("features")[0].GetProperty("properties");

        Assert.Equal(("first", "second"), (csv["a\u0001b"], csv["a\u0002b"]));
        Assert.Equal(("first", "second"), (properties.GetProperty("a\u0001b").GetString(), properties.GetProperty("a\u0002b").GetString()));
    }

    [Fact]
    public void XmlFormats_ReplaceFieldNameCharactersXmlDoesNotAllowAndReportThem()
    {
        var form = FormOf(Field("a\u001db"));
        var record = Record(("a\u001db", "x"));

        var kml = RecordExporter.ToKml(form, [record]);
        var workbook = ExcelExporter.Export(form, [record]);

        Assert.Equal("x", ExportReaders.Placemarks(kml.Content)[0]["a\uFFFDb"]);
        Assert.Equal("x", ExportReaders.Workbook(workbook.Content)["Records"][0]["a\uFFFDb"]);
        Assert.Single(kml.Warnings);
        Assert.Single(workbook.Warnings);
    }

    [Theory]
    [MemberData(nameof(BeforeAndAfterReload))]
    public void GeoJson_StructuredAnswer_KeepsItsParts(bool reloaded)
    {
        var form = FormOf(Field("address", FormFieldType.Address));
        var record = Record(("address", new FieldAddressValue { Lines = ["1 Bay St", "Unit 2"], Locality = "Hilo" }));

        using var document = JsonDocument.Parse(RecordExporter.ToGeoJson(form, [reloaded ? Reload(record, JsonSerializerOptions.Web) : record]).Content);

        var address = document.RootElement.GetProperty("features")[0].GetProperty("properties").GetProperty("address");
        Assert.Equal("Unit 2", address.GetProperty("lines")[1].GetString());
    }

    [Fact]
    public void EveryFormat_SkipsAnEmptyRowAndAnUndefinedAnswer()
    {
        var record = Record(("name", default(JsonElement)));
        record.Repeats["trees"] = [null!, new FieldRepeatInstance { Values = { ["species"] = "koa" } }];

        Assert.Contains("koa", RecordExporter.ToGeoJson(Inspection, [record]).Content, StringComparison.Ordinal);
        Assert.Contains("trees[1].species", RecordExporter.ToKml(Inspection, [record]).Content, StringComparison.Ordinal);
        Assert.Equal("1", Assert.Single(ExportReaders.Csv(RecordExporter.ToCsv(Inspection, [record]).ChildTables[0].Content))["row_index"]);
        Assert.True(FormValidator.Validate(Inspection, record).IsValid);
    }

    [Fact]
    public void Shapefile_SectionNamesThatClashAsFileNames_AreRenamedAndReported()
    {
        var form = Form(Section("a/b", true, Field("x")), Section("a_b", true, Field("y")), Section("a|b", true, Field("z")), Section("c.", true, Field("w")));

        var export = ShapefileExporter.Export(form, []);

        var files = ExportReaders.Unzip(export.Content).Keys;
        Assert.Contains("records_a_b.dbf", files);
        Assert.Contains("records_a_b_rows.dbf", files);
        Assert.Contains("records_a_b_rows2.dbf", files);
        Assert.Contains("records_c.dbf", files);
        Assert.Equal(["a/b", "a_b", "a|b", "c."], export.Warnings.Select(warning => warning.FieldId));
    }

    private static FormField Field(string fieldId, FormFieldType type = FormFieldType.Text)
        => new() { FieldId = fieldId, Label = fieldId, Type = type };

    private static FieldMediaAttachment Photo(string attachmentId, string fieldId, string fileName)
        => new() { AttachmentId = attachmentId, FieldId = fieldId, FileName = fileName };

    private static FieldRecord[] Records(bool reloaded)
    {
        var record = Record(("name", "Hilo"));
        record.Repeats["trees"] =
        [
            new FieldRepeatInstance
            {
                RepeatRowId = "row-a",
                Values =
                {
                    ["species"] = "ʻōhiʻa lehua",
                    ["height"] = 12.5,
                    ["alive"] = true,
                    ["seen"] = new DateOnly(2026, 3, 10),
                    ["tags"] = new[] { "red", "tall" },
                },
                Media = { Photo("a", "photo", "a.jpg") },
            },
            new FieldRepeatInstance { Values = { ["species"] = "koa, \"old\"\nstand", ["height"] = 7, ["alive"] = false } },
            new FieldRepeatInstance { RepeatRowId = "row-c", Values = { ["species"] = "māmane" } },
        ];
        record.Media.Add(Photo("c", "photo", "c.jpg") with { RepeatFieldId = "trees", RepeatRowId = "row-c" });
        FieldRecord[] records = [record, new FieldRecord { RecordId = "r2", FormId = "inspection" }];
        return reloaded ? records.Select(item => Reload(item)).ToArray() : records;
    }

    private static string FlattenTableRow(Dictionary<string, string> row)
        => string.Join('|', RowFields.Prepend("row_id").Prepend("row_index").Prepend("record_id").Select(column => row[column]));

    private static string Flatten(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => string.Join(';', value.EnumerateArray().Select(item => item.ToString())),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => value.ToString(),
    };
}
