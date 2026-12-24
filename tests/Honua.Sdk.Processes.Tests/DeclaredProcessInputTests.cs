// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Processes.Exceptions;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class DeclaredProcessInputTests
{
    private const string Point = """
        {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"id":1},"geometry":{"type":"Point","coordinates":[-157.86,21.31]}}]}
        """;

    private const string SinkDescription = """
        {"id":"sink.honua-layer","outputs":{"outputFeatureLayer":{"schema":{"type":"object"}}},"inputs":{
          "input":{"minOccurs":1,"schema":{"oneOf":[{"type":"string","format":"uri"},{"type":"object","contentMediaType":"application/geo+json"}]}},
          "layer":{"minOccurs":1,"schema":{"type":"string"}},"targetSrid":{"minOccurs":1,"schema":{"type":"integer"}},
          "loadMode":{"schema":{"type":"string"}},"schema":{"schema":{"type":"string"}},"geometryColumn":{"schema":{"type":"string"}}}}
        """;

    private static readonly HonuaLayerReference Inline = HonuaLayerReference.FromGeoJson(Point);

    private readonly List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)> _calls = [];

    [Fact]
    public async Task BoundingBoxOfACatalogLayer_IsSentAsTheSpatialFilterTheProcessesDeclare()
    {
        var client = CreateRecordingClient(_calls);
        var layer = HonuaLayerReference.FromCatalogLayer(7, new HonuaLayerSelection { Bbox = [-158.1, 21.2, -157.8, 21.4] });

        await client.BufferAsync(layer, new HonuaBufferOptions { Distance = 5 });
        await client.DissolveAsync(layer);
        await client.SpatialJoinAsync(layer, HonuaLayerReference.FromCatalogLayer(8));

        Assert.Equal(3, _calls.Count);
        Assert.All(_calls, call =>
        {
            Assert.Equal("-158.1,21.2,-157.8,21.4", call.Inputs.GetProperty("geometry").GetString());
            Assert.Equal("esriGeometryEnvelope", call.Inputs.GetProperty("geometryType").GetString());
            Assert.Equal("4326", call.Inputs.GetProperty("inSR").GetString());
        });
    }

    [Fact]
    public async Task SettingsNoCatalogProcessDeclares_AreRefusedBeforeSubmission()
    {
        var client = CreateThrowingClient();
        var mercator = HonuaCrsReference.FromEpsg(3857);
        HonuaLayerReference[] layers =
        [
            HonuaLayerReference.FromCatalogLayer(7, outputCrs: mercator),
            HonuaLayerReference.FromCatalogLayer(7) with { Crs = mercator },
            HonuaLayerReference.FromCatalogLayer(7, new HonuaLayerSelection { OutFields = ["name"] }),
        ];

        foreach (var layer in layers)
        {
            await Assert.ThrowsAsync<NotSupportedException>(() => client.BufferAsync(layer, new HonuaBufferOptions { Distance = 5 }));
            await Assert.ThrowsAsync<NotSupportedException>(() => client.DissolveAsync(layer));
            await Assert.ThrowsAsync<NotSupportedException>(() => client.Chain(layer).Buffer(5).RunAsync());
        }

        await Assert.ThrowsAsync<NotSupportedException>(() => client
            .Chain(HonuaLayerReference.FromCatalogLayer(7), new HonuaGeoprocessingChainOptions { Crs = mercator }).Buffer(5).RunAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => client.SummarizeAsync(Inline with { OutputCrs = mercator }));
    }

    [Fact]
    public async Task BoundingBoxWithElevation_IsRefused()
        => await Assert.ThrowsAsync<ArgumentException>(() => CreateThrowingClient().BufferAsync(
            HonuaLayerReference.FromCatalogLayer(7, new HonuaLayerSelection { Bbox = [1, 2, 3, 4, 5, 6] }), 5));

    [Fact]
    public async Task EmptyObjectIdList_SendsAFilterTheServerCanParse()
    {
        await CreateRecordingClient(_calls).DissolveAsync(
            HonuaLayerReference.FromCatalogLayer(7, new HonuaLayerSelection { ObjectIds = [] }));

        var inputs = Assert.Single(_calls).Inputs;
        Assert.Equal("1=0", inputs.GetProperty("where").GetString());
        Assert.Equal("-180,-90,180,90", inputs.GetProperty("geometry").GetString());
    }

    [Fact]
    public async Task CustomStep_OverBuiltInProcess_SendsTheLayerInTheDeclaredInput()
    {
        var client = CreateRecordingClient(_calls);
        var fields = new Dictionary<string, JsonElement> { ["caseFields"] = JsonElement.Parse("\"id\"") };

        await client.Chain(Inline with { Crs = HonuaCrsReference.FromEpsg(3857) }).Step("statistics.frequency", FrequencyInputs()).Step("statistics.summarize", fields).RunAsync();
        await client.Chain(HonuaLayerReference.FromCatalogLayer(7)).Step("generalization.dissolve").RunAsync();

        Assert.Equal(3857, SridOf(_calls[0].Inputs.GetProperty("input")));
        Assert.Equal("job-1", SourceJob(_calls[1].Inputs.GetProperty("input")));
        Assert.Equal("id", _calls[1].Inputs.GetProperty("caseFields").GetString());
        Assert.Equal("7", _calls[2].Inputs.GetProperty("layerId").GetString());
    }

    [Fact]
    public async Task CustomStep_KeepsTheLayerTheCallerSupplies()
    {
        var inputs = new Dictionary<string, JsonElement> { ["input"] = JsonElement.Parse(Point) };

        await CreateRecordingClient(_calls).Chain(HonuaLayerReference.FromCatalogLayer(7)).Step("statistics.summarize", inputs).RunAsync();

        Assert.Equal(["input"], Assert.Single(_calls).Inputs.EnumerateObject().Select(input => input.Name));
    }

    [Fact]
    public async Task CustomStepWithoutALayerInput_RunsOnTheSuppliedInputs()
    {
        var inputs = new Dictionary<string, JsonElement>
        {
            ["sourceLayerId"] = JsonElement.Parse("\"7\""),
            ["targetLayerName"] = JsonElement.Parse("\"copy\""),
        };

        await CreateRecordingClient(_calls).Chain(HonuaLayerReference.FromCatalogLayer(7)).Step("data-management.copy-features", inputs).RunAsync();

        Assert.Equal("copy", Assert.Single(_calls).Inputs.GetProperty("targetLayerName").GetString());
    }

    [Fact]
    public async Task CustomStep_SendsTheLayerInItsOwnDeclaredInput()
    {
        const string queryProcess = """
            {"id":"custom.report","outputs":{"out":{"schema":{"type":"object"}}},
             "inputs":{"queryResultId":{"schema":{"type":"string"}},"title":{"schema":{"type":"string"}}}}
            """;
        using var http = new HttpClient(CreateChainHandler(_calls, queryProcess)) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaProcessesClient(http);
        var rasterize = new Dictionary<string, JsonElement> { ["burnValue"] = JsonElement.Parse("1"), ["cellSize"] = JsonElement.Parse("10") };
        var report = new Dictionary<string, JsonElement> { ["title"] = JsonElement.Parse("\"Roads\"") };
        var source = "data:application/geo+json;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Point));

        await client.Chain(HonuaLayerReference.FromArtifact(source, "source")).Step("conversion.rasterize", rasterize).RunAsync();
        await client.Chain(HonuaLayerReference.FromQueryResult("q-1")).Step("custom.report", report).RunAsync();

        Assert.Equal(source, _calls[0].Inputs.GetProperty("source").GetString());
        Assert.Equal("q-1", _calls[1].Inputs.GetProperty("queryResultId").GetString());
    }

    [Fact]
    public async Task CustomStepThatRepeatsAFilterOfTheLayer_IsRefusedBeforeAnyJob()
    {
        var filter = new Dictionary<string, JsonElement> { ["where"] = JsonElement.Parse("\"b = 2\"") };
        var layer = HonuaLayerReference.FromCatalogLayer(7) with { Where = "a = 1" };

        await Assert.ThrowsAsync<ArgumentException>(
            () => CreateRecordingClient(_calls).Chain(layer).Step("generalization.dissolve", filter).RunAsync());

        Assert.Empty(_calls);
    }

    [Fact]
    public async Task LaterStepThatCannotTakeTheResult_IsRefusedBeforeAnyJob()
    {
        var copy = new Dictionary<string, JsonElement> { ["sourceLayerId"] = JsonElement.Parse("\"7\"") };

        await Assert.ThrowsAsync<NotSupportedException>(
            () => CreateRecordingClient(_calls).Chain(Inline).Buffer(5).Step("data-management.copy-features", copy).RunAsync());

        Assert.Empty(_calls);
    }

    [Fact]
    public async Task BoundingBoxOfACustomStep_IsSentInTheDeclaredInput()
    {
        var layer = HonuaLayerReference.FromCatalogLayer(7, new HonuaLayerSelection { Bbox = [1, 2, 3, 4] });
        var inputs = new Dictionary<string, JsonElement> { ["datasetId"] = JsonElement.Parse("\"census\"") };

        await CreateRecordingClient(_calls).Chain(layer).Step("enrichment.enrich", inputs).RunAsync();

        Assert.Equal("1,2,3,4", Assert.Single(_calls).Inputs.GetProperty("bbox").GetString());
    }

    [Fact]
    public async Task CustomStepThatCannotTakeTheLayer_IsRefusedBeforeAnyJob()
    {
        var client = CreateRecordingClient(_calls);
        var unknown = new Dictionary<string, JsonElement> { ["caseField"] = JsonElement.Parse("\"id\"") };

        await Assert.ThrowsAsync<NotSupportedException>(() => client.Chain(HonuaLayerReference.FromCatalogLayer(7)).Step("statistics.summarize").RunAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => client.Chain(HonuaLayerReference.FromQueryResult("q-1")).Step("statistics.summarize").RunAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => client.Chain(Inline).Buffer(5).Step("surface.slope").RunAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => client.Chain(Inline).Buffer(5).Step("statistics.summarize", unknown).RunAsync());
        await Assert.ThrowsAsync<HonuaProcessesException>(() => client.Chain(Inline).Buffer(5).Step("no.such-process").RunAsync());

        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Persist_OnAServerThatOffersItOnlyInWorkflows_IsRefusedBeforeAnyJob()
    {
        var client = CreateRecordingClient(_calls);

        var single = await Assert.ThrowsAsync<NotSupportedException>(
            () => client.PersistLayerAsync(Inline, HonuaLayerDestination.Create("parcels", 4326)));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.Chain(Inline).Buffer(5).Persist("parcels").RunAsync());

        Assert.Contains("workflow", single.Message, StringComparison.Ordinal);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Persist_OnAServerThatDescribesIt_SendsTheLabelledLayerAndDestination()
    {
        using var http = new HttpClient(CreateChainHandler(_calls, SinkDescription)) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaProcessesClient(http);
        var layer = Inline with { Crs = HonuaCrsReference.FromEpsg(3857) };

        await client.PersistLayerAsync(layer, HonuaLayerDestination.Create("parcels", 4326));
        await client.Chain(layer).Buffer(5).Persist("published_parcels").RunAsync();

        Assert.Equal(3857, SridOf(_calls[0].Inputs.GetProperty("input")));
        Assert.Equal("parcels", _calls[0].Inputs.GetProperty("layer").GetString());
        Assert.Equal("sink.honua-layer", _calls[2].ProcessId);
        Assert.Equal("job-2", SourceJob(_calls[2].Inputs.GetProperty("input")));
        Assert.Equal("3857", _calls[2].Inputs.GetProperty("targetSrid").GetString());
    }

    [Fact]
    public async Task WebAddressOfALayer_IsSentAsAReference()
    {
        await CreateRecordingClient(_calls).SummarizeAsync(HonuaLayerReference.FromArtifact("https://honua.test/parks.geojson"));

        var input = Assert.Single(_calls).Inputs.GetProperty("input");
        Assert.Equal("https://honua.test/parks.geojson", input.GetProperty("href").GetString());
        Assert.Equal("application/geo+json", input.GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("a = 1", "b = 2", "a = 1 AND b = 2")]
    [InlineData("a = 1 OR a = 3", "b = 2", "(a = 1 OR a = 3) AND b = 2")]
    [InlineData("name = 'this or that'", "floor = 2", "name = 'this or that' AND floor = 2")]
    [InlineData("a=1OR b=2", "c = 3", "(a=1OR b=2) AND c = 3")]
    [InlineData("a=1.5e3or b=2", "c = 3", "(a=1.5e3or b=2) AND c = 3")]
    [InlineData("[owner's] = 1 OR b = 2", "c = 3", "([owner's] = 1 OR b = 2) AND c = 3")]
    [InlineData("name = 'it''s' or b = 2", "c = 3", "(name = 'it''s' or b = 2) AND c = 3")]
    [InlineData("color = 1 AND [a or b] = 2", "x.or = 3", "color = 1 AND [a or b] = 2 AND x.or = 3")]
    [InlineData("a = 1", "a = 1", "a = 1")]
    [InlineData(null, "b = 2", "b = 2")]
    public async Task EveryRowFilterOnALayer_IsApplied(string? where, string selectionWhere, string sent)
    {
        var client = CreateRecordingClient(_calls);
        var layer = HonuaLayerReference.FromCatalogLayer(7, new HonuaLayerSelection { Where = selectionWhere }) with { Where = where };

        await client.DissolveAsync(layer);
        await client.SpatialJoinAsync(
            HonuaLayerReference.FromCatalogLayer(8),
            new HonuaSpatialJoinRequest { JoinLayer = HonuaLayerReference.FromCatalogLayer(7) with { Where = selectionWhere }, JoinWhere = where });

        Assert.Equal(sent, _calls[0].Inputs.GetProperty("where").GetString());
        Assert.Equal(sent, _calls[1].Inputs.GetProperty("joinWhere").GetString());
    }

    private static Dictionary<string, JsonElement> FrequencyInputs() =>
        PinnedServerProcesses.All["statistics.frequency"].GetProperty("inputs").EnumerateObject()
            .Where(input => input.Name != "input" && input.Value.GetProperty("minOccurs").GetInt32() > 0)
            .ToDictionary(input => input.Name, _ => JsonElement.Parse("\"id\""), StringComparer.Ordinal);
}
