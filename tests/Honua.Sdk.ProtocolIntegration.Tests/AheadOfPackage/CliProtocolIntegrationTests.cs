using System.Text.Json;
using Honua.Sdk.Cli;
using Honua.Sdk.Field.Forms.Authoring;

namespace Honua.Sdk.ProtocolIntegration.Tests;

// Kept under AheadOfPackage because the published tool still calls the routes that the server never had.
[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class CliProtocolIntegrationTests(ProtocolIntegrationFixture fixture) : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("honua-cli-live-");

    public void Dispose() => _directory.Delete(recursive: true);

    [ProtocolIntegrationFact]
    public async Task Forms_ImportThenExport_RoundTripsTheWorkbook()
    {
        using var timeout = fixture.CreateTimeoutScope();
        var formId = $"sdk_live_{Guid.NewGuid():N}";
        var workbook = Path.Join(_directory.FullName, "survey.xlsx");
        await using (var stream = File.Create(workbook))
        {
            XlsFormWorkbookIO.Write(stream, new XlsFormWorkbook
            {
                Survey = [Row(("type", "text"), ("name", "name"), ("label", "Name"))],
                Settings = [Row(("form_id", formId), ("form_title", "Live form"), ("version", "1"))],
            });
        }

        var imported = await RunAsync(
            timeout.Token, "forms", "import", workbook, "--service", fixture.Options.ServiceName, "--layer", $"{fixture.Options.LayerId}");
        await PublishAsync(formId, timeout.Token);
        var exported = Path.Join(_directory.FullName, "exported.xlsx");
        await RunAsync(timeout.Token, "forms", "export", formId, "-o", exported);

        Assert.Contains($"formId={formId}", imported, StringComparison.Ordinal);
        await using var file = File.OpenRead(exported);
        Assert.Contains(XlsFormWorkbookIO.Read(file).Value!.Survey, row => row.Cells["name"] == "name");
    }

    [ProtocolIntegrationFact]
    public async Task Doctor_ReadsTheCapabilitiesOfTheServer()
    {
        using var timeout = fixture.CreateTimeoutScope();
        var bundle = Path.Join(_directory.FullName, "bundle.json");

        await RunAsync(
            timeout.Token, "doctor", "--classification", "internal", "--redaction-acknowledged=true", "--share-with-support=false", "--output", bundle);

        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(bundle, timeout.Token));
        var envelope = document.RootElement.GetProperty("envelopes")[0];
        Assert.Equal(200, envelope.GetProperty("statusCode").GetInt32());
    }

    private async Task<string> RunAsync(CancellationToken cancellationToken, params string[] arguments)
    {
        using var http = new HttpClient();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var previousKey = Environment.GetEnvironmentVariable(FormsServer.ApiKeyVariable);
        Environment.SetEnvironmentVariable(FormsServer.ApiKeyVariable, fixture.Options.ApiKey);
        try
        {
            var exitCode = await HonuaCli.RunAsync(
                [.. arguments, "--base-url", fixture.BaseUri.AbsoluteUri], new CliCommandContext(new CliStreams(output, error), http), cancellationToken);
            Assert.True(exitCode == 0, error.ToString());
            return output.ToString();
        }
        finally
        {
            Environment.SetEnvironmentVariable(FormsServer.ApiKeyVariable, previousKey);
        }
    }

    private async Task PublishAsync(string formId, CancellationToken cancellationToken)
    {
        using var http = new HttpClient { BaseAddress = fixture.BaseUri };
        http.DefaultRequestHeaders.Add("X-API-Key", fixture.Options.ApiKey);
        var version = $"/api/v1/admin/forms/{formId}/versions/1";
        using var response = await http.PostAsync($"{version}/publish", null, cancellationToken);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private static XlsFormRow Row(params (string Column, string Text)[] cells) => new()
    {
        RowNumber = 2,
        Cells = cells.ToDictionary(cell => cell.Column, cell => cell.Text, StringComparer.Ordinal),
    };
}
