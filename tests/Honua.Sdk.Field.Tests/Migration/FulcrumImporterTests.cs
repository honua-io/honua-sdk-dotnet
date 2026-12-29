// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Field.Export;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Migration;

namespace Honua.Sdk.Field.Tests.Migration;

public sealed class FulcrumImporterTests
{
    private const string AppSchema = """
    {
      "name": "Hydrant Inspection",
      "elements": [
        { "type": "TextField", "data_name": "asset_id", "label": "Asset ID", "required": true },
        {
          "type": "ChoiceField", "data_name": "condition", "label": "Condition",
          "choices": [
            { "label": "Good", "value": "good" },
            { "label": "Needs Repair", "value": "repair" }
          ]
        },
        { "type": "YesNoField", "data_name": "operational", "label": "Operational" },
        { "type": "PhotoField", "data_name": "photo", "label": "Photo" },
        { "type": "IntegerField", "data_name": "psi", "label": "Pressure (PSI)" },
        {
          "type": "Section", "data_name": "notes_section", "label": "Notes",
          "elements": [
            { "type": "TextArea", "data_name": "notes", "label": "Notes" }
          ]
        },
        { "type": "HiddenSorceryField", "data_name": "mystery", "label": "Mystery" }
      ]
    }
    """;

    private const string GeoJsonExport = """
    {
      "type": "FeatureCollection",
      "features": [
        {
          "type": "Feature",
          "geometry": { "type": "Point", "coordinates": [-157.81, 21.31] },
          "properties": {
            "fulcrum_id": "rec-1",
            "asset_id": "H-001",
            "condition": "good",
            "operational": "yes",
            "psi": 62,
            "notes": "clear",
            "_status": "submitted",
            "_created_at": "2026-01-02T00:00:00Z"
          }
        },
        {
          "type": "Feature",
          "geometry": { "type": "Point", "coordinates": [-157.9, 21.4] },
          "properties": { "fulcrum_id": "rec-2", "asset_id": "H-002", "condition": "repair" }
        },
        { "type": "Feature", "geometry": null }
      ]
    }
    """;

    private const string CsvExport =
        "fulcrum_id,asset_id,condition,psi,latitude,longitude,_status\n" +
        "rec-1,H-001,good,62,21.31,-157.81,submitted\n" +
        "rec-2,\"H-002, west\",repair,,21.40,-157.90,submitted\n";

    private static FormField Field(FormDefinition form, string id)
        => form.Sections.SelectMany(s => s.Fields).Single(f => f.FieldId == id);

    [Fact]
    public void ImportForm_maps_name_and_form_id()
    {
        var form = FulcrumImporter.ImportForm(AppSchema).Form;

        Assert.Equal("Hydrant Inspection", form.Name);
        Assert.Equal("hydrant_inspection", form.FormId);
    }

    [Fact]
    public void ImportForm_maps_element_types()
    {
        var form = FulcrumImporter.ImportForm(AppSchema).Form;

        Assert.Equal(FormFieldType.Text, Field(form, "asset_id").Type);
        Assert.Equal(FormFieldType.SingleChoice, Field(form, "condition").Type);
        Assert.Equal(FormFieldType.YesNo, Field(form, "operational").Type);
        Assert.Equal(FormFieldType.Photo, Field(form, "photo").Type);
        Assert.Equal(FormFieldType.Numeric, Field(form, "psi").Type);
    }

    [Fact]
    public void ImportForm_keeps_choices_required_and_location_field()
    {
        var form = FulcrumImporter.ImportForm(AppSchema).Form;

        Assert.True(Field(form, "asset_id").Required);
        var condition = Field(form, "condition");
        Assert.Equal(2, condition.Choices.Count);
        Assert.Equal("good", condition.Choices[0].Value);
        Assert.Equal(FormFieldType.Location, Field(form, "location").Type);
    }

    [Fact]
    public void ImportForm_flattens_sections_and_skips_unknown_types()
    {
        var result = FulcrumImporter.ImportForm(AppSchema);

        Assert.Equal(FormFieldType.Text, Field(result.Form, "notes").Type);
        Assert.Contains(result.Skipped, s => s.Contains("notes_section", StringComparison.Ordinal));
        Assert.Contains(result.Skipped, s => s.Contains("mystery", StringComparison.Ordinal));
    }

    [Fact]
    public void ImportForm_supports_wrapper_object_and_explicit_form_id()
    {
        const string wrapped = """{ "form": { "name": "Wrapped", "elements": [ { "type": "TextField", "data_name": "a" } ] } }""";
        var form = FulcrumImporter.ImportForm(wrapped, "custom_id").Form;

        Assert.Equal("custom_id", form.FormId);
        Assert.Equal("Wrapped", form.Name);
    }

    [Fact]
    public void ImportGeoJsonRecords_maps_geometry_values_and_record_id()
    {
        var form = FulcrumImporter.ImportForm(AppSchema).Form;
        var result = FulcrumImporter.ImportGeoJsonRecords(form, GeoJsonExport);

        Assert.Equal(2, result.Records.Count);
        Assert.Equal(
            ["_status (column not in the form)", "_created_at (column not in the form)", "feature #3 (no properties)"], result.Skipped);

        var first = result.Records[0];
        Assert.Equal("rec-1", first.RecordId);
        Assert.Equal(form.FormId, first.FormId);
        Assert.Equal("H-001", first.Values["asset_id"]);
        Assert.Equal(62L, first.Values["psi"]);
        Assert.DoesNotContain("_status", first.Values.Keys);
        Assert.NotNull(first.Location);
        Assert.Equal(21.31, first.Location!.Latitude, 5);
        Assert.Equal(-157.81, first.Location.Longitude, 5);
    }

    [Theory]
    [InlineData("""{"type":"LineString","coordinates":[[-157.8,21.3],[-157.9,21.4]]}""")]
    [InlineData("""{"type":"MultiPoint","coordinates":[[-157.8,21.3],[-157.9,21.4]]}""")]
    [InlineData("""{"type":"MultiLineString","coordinates":[[[0,0],[1,1]],[[2,2],[3,3]]]}""")]
    [InlineData("""{"type":"Polygon","coordinates":[[[0,0],[4,0],[4,4],[0,0]]]}""")]
    [InlineData("""{"type":"Polygon","coordinates":[[[0,0],[9,0],[9,9],[0,0]],[[3,1],[4,1],[4,2],[3,1]]]}""")]
    [InlineData("""{"type":"MultiPolygon","coordinates":[[[[0,0],[4,0],[4,4],[0,0]]]]}""")]
    [InlineData("""{"type":"GeometryCollection","geometries":[{"type":"Point","coordinates":[1,2]}]}""")]
    public void ImportGeoJsonRecords_keeps_each_geometry_through_export(string geometry)
    {
        var result = ImportGeometries(geometry);

        Assert.Empty(result.Skipped);
        var exported = RecordExporter.ToGeoJson(result.Form, result.Records).Content;
        using var document = JsonDocument.Parse(exported);
        Assert.Equal(geometry, JsonSerializer.Serialize(document.RootElement.GetProperty("features")[0].GetProperty("geometry")));
        Assert.Contains(RecordExporter.ToCsv(result.Form, result.Records).Warnings, warning => warning.RecordId == "rec-0");
    }

    [Fact]
    public void ImportGeoJsonRecords_keeps_height_of_a_3d_point_through_export()
    {
        const string point3d = """{"type":"Point","coordinates":[-157.8,21.3,12.5]}""";
        var result = ImportGeometries(point3d);

        Assert.Empty(result.Skipped);
        var exported = RecordExporter.ToGeoJson(result.Form, result.Records).Content;
        using var document = JsonDocument.Parse(exported);
        Assert.Equal(point3d, JsonSerializer.Serialize(document.RootElement.GetProperty("features")[0].GetProperty("geometry")));
    }

    [Theory]
    [InlineData("""{"type":"LineString","coordinates":[[1,2]]}""")]
    [InlineData("""{"type":"Polygon","coordinates":[[[0,0],[4,0],[4,4],[1,1]]]}""")]
    [InlineData("""{"type":"Point","coordinates":["x","y"]}""")]
    [InlineData("""{"type":"Circle","coordinates":[1,2]}""")]
    [InlineData("""{"type":"GeometryCollection","geometries":[]}""")]
    [InlineData("""{"type":"GeometryCollection","geometries":[{"type":"Point","coordinates":[1,2]},{"type":"Point","coordinates":[]}]}""")]
    [InlineData("\"POINT (1 2)\"")]
    public void ImportGeoJsonRecords_reports_an_unreadable_record_by_id_and_imports_the_rest(string geometry)
    {
        var result = ImportGeometries("""{"type":"Point","coordinates":[1,2]}""", geometry, "null");

        Assert.Equal(["rec-0", "rec-2"], result.Records.Select(record => record.RecordId));
        Assert.StartsWith("record rec-1 (", Assert.Single(result.Skipped), StringComparison.Ordinal);
    }

    [Fact]
    public void ImportGeoJsonRecords_rejects_a_document_that_is_not_an_object()
        => Assert.Throws<MigrationImportException>(() => FulcrumImporter.ImportGeoJsonRecords(FulcrumImporter.ImportForm(AppSchema).Form, "[]"));

    [Fact]
    public void ImportCsvRecords_reports_a_row_with_unreadable_coordinates_by_id()
    {
        var result = FulcrumImporter.ImportCsvRecords(
            FulcrumImporter.ImportForm(AppSchema).Form,
            "fulcrum_id,asset_id,latitude,longitude\nrec-1,H-1,north,-157\nrec-2,H-2,,\nrec-3,H-3,21,-157\n");

        Assert.Equal(["rec-2", "rec-3"], result.Records.Select(record => record.RecordId));
        Assert.Contains("rec-1", Assert.Single(result.Skipped), StringComparison.Ordinal);
    }

    private static MigratedForm ImportGeometries(params string[] geometries)
    {
        var features = geometries.Select((geometry, index) => $$"""{"type":"Feature","properties":{"fulcrum_id":"rec-{{index}}"},"geometry":{{geometry}} }""");
        return FulcrumImporter.ImportGeoJsonRecords(
            FulcrumImporter.ImportForm(AppSchema).Form, $$"""{"type":"FeatureCollection","features":[{{string.Join(',', features)}}]}""");
    }

    [Fact]
    public void ImportCsvRecords_parses_quoted_cells_and_coordinates()
    {
        var form = FulcrumImporter.ImportForm(AppSchema).Form;
        var result = FulcrumImporter.ImportCsvRecords(form, CsvExport);

        Assert.Equal(2, result.Records.Count);
        Assert.Equal("H-002, west", result.Records[1].Values["asset_id"]);
        Assert.Equal(21.40, result.Records[1].Location!.Latitude, 5);
        Assert.Equal(-157.90, result.Records[1].Location!.Longitude, 5);
        Assert.False(result.Records[1].Values.ContainsKey("psi"));
    }

    [Fact]
    public void Invalid_inputs_throw_expected_exceptions()
    {
        var form = FulcrumImporter.ImportForm(AppSchema).Form;

        Assert.Throws<ArgumentException>(() => FulcrumImporter.ImportForm(" "));
        Assert.Throws<MigrationImportException>(() => FulcrumImporter.ImportForm("{ not json"));
        Assert.Throws<MigrationImportException>(() => FulcrumImporter.ImportForm("""{ "name": "empty" }"""));
        Assert.Throws<MigrationImportException>(() => FulcrumImporter.ImportGeoJsonRecords(form, "{ not json"));
    }
}
