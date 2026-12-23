// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Honua.Sdk.Field.Export;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Tests.Export;

public sealed class ShapefileExporterTests
{
    private static FormDefinition Form() => new()
    {
        FormId = "field-site",
        Name = "Field Site",
        Sections =
        [
            new FormSection
            {
                SectionId = "details",
                Label = "Site details",
                Fields = [new FormField { FieldId = "site_name", Label = "Site name", Type = FormFieldType.Text }],
            },
        ],
    };

    private static FormSection Section(string sectionId, bool repeatable, params string[] fieldIds)
        => FormRuleTestSupport.Section(sectionId, repeatable, fieldIds.Select(id => new FormField { FieldId = id, Label = id }).ToArray());

    private static FieldRecord Record(string id, string siteName, FieldGeoPoint? location) => new()
    {
        RecordId = id,
        FormId = "field-site",
        Status = RecordStatus.Submitted,
        Location = location,
        Values = { ["site_name"] = siteName },
    };

    private static Dictionary<string, byte[]> Unzip(RecordBinaryExport export)
    {
        using var archive = new ZipArchive(new MemoryStream(export.Content.ToArray()), ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(e => e.Name, e =>
        {
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        });
    }

    [Fact]
    public void Bundles_the_three_shapefile_members()
    {
        var files = Unzip(ShapefileExporter.Export(Form(), [Record("r1", "Alpha", new FieldGeoPoint(10, 20))]));

        Assert.Contains("records.shp", files.Keys);
        Assert.Contains("records.shx", files.Keys);
        Assert.Contains("records.dbf", files.Keys);
    }

    [Fact]
    public void CoordinateSystemFile_NamesWgs84WithDegreesBesideTheShapesOnly()
    {
        var form = Form() with { Sections = [.. Form().Sections, Section("trees", repeatable: true, "species")] };

        var files = Unzip(ShapefileExporter.Export(form, [Record("r1", "Alpha", new FieldGeoPoint(10, 20))], "sites"));

        Assert.Equal(["sites.prj"], files.Keys.Where(name => name.EndsWith(".prj", StringComparison.Ordinal)));
        Assert.Equal(
            """GEOGCS["GCS_WGS_1984",DATUM["D_WGS_1984",SPHEROID["WGS_1984",6378137.0,298.257223563]],PRIMEM["Greenwich",0.0],UNIT["Degree",0.0174532925199433]]""",
            Encoding.ASCII.GetString(files["sites.prj"]));
    }

    [Fact]
    public void Shp_header_and_point_record_decode_to_lon_lat()
    {
        var shp = Unzip(ShapefileExporter.Export(Form(), [Record("r1", "Alpha", new FieldGeoPoint(10, 20))]))["records.shp"];

        Assert.Equal(9994, BinaryPrimitives.ReadInt32BigEndian(shp.AsSpan(0, 4)));
        Assert.Equal(1000, BinaryPrimitives.ReadInt32LittleEndian(shp.AsSpan(28, 4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt32LittleEndian(shp.AsSpan(32, 4)));
        Assert.Equal(shp.Length / 2, BinaryPrimitives.ReadInt32BigEndian(shp.AsSpan(24, 4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt32BigEndian(shp.AsSpan(100, 4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt32LittleEndian(shp.AsSpan(108, 4)));
        Assert.Equal(20.0, BinaryPrimitives.ReadDoubleLittleEndian(shp.AsSpan(112, 8)));
        Assert.Equal(10.0, BinaryPrimitives.ReadDoubleLittleEndian(shp.AsSpan(120, 8)));
    }

    [Fact]
    public void Unlocated_record_is_written_as_null_shape()
    {
        var shp = Unzip(ShapefileExporter.Export(Form(), [Record("r2", "Beta", null)]))["records.shp"];

        Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(shp.AsSpan(108, 4)));
    }

    [Fact]
    public void Shx_and_dbf_index_and_store_attributes()
    {
        var files = Unzip(ShapefileExporter.Export(
            Form(),
            [Record("r1", "Alpha", new FieldGeoPoint(10, 20)), Record("r2", "Beta", null)]));

        var shx = files["records.shx"];
        Assert.Equal(100 + (2 * 8), shx.Length);
        Assert.Equal(50, BinaryPrimitives.ReadInt32BigEndian(shx.AsSpan(100, 4)));

        var dbf = files["records.dbf"];
        Assert.Equal(0x03, dbf[0]);
        Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(dbf.AsSpan(4, 4)));
        var headerLength = BinaryPrimitives.ReadInt16LittleEndian(dbf.AsSpan(8, 2));
        var recordLength = BinaryPrimitives.ReadInt16LittleEndian(dbf.AsSpan(10, 2));
        var recordId = Encoding.ASCII.GetString(dbf, headerLength + 1, 50).TrimEnd();
        Assert.Equal("r1", recordId);
        Assert.True(recordLength > 50);
    }

    [Fact]
    public void HawaiianText_ReadsBackUnchanged()
    {
        var form = Form() with { Sections = [.. Form().Sections, Section("trees", repeatable: true, "species")] };
        var record = Record("Kīlauea-1", "Kīlauea, Hawaiʻi: Puʻu ʻŌʻō", null);
        record.Repeats["trees"] = [new FieldRepeatInstance { Values = { ["species"] = "ʻōhiʻa" } }];

        var export = ShapefileExporter.Export(form, [record]);

        var files = Unzip(export);
        var row = Assert.Single(ExportReaders.Dbf(files["records.dbf"]));
        Assert.Equal(("Kīlauea-1", "Kīlauea, Hawaiʻi: Puʻu ʻŌʻō"), (row["record_id"], row["site_name"]));
        Assert.Equal("ʻōhiʻa", Assert.Single(ExportReaders.Dbf(files["records_trees.dbf"]))["species"]);
        Assert.Equal("UTF-8", Encoding.ASCII.GetString(files["records.cpg"]));
        Assert.Equal("UTF-8", Encoding.ASCII.GetString(files["records_trees.cpg"]));
        Assert.Empty(export.Warnings);
    }

    [Theory]
    [InlineData(254, 254, false)]
    [InlineData(255, 254, true)]
    public void LongText_IsKeptUpToTheFormatLimitAndReportedBeyondIt(int length, int kept, bool isReported)
    {
        var export = ShapefileExporter.Export(Form(), [Record("r1", "short", null), Record("r2", new string('a', length), null)]);

        Assert.Equal(new string('a', kept), ExportReaders.Dbf(Unzip(export)["records.dbf"])[1]["site_name"]);
        (string?, string?)[] expected = isReported ? [("r2", "site_name")] : [];
        Assert.Equal(expected, export.Warnings.Select(warning => (warning.RecordId, warning.FieldId)));
    }

    [Fact]
    public void LongAccentedText_IsCutBetweenCharacters()
    {
        var export = ShapefileExporter.Export(Form(), [Record("r1", "a" + new string('ā', 200), null)]);

        Assert.Equal("a" + new string('ā', 126), ExportReaders.Dbf(Unzip(export)["records.dbf"])[0]["site_name"]);
        Assert.Single(export.Warnings);
    }

    [Fact]
    public void LongText_InARepeatRow_IsReportedWithTheRowPath()
    {
        var form = Form() with { Sections = [Section("trees", repeatable: true, "notes")] };
        var record = new FieldRecord { RecordId = "r1", FormId = "field-site" };
        record.Repeats["trees"] = [new FieldRepeatInstance(), new FieldRepeatInstance { Values = { ["notes"] = new string('a', 300) } }];

        var warning = Assert.Single(ShapefileExporter.Export(form, [record]).Warnings);

        Assert.Equal(("r1", "trees[1].notes"), (warning.RecordId, warning.FieldId));
    }

    [Fact]
    public void FieldNamesTheFormatCannotHold_StayUniqueAndAreReported()
    {
        var form = Form() with { Sections = [Section("main", repeatable: false, "inspection_date", "inspection_note", "ʻāina", "ok")] };
        var record = new FieldRecord { RecordId = "r1", FormId = "field-site", Values = { ["inspection_date"] = "d", ["inspection_note"] = "n", ["ʻāina"] = "a", ["ok"] = "o" } };

        var export = ShapefileExporter.Export(form, [record]);

        var row = ExportReaders.Dbf(Unzip(export)["records.dbf"])[0];
        Assert.Equal(["record_id", "status", "inspection", "inspectio1", "ina", "ok"], row.Keys);
        Assert.Equal(("d", "n", "a"), (row["inspection"], row["inspectio1"], row["ina"]));
        Assert.Equal(["inspection_date", "inspection_note", "ʻāina"], export.Warnings.Select(warning => warning.FieldId));
        Assert.Contains("'inspectio1'", export.Warnings[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MoreFieldsThanTheFormatHolds_AreReported()
    {
        var fieldIds = Enumerable.Range(0, 260).Select(index => $"f{index}").ToArray();
        var form = Form() with { Sections = [Section("main", repeatable: false, fieldIds)] };
        var record = new FieldRecord { RecordId = "r1", FormId = "field-site", Values = fieldIds.ToDictionary(id => id, object? (_) => new string('x', 254)) };

        var export = ShapefileExporter.Export(form, [record]);

        var row = ExportReaders.Dbf(Unzip(export)["records.dbf"])[0];
        Assert.Equal(255, row.Count);
        Assert.Equal(new string('x', 254), row["f252"]);
        Assert.Equal(fieldIds[253..], export.Warnings.Select(warning => warning.FieldId));
    }

    [Fact]
    public void Guards_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => ShapefileExporter.Export(null!, []));
        Assert.Throws<ArgumentNullException>(() => ShapefileExporter.Export(Form(), null!));
        Assert.Throws<ArgumentException>(() => ShapefileExporter.Export(Form(), [], " "));
    }
}
