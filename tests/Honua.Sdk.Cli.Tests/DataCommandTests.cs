// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.Cli.Tests;

public sealed class DataCommandTests
{
    [Fact]
    public async Task Layers_ListsCollectionsFromOgcEndpoint()
    {
        var requested = new List<Uri?>();
        using var handler = new StubHandler(req =>
        {
            requested.Add(req.RequestUri);
            return JsonReply("""{"collections":[{"id":"parks","title":"Parks"},{"id":"trails"}]}""");
        });
        var (code, output, error) = await RunAsync(["layers", "--base-url", "https://honua.example"], handler);

        Assert.Equal(0, code);
        Assert.Equal(string.Empty, error);
        Assert.Contains("parks\tParks", output, StringComparison.Ordinal);
        Assert.Contains("trails", output, StringComparison.Ordinal);
        Assert.Equal("https://honua.example/ogc/collections?f=json", requested.Single()?.AbsoluteUri);
    }

    [Fact]
    public async Task Describe_PrintsCollectionTitleAndDescription()
    {
        using var handler = new StubHandler(_ =>
            JsonReply("""{"id":"parks","title":"City Parks","description":"Public green spaces."}"""));
        var (code, output, _) = await RunAsync(["describe", "parks", "--base-url", "https://honua.example"], handler);

        Assert.Equal(0, code);
        Assert.Contains("parks\tCity Parks", output, StringComparison.Ordinal);
        Assert.Contains("Public green spaces.", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Query_SendsLimitBboxAndCql2Filter()
    {
        Uri? captured = null;
        using var handler = new StubHandler(req =>
        {
            captured = req.RequestUri;
            return JsonReply("""{"type":"FeatureCollection","features":[{"type":"Feature","id":1}]}""");
        });
        var (code, output, _) = await RunAsync(
            ["query", "parks", "--base-url", "https://honua.example", "--limit", "5", "--bbox", "-158,21,-157,22", "--where", "area > 10"],
            handler);

        Assert.Equal(0, code);
        Assert.Contains("1 feature(s)", output, StringComparison.Ordinal);
        Assert.Contains("limit=5", captured?.Query, StringComparison.Ordinal);
        Assert.Contains("bbox=-158%2C21%2C-157%2C22", captured?.Query, StringComparison.Ordinal);
        Assert.Contains("filter-lang=cql2-text", captured?.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_WritesResponseAtomically()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"honua-export-{Guid.NewGuid():N}.geojson");
        try
        {
            using var handler = new StubHandler(_ =>
                JsonReply("""{"type":"FeatureCollection","features":[]}"""));
            var (code, output, error) = await RunAsync(
                ["export", "parks", "--base-url", "https://honua.example", "--output", tempPath],
                handler);

            Assert.Equal(0, code);
            Assert.Equal(string.Empty, error);
            Assert.Contains(tempPath, output, StringComparison.Ordinal);
            Assert.Contains("FeatureCollection", await File.ReadAllTextAsync(tempPath), StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public async Task Query_RejectsInvalidBboxAndMissingCollection()
    {
        var calls = 0;
        using var handler = new StubHandler(_ =>
        {
            calls++;
            return JsonReply("{}");
        });

        var missing = await RunAsync(["query", "--base-url", "https://honua.example"], handler);
        var badBbox = await RunAsync(["query", "parks", "--base-url", "https://honua.example", "--bbox", "1,2,3"], handler);
        var missingOutput = await RunAsync(["export", "parks", "--base-url", "https://honua.example"], handler);
        var dotId = await RunAsync(["describe", "..", "--base-url", "https://honua.example"], handler);

        Assert.Equal(2, missing.ExitCode);
        Assert.Equal(2, badBbox.ExitCode);
        Assert.Equal(2, missingOutput.ExitCode);
        Assert.Equal(2, dotId.ExitCode);
        Assert.Equal(0, calls);
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string[] args, HttpMessageHandler handler)
    {
        using var client = new HttpClient(handler);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await HonuaCli.RunAsync(args, new CliCommandContext(new CliStreams(output, error), client));
        return (exitCode, output.ToString(), error.ToString());
    }

    private static HttpResponseMessage JsonReply(string json)
        => new(HttpStatusCode.OK) { Content = new StringContent(json) };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
