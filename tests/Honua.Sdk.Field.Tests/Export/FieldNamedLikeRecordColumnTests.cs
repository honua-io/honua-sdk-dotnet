// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Field.Export;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Tests.Export;

public sealed class FieldNamedLikeRecordColumnTests
{
    private static readonly FormDefinition Form = new()
    {
        FormId = "f",
        Name = "f",
        Sections =
        [
            Section("s", "status", "record_id"),
            Section("trees", "row_id", "height") with { Repeatable = true },
        ],
    };

    private static FormSection Section(string id, params string[] fields) => new()
    {
        SectionId = id,
        Label = id,
        Fields = [.. fields.Select(field => new FormField { FieldId = field, Label = field, Type = FormFieldType.Text })],
    };

    private static FieldRecord Record()
    {
        var record = new FieldRecord { RecordId = "r1", FormId = "f", Status = RecordStatus.Submitted };
        record.Values["status"] = "Broken";
        record.Values["record_id"] = "asset-7";
        record.Repeats["trees"] =
        [
            new FieldRepeatInstance { RepeatRowId = "row-1", Values = { ["row_id"] = "oak-1", ["height"] = "12" } },
        ];
        return record;
    }

    [Fact]
    public void Csv_KeepsBothValuesApart()
    {
        var export = RecordExporter.ToCsv(Form, [Record()]);

        AssertRecordAndAnswer(Assert.Single(ExportReaders.Csv(export.Content)));
        AssertRowAndAnswer(Assert.Single(ExportReaders.Csv(Assert.Single(export.ChildTables).Content)));
        AssertNamesTheRenamedFields(export.Warnings);
    }

    [Fact]
    public void Workbook_KeepsBothValuesApart()
    {
        var export = ExcelExporter.Export(Form, [Record()]);

        var sheets = ExportReaders.Workbook(export.Content);
        AssertRecordAndAnswer(Assert.Single(sheets["Records"]));
        AssertRowAndAnswer(Assert.Single(sheets["trees"]));
        AssertNamesTheRenamedFields(export.Warnings);
    }

    [Fact]
    public void GeoJson_WritesEachMemberOnce()
    {
        var export = RecordExporter.ToGeoJson(Form, [Record()]);

        using var document = JsonDocument.Parse(export.Content, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var properties = document.RootElement.GetProperty("features")[0].GetProperty("properties");
        AssertRecordAndAnswer(Texts(properties));
        AssertRowAndAnswer(Texts(properties.GetProperty("trees")[0]));
        AssertNamesTheRenamedFields(export.Warnings);
    }

    [Fact]
    public void Kml_KeepsBothValuesApart()
    {
        var export = RecordExporter.ToKml(Form, [Record()]);

        var data = Assert.Single(ExportReaders.Placemarks(export.Content));
        Assert.Equal("Submitted", data["status"]);
        Assert.Equal("Broken", data["status_answer"]);
        Assert.Equal("asset-7", data["record_id"]);
        Assert.Equal("row-1", data["trees[0].row_id"]);
        Assert.Equal("oak-1", data["trees[0].row_id_answer"]);
    }

    [Fact]
    public void MappedCsv_NameTheFormDeclares_SelectsTheAnswer()
    {
        var mapping = ExportFieldMapping.Of(("status", "Condition"), ("record_id", "Asset"), ("height", "Height"));

        var export = RecordExporter.ToMappedCsv(Form, [Record()], mapping);

        var row = Assert.Single(ExportReaders.Csv(export.Content));
        Assert.Equal("Broken", row["Condition"]);
        Assert.Equal("asset-7", row["Asset"]);
        Assert.Equal("r1", Assert.Single(ExportReaders.Csv(Assert.Single(export.ChildTables).Content))["record_id"]);
    }

    [Fact]
    public void MappedCsv_RecordColumn_SelectsTheRecord()
    {
        var mapping = new ExportFieldMapping(
        [
            new ExportColumn("status", "State") { IsRecordColumn = true },
            new ExportColumn("status", "Condition"),
            new ExportColumn("record_id", "Id") { IsRecordColumn = true },
        ]);

        var row = Assert.Single(ExportReaders.Csv(RecordExporter.ToMappedCsv(Form, [Record()], mapping).Content));

        Assert.Equal("Submitted", row["State"]);
        Assert.Equal("Broken", row["Condition"]);
        Assert.Equal("r1", row["Id"]);
    }

    [Fact]
    public void MappedCsv_WithoutHeaders_KeepsBothValuesApart()
    {
        var mapping = new ExportFieldMapping(
        [
            new ExportColumn("status") { IsRecordColumn = true },
            new ExportColumn("status"),
            new ExportColumn("row_id"),
        ]);

        var export = RecordExporter.ToMappedCsv(Form, [Record()], mapping);

        var row = Assert.Single(ExportReaders.Csv(export.Content));
        Assert.Equal(("Submitted", "Broken"), (row["status"], row["status_answer"]));
        AssertRowAndAnswer(Assert.Single(ExportReaders.Csv(Assert.Single(export.ChildTables).Content)));
        Assert.Equal(["status", "trees.row_id"], export.Warnings.Select(warning => warning.FieldId));
    }

    private static Dictionary<string, string> Texts(JsonElement members) => members.EnumerateObject()
        .Where(member => member.Value.ValueKind == JsonValueKind.String)
        .ToDictionary(member => member.Name, member => member.Value.GetString()!);

    private static void AssertRecordAndAnswer(Dictionary<string, string> row)
    {
        Assert.Equal("r1", row["record_id"]);
        Assert.Equal("asset-7", row["record_id_answer"]);
        Assert.Equal("Submitted", row["status"]);
        Assert.Equal("Broken", row["status_answer"]);
    }

    private static void AssertRowAndAnswer(Dictionary<string, string> row)
    {
        Assert.Equal("row-1", row["row_id"]);
        Assert.Equal("oak-1", row["row_id_answer"]);
    }

    private static void AssertNamesTheRenamedFields(IReadOnlyList<ExportWarning> warnings) =>
        Assert.Equal(["record_id", "status", "trees.row_id"], warnings.Select(warning => warning.FieldId!).Order(StringComparer.Ordinal));
}
