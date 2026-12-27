// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.AI;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.Offline.Storage;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.Processes;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class AgentSkillsSnippetTests : IDisposable
{
    private static readonly string[] SkillFiles =
    [
        "connect-and-query.md",
        "offline-sync-and-edits.md",
        "ai-agent-tools.md",
    ];

    private readonly string _tempDir = Path.Join(Path.GetTempPath(), $"honua-skill-net-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void StarterSkillDrafts_StayWithinLineBudgetAndCarryOkfFrontmatter()
    {
        var repoRoot = FindRepoRoot();
        foreach (var file in SkillFiles)
        {
            var path = Path.Join(repoRoot, "docs", "agent-skills", file);
            Assert.True(File.Exists(path), $"Missing starter skill draft: {path}");
            var text = File.ReadAllText(path);
            var lines = text.Split('\n');
            var count = text.EndsWith('\n') ? lines.Length - 1 : lines.Length;
            Assert.True(count <= 100, $"{file} has {count} lines (budget: <= 100)");
            Assert.StartsWith("---\ntype: guide\n", text.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ConnectAndQuery_ExecutesAgainstMockHandler()
    {
        using var handler = new SkillMockHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://demo.honua.io/") };
        var ct = CancellationToken.None;

        var fs = new HonuaFeatureServerClient(http);
        var layer = await fs.GetLayerInfoAsync("maui-parcels", 1, ct);
        var total = await fs.QueryCountAsync("maui-parcels", 1, new FeatureServerQueryParams { Where = "taxacres > 1" }, ct);
        var page = await fs.QueryAsync("maui-parcels", 1, new FeatureServerQueryParams
        {
            Where = "taxacres > 1",
            OutFields = "objectid,tmk_txt,taxacres",
            ReturnGeometry = false,
            ResultRecordCount = 10,
        }, ct);
        var stats = await fs.QueryStatisticsAsync("maui-parcels", 1, new FeatureServerStatisticsParams
        {
            Where = "taxacres > 0",
            OutStatistics = """[{"statisticType":"sum","onStatisticField":"taxacres","outStatisticFieldName":"total_acres"}]""",
            GroupByFieldsForStatistics = "zone_code",
        }, ct);

        Assert.Equal("Parcels", layer.Name);
        Assert.Equal(2, total);
        Assert.Equal(2, page.Features?.Count);
        Assert.Equal(1, stats.Features?.Count);

        var ogc = new HonuaOgcFeaturesClient(http);
        var collections = await ogc.ListCollectionsAsync(ct);
        var items = await ogc.GetItemsAsync("maui-parcels", new OgcItemsParams
        {
            Filter = "taxacres > 1",
            Limit = 5,
            Bbox = [-156.5, 20.7, -156.3, 20.9],
        }, ct);

        Assert.Single(collections);
        Assert.NotNull(items.Features);
        Assert.Single(items.Features);
    }

    [Fact]
    public async Task OfflineSyncAndEdits_CatchesPartialFailureAndRunsDurableSync()
    {
        Directory.CreateDirectory(_tempDir);
        var storePath = Path.Join(_tempDir, "offline.json");
        using var handler = new SkillMockHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://demo.honua.io/") };
        var fs = new HonuaFeatureServerClient(http);
        var ct = CancellationToken.None;

        var response = await fs.ApplyEditsAsync("maui-parcels", 1, CreatePartialFailureEditRequest(), ct);
        var failed = response.AddResults
            .Concat(response.UpdateResults)
            .Concat(response.DeleteResults)
            .Where(r => !r.Success)
            .ToArray();
        var singleFailure = Assert.Single(failed);
        Assert.Equal("Lock conflict", singleFailure.Error?.Description);

        using var store = new JsonFileOfflineSyncStore(storePath);
        var source = new SourceDescriptor
        {
            Id = "maui-parcels",
            Protocol = FeatureProtocolIds.GeoServicesFeatureService,
            Locator = new SourceLocator { ServiceId = "maui-parcels", LayerId = 1 },
        };
        await store.EnqueueAsync(CreateOfflineJournalEntry(source), ct);

        handler.ReturnAllEditsSucceeded = true;
        var engine = new OfflineSyncEngine([fs], [fs], store.CreateStores());
        var run = await engine.SyncAsync(CreateManifest("field-pkg-1", source), ct);

        var badManifest = CreateManifest("field-pkg-bad", source with { Protocol = "geoservices" });
        var ex = await Assert.ThrowsAsync<Honua.Sdk.Abstractions.HonuaConfigurationException>(() => engine.SyncAsync(badManifest, ct));
        Assert.Contains("geoservices-feature-service", ex.Message, StringComparison.Ordinal);

        var pullErr = string.Join("; ", run.Pull.Failures.Select(f => f.Reason));
        Assert.True(run.Succeeded, $"Offline sync failed: push={run.Push.Failures.Count}, pull={run.Pull.Failures.Count} ({pullErr}), failed={run.Push.FailedChangeCount}");
        Assert.Equal(1, run.Push.Succeeded);
        Assert.Equal(2, run.Pull.StoredFeatureCount);
    }

    [Fact]
    public async Task AiAgentTools_EnforcesReadOnlyDefaultAndConfirmsMutations()
    {
        using var handler = new SkillMockHandler();
        using var httpFs = new HttpClient(handler) { BaseAddress = new Uri("https://demo.honua.io/") };
        using var httpGp = new HttpClient(handler) { BaseAddress = new Uri("https://demo.honua.io/") };
        var origin = new Uri("https://demo.honua.io");
        var fs = new HonuaFeatureServerClient(httpFs);
        var processes = new HonuaProcessesClient(httpGp);
        var ct = CancellationToken.None;

        var readOnly = CreateReadOnlyToolkit(origin, fs, processes);
        await VerifyReadOnlyToolkitAsync(readOnly, ct);

        var mutating = CreateMutatingToolkit(origin, processes);
        var gpResult = await mutating.InvokeAsync("honua_gp_execute", new Dictionary<string, JsonElement>
        {
            ["process_id"] = JsonElement.Parse("\"geometry.buffer\""),
            ["inputs"] = JsonElement.Parse("""{"distance":100}"""),
            ["timeout_seconds"] = JsonElement.Parse("5"),
        }, ct);
        Assert.True(gpResult.Ok, gpResult.Error?.Message);
    }

    private static FeatureServerEditRequest CreatePartialFailureEditRequest() => new()
    {
        Adds =
        [
            new FeatureServerFeature
            {
                Attributes = new Dictionary<string, JsonElement>
                {
                    ["tmk_txt"] = JsonElement.Parse("\"237004999\""),
                    ["taxacres"] = JsonElement.Parse("1.25"),
                },
            },
        ],
        Updates =
        [
            new FeatureServerFeature
            {
                Attributes = new Dictionary<string, JsonElement>
                {
                    ["OBJECTID"] = JsonElement.Parse("42"),
                    ["taxacres"] = JsonElement.Parse("2.5"),
                },
            },
        ],
        RollbackOnFailure = false,
        IdempotencyKey = "skill-draft-edit-1",
    };

    private static OfflineChangeJournalEntry CreateOfflineJournalEntry(SourceDescriptor source) => new()
    {
        OperationId = "op-add-1",
        PackageId = "field-pkg-1",
        SourceId = "maui-parcels",
        Source = source.ToFeatureSource(),
        OperationKind = OfflineEditOperationKind.Add,
        Feature = new FeatureEditFeature
        {
            ObjectId = -1,
            Attributes = new Dictionary<string, JsonElement> { ["tmk_txt"] = JsonElement.Parse("\"237005001\"") },
        },
    };

    private static OfflinePackageManifest CreateManifest(string packageId, SourceDescriptor source) => new()
    {
        PackageId = packageId,
        Sources = [new OfflineSourceDescriptor { SourceId = "maui-parcels", Source = source }],
    };

    private static HonuaAgentToolkit CreateReadOnlyToolkit(
        Uri origin,
        HonuaFeatureServerClient fs,
        HonuaProcessesClient processes) => new(
            new HonuaAgentClients
            {
                TargetOrigin = origin,
                FeatureServerClient = fs,
                ProcessesClient = processes,
            },
            new HonuaAgentToolkitOptions
            {
                Policy = new HonuaAgentSafetyPolicy { MaxFeatures = 50 },
            });

    private static HonuaAgentToolkit CreateMutatingToolkit(Uri origin, HonuaProcessesClient processes) => new(
        new HonuaAgentClients { TargetOrigin = origin, ProcessesClient = processes },
        new HonuaAgentToolkitOptions
        {
            Policy = new HonuaAgentSafetyPolicy
            {
                AllowMutations = true,
                ConfirmationHandler = (req, _) => ValueTask.FromResult(req.ToolName == "honua_gp_execute"),
            },
        });

    private static async Task VerifyReadOnlyToolkitAsync(HonuaAgentToolkit readOnly, CancellationToken ct)
    {
        var listed = readOnly.ListTools();
        Assert.Equal(3, listed.Count);
        Assert.DoesNotContain(listed, s => s.Name == "honua_gp_execute");
        Assert.Equal(3, readOnly.ToMcpTools().Count);
        Assert.Equal(3, readOnly.ToOpenAiTools().Count);
        Assert.Equal(3, readOnly.ToAnthropicTools().Count);

        var queryResult = await readOnly.InvokeAsync("honua_query_features", new Dictionary<string, JsonElement>
        {
            ["service_id"] = JsonElement.Parse("\"maui-parcels\""),
            ["layer_id"] = JsonElement.Parse("1"),
            ["where"] = JsonElement.Parse("\"taxacres > 1\""),
            ["limit"] = JsonElement.Parse("10"),
        }, ct);
        Assert.True(queryResult.Ok);
        Assert.True(queryResult.Metadata?.ResponseBytes > 0);

        var badResult = await readOnly.InvokeAsync("honua_query_features", new Dictionary<string, JsonElement>
        {
            ["service_id"] = JsonElement.Parse("\"maui-parcels\""),
            ["layer_id"] = JsonElement.Parse("1"),
            ["filter"] = JsonElement.Parse("\"1=1\""),
        }, ct);
        Assert.False(badResult.Ok);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Join(dir.FullName, "Honua.Sdk.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Could not locate Honua.Sdk.sln");
    }

    private sealed class SkillMockHandler : HttpMessageHandler
    {
        public bool ReturnAllEditsSucceeded { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            var query = request.RequestUri?.Query ?? string.Empty;

            var json = (request.Method.Method, path) switch
            {
                ("GET", "/rest/services/maui-parcels/FeatureServer/1") =>
                    """{"id":1,"name":"Parcels","geometryType":"esriGeometryPolygon","objectIdField":"objectid","supportsApplyEditsWithGlobalIds":false,"fields":[{"name":"objectid","type":"esriFieldTypeOID"},{"name":"tmk_txt","type":"esriFieldTypeString"},{"name":"taxacres","type":"esriFieldTypeDouble"}]}""",
                ("GET", "/rest/services/maui-parcels/FeatureServer/1/query") when query.Contains("returnCountOnly=true", StringComparison.OrdinalIgnoreCase) =>
                    """{"count":2}""",
                ("GET", "/rest/services/maui-parcels/FeatureServer/1/query") when query.Contains("outStatistics=", StringComparison.OrdinalIgnoreCase) =>
                    """{"features":[{"attributes":{"zone_code":"R-1","total_acres":3.5}}]}""",
                ("GET", "/rest/services/maui-parcels/FeatureServer/1/query") when query.Contains("resultOffset=2", StringComparison.OrdinalIgnoreCase) =>
                    """{"objectIdFieldName":"objectid","geometryType":"esriGeometryPolygon","exceededTransferLimit":false,"features":[]}""",
                ("GET", "/rest/services/maui-parcels/FeatureServer/1/query") =>
                    """{"objectIdFieldName":"objectid","geometryType":"esriGeometryPolygon","exceededTransferLimit":false,"features":[{"attributes":{"objectid":1,"tmk_txt":"237004006","taxacres":1.5}},{"attributes":{"objectid":2,"tmk_txt":"237004007","taxacres":2.0}}]}""",
                ("POST", "/rest/services/maui-parcels/FeatureServer/1/applyEdits") when ReturnAllEditsSucceeded =>
                    """{"addResults":[{"objectId":101,"success":true}],"updateResults":[],"deleteResults":[]}""",
                ("POST", "/rest/services/maui-parcels/FeatureServer/1/applyEdits") =>
                    """{"addResults":[{"objectId":99,"success":true}],"updateResults":[{"objectId":42,"success":false,"error":{"code":1019,"description":"Lock conflict"}}],"deleteResults":[]}""",
                ("GET", "/ogc/features/collections") =>
                    """{"collections":[{"id":"maui-parcels","title":"Maui Parcels"}]}""",
                ("GET", "/ogc/features/collections/maui-parcels/items") =>
                    """{"type":"FeatureCollection","numberMatched":1,"numberReturned":1,"features":[{"type":"Feature","id":"1","properties":{"tmk_txt":"237004006","taxacres":1.5},"geometry":null}]}""",
                ("GET", "/ogc/processes/processes/geometry.buffer") =>
                    """{"id":"geometry.buffer","title":"Buffer","jobControlOptions":["sync-execute","async-execute"]}""",
                ("POST", "/ogc/processes/processes/geometry.buffer/execution") =>
                    """{"buffered":{"type":"FeatureCollection","features":[]}}""",
                _ => null,
            };

            return Task.FromResult(json is null
                ? CreateJsonResponse(HttpStatusCode.NotFound, $$"""{"error":"Unhandled {{request.Method}} {{path}}"}""")
                : CreateJsonResponse(HttpStatusCode.OK, json));
        }

        private static HttpResponseMessage CreateJsonResponse(HttpStatusCode statusCode, string body) => new(statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
    }
}
