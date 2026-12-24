using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Migration;

namespace Honua.Sdk.Field.Tests.Migration;

public sealed class FulcrumColumnTests
{
    private const string AppSchema = """
        {
          "name": "a",
          "elements": [
            { "type": "TextField", "data_name": "asset_id" },
            { "type": "ChoiceField", "data_name": "condition", "choices": [ { "value": "good" } ] },
            { "type": "ChoiceField", "data_name": "damage", "multiple": true, "choices": [ { "value": "rust" }, { "value": "crack, long" }, { "value": "leak" } ] }
          ]
        }
        """;

    private static readonly FormDefinition Form = FulcrumImporter.ImportForm(AppSchema).Form;

    [Fact]
    public void ChoiceWithSeveralAnswers_IsMultipleChoice()
        => Assert.Equal(
            [FormFieldType.SingleChoice, FormFieldType.MultipleChoice],
            Form.Sections[0].Fields.Where(field => field.Choices.Count > 0).Select(field => field.Type));

    [Theory]
    [InlineData("\"rust,crack, long,leak\"", "rust|crack, long|leak")]
    [InlineData("\"rust\"", "rust")]
    [InlineData("""["rust","leak"]""", "rust|leak")]
    [InlineData("""{"choice_values":["rust","leak"],"other_values":["moss"]}""", "rust|leak|moss")]
    public void EveryChosenValue_IsKept(string answer, string expected)
    {
        var result = ImportGeoJson($$"""{"asset_id":"H-1","damage":{{answer}},"condition":{"choice_values":["good"],"other_values":[]} }""");

        var record = Assert.Single(result.Records);
        Assert.Equal(expected.Split('|'), Assert.IsType<string[]>(record.Values["damage"]));
        Assert.Equal("good", record.Values["condition"]);
        Assert.True(FormValidator.Validate(Form, record).Errors.All(error => error.FieldId != "damage" || expected.Contains("moss", StringComparison.Ordinal)));
    }

    [Fact]
    public void EveryChosenValueOfACsvCell_IsKept()
    {
        var result = FulcrumImporter.ImportCsvRecords(Form, "fulcrum_id,damage\nrec-1,\"rust,crack, long\"\n");

        Assert.Equal(["rust", "crack, long"], Assert.IsType<string[]>(Assert.Single(result.Records).Values["damage"]));
    }

    [Fact]
    public void ColumnsNotInTheForm_AreListedOnce()
    {
        const string expected = "crew_notes (column not in the form)";

        var geoJson = ImportGeoJson("""{"asset_id":"H-1","crew_notes":"x"}""", """{"asset_id":"H-2","crew_notes":"y","_status":"done"}""");
        var csv = FulcrumImporter.ImportCsvRecords(Form, "fulcrum_id,asset_id,crew_notes,latitude,longitude\nrec-1,H-1,x,1,2\nrec-2,H-2,y,1,2\n");

        Assert.Equal([expected, "_status (column not in the form)"], geoJson.Skipped);
        Assert.Equal([expected], csv.Skipped);
        Assert.Equal((2, 2), (geoJson.Records.Count, csv.Records.Count));
    }

    [Fact]
    public void CsvWithOneCoordinateColumn_IsImportedWithoutALocation()
    {
        var result = FulcrumImporter.ImportCsvRecords(Form, "fulcrum_id,latitude,easting\nrec-1,21,5\n");

        Assert.Null(Assert.Single(result.Records).Location);
        Assert.Equal(["latitude (column not in the form)", "easting (column not in the form)"], result.Skipped);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"type":"Point","coordinates":[]}""")]
    public void CoordinatesWithoutAGeometry_AreListed(string geometry)
    {
        var result = FulcrumImporter.ImportGeoJsonRecords(Form, $$"""{"type":"Feature","properties":{"asset_id":"H-1","latitude":21,"longitude":-157},"geometry":{{geometry}} }""");

        Assert.Equal("H-1", Assert.Single(result.Records).Values["asset_id"]);
        Assert.Equal(["latitude (column not in the form)", "longitude (column not in the form)"], result.Skipped);
    }

    private static MigratedForm ImportGeoJson(params string[] properties)
        => FulcrumImporter.ImportGeoJsonRecords(Form, $$"""{"type":"FeatureCollection","features":[{{string.Join(
            ',', properties.Select(values => $$"""{"type":"Feature","properties":{{values}},"geometry":null}"""))}}]}""");
}
