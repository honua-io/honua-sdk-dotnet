using System.IO.Compression;
using Honua.Sdk.Field.Export;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Migration;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Tests.Export;

public sealed class MediaAndNameCollisionTests
{
    [Fact]
    public void PhotoWithoutAField_IsNotEvidenceForTwoQuestions()
    {
        var form = Form(Photo("front"), Photo("back"));
        var record = RecordWith(new FieldMediaAttachment { AttachmentId = "p1" });

        var csv = RecordExporter.ToCsv(form, [record]);

        Assert.DoesNotContain("p1", csv.Content, StringComparison.Ordinal);
        Assert.Contains(csv.Warnings, warning => warning.Message.Contains("p1", StringComparison.Ordinal));
        Assert.Equal(["front", "back"], FormValidator.Validate(form, record).Errors.Select(error => error.FieldId));
    }

    [Fact]
    public void MediaWithoutAField_AnswersTheOnlyQuestionThatFits()
    {
        var form = Form(Photo("front"), new FormField { FieldId = "clip", Label = "Clip", Type = FormFieldType.Video, Required = true });
        var record = RecordWith(
            new FieldMediaAttachment { AttachmentId = "p1" },
            new FieldMediaAttachment { AttachmentId = "v1", MediaType = FieldMediaType.Video });

        Assert.Contains("p1,v1", RecordExporter.ToCsv(form, [record]).Content, StringComparison.Ordinal);
        Assert.True(FormValidator.Validate(form, record).IsValid);
    }

    [Theory]
    [InlineData("+1 808 555 0100")]
    [InlineData("-north")]
    public void ExcelText_KeepsALeadingSign(string value)
    {
        var record = RecordWith();
        record.Values["note"] = value;

        var workbook = ExcelExporter.Export(Form(new FormField { FieldId = "note", Label = "Note", Type = FormFieldType.Text }), [record]);

        Assert.Contains($">{value}<", ReadEntries(workbook.Content)["xl/worksheets/sheet1.xml"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("roads/2026", "roads_2026")]
    [InlineData("../roads", ".._roads")]
    [InlineData("a:b?", "a_b_")]
    public void ShapefileLayerName_IsAUsableFileName(string layerName, string expected)
    {
        var archive = ShapefileExporter.Export(Form(), [RecordWith()], layerName);

        Assert.All(ReadEntries(archive.Content).Keys, name => Assert.StartsWith(expected + ".", name, StringComparison.Ordinal));
        Assert.Contains(archive.Warnings, warning => warning.Message.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void MigratedForms_HoldEachFieldIdOnce()
    {
        var fulcrum = FulcrumImporter.ImportForm(
            """{"name":"a","elements":[{"type":"TextField","data_name":"location"},{"type":"TextField","data_name":"x"},{"type":"TextField","data_name":"X"}]}""");
        var layer = Survey123LayerImporter.Import(
            """{"name":"a","geometryType":"esriGeometryPoint","fields":[{"name":"location","type":"esriFieldTypeString"},{"name":"x","type":"esriFieldTypeString"},{"name":"X","type":"esriFieldTypeString"}]}""");

        foreach (var migrated in new[] { fulcrum, layer })
        {
            Assert.Equal(["location_2", "location", "x"], migrated.Form.Sections[0].Fields.Select(field => field.FieldId));
            Assert.Contains(migrated.Skipped, entry => entry.StartsWith("X (duplicate", StringComparison.Ordinal));
        }
    }

    private static FormField Photo(string id) => new() { FieldId = id, Label = id, Type = FormFieldType.Photo, Required = true };

    private static FormDefinition Form(params FormField[] fields)
        => new() { FormId = "f", Name = "f", Sections = [new FormSection { SectionId = "s", Label = "s", Fields = fields }] };

    private static FieldRecord RecordWith(params FieldMediaAttachment[] media)
    {
        var record = new FieldRecord { RecordId = "r1", FormId = "f" };
        foreach (var item in media)
        {
            record.Media.Add(item);
        }

        return record;
    }

    private static Dictionary<string, string> ReadEntries(ReadOnlyMemory<byte> archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive.ToArray()), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(entry => entry.FullName, ReadText);
    }

    private static string ReadText(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
