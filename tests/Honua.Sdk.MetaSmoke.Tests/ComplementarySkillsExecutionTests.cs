// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Models;
using Honua.Sdk.OgcFeatures.Edr;
using Honua.Sdk.OgcFeatures.Edr.Extensions;
using Honua.Sdk.OgcFeatures.Edr.Models;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Models;
using Honua.Sdk.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class ComplementarySkillsExecutionTests
{
    private const int MaxSkillLines = 120;

    private static readonly string[] ExpectedSkills =
    [
        "grpc-streaming-and-aot",
        "cloud-native-cog-zarr-pmtiles",
        "geoprocessing-workflows",
        "ogc-wfs-and-edr",
    ];

    [Fact]
    public void ComplementarySkills_CarryValidFrontmatterAndStayWithinBudget()
    {
        var skillsRoot = Path.Join(FindRepoRoot(), "skills");
        var readme = File.ReadAllText(Path.Join(skillsRoot, "README.md"));

        foreach (var skill in ExpectedSkills)
        {
            var path = Path.Join(skillsRoot, skill, "SKILL.md");
            Assert.True(File.Exists(path), $"Missing skill: {path}");
            var normalized = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
            var lines = normalized.EndsWith('\n') ? normalized.Split('\n')[..^1] : normalized.Split('\n');

            Assert.True(lines.Length <= MaxSkillLines, $"{skill}/SKILL.md has {lines.Length} lines (budget <= {MaxSkillLines}).");
            Assert.StartsWith($"---\nname: {skill}\ndescription: ", normalized, StringComparison.Ordinal);
            Assert.Contains("```csharp\n", normalized, StringComparison.Ordinal);
            Assert.Contains($"{skill}/SKILL.md", readme, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void GrpcAndAotSetupSkill_RegistersAllComplementaryClientsInDi()
    {
        var baseUri = new Uri("https://demo.honua.io");
        using var provider = new ServiceCollection()
            .AddHonua(o =>
            {
                o.BaseAddress = baseUri;
                o.GrpcTransport = HonuaGrpcTransport.Automatic;
                o.UseGrpc = true;
                o.UseCog = true;
                o.UseZarr = true;
                o.UsePmTiles = true;
                o.UseProcesses = true;
                o.UseWfs = true;
            })
            .AddHonuaEdr(o => o.BaseAddress = baseUri)
            .BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IHonuaClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaGrpcClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaCogClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaZarrClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaPmTilesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaProcessesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaWfsClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaWfsTransactionClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaEdrClient>());

        var query = new QueryFeaturesRequest
        {
            ServiceId = "maui-parcels",
            LayerId = 1,
            Fields = ["objectid", "name"],
            UsePositionalAttributes = true,
            UsePackedCoordinates = true,
        };
        var edit = new ApplyEditsRequest
        {
            ServiceId = "maui-parcels",
            LayerId = 1,
            Updates = [new Feature { Id = 42, Attributes = new Dictionary<string, object?> { ["status"] = "verified" } }],
            RollbackOnFailure = true,
            IdempotencyKey = "grpc-skill-edit-1",
        };
        Assert.True(query.UsePackedCoordinates);
        Assert.Equal("grpc-skill-edit-1", edit.IdempotencyKey);
    }

    [Fact]
    public async Task CloudNativeSkill_ReadsZarrMetadataChunkAndEvaluatesCogSupport()
    {
        var chunkBytes = MemoryMarshal.AsBytes(new float[] { 1.5f, 2.5f, 3.5f, 4.5f }).ToArray();
        using var handler = new MockHttpHandler(req => Task.FromResult(req.RequestUri!.AbsolutePath switch
        {
            "/elevation.zarr/zarr.json" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "/elevation.zarr/.zarray" => JsonResponse("""{"zarr_format":2,"shape":[4,4],"chunks":[2,2],"dtype":"<f4","compressor":null,"fill_value":0,"order":"C","filters":null}"""),
            "/elevation.zarr/.zattrs" => JsonResponse("""{"crs":"EPSG:4326"}"""),
            "/elevation.zarr/0.0" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(chunkBytes) },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }));
        using var http = new HttpClient(handler);
        var zarr = new HonuaZarrClient(http);
        var storeUri = new Uri("https://cdn.honua.test/elevation.zarr");

        var meta = await zarr.GetMetadataAsync(storeUri);
        var chunk = await zarr.ReadChunkAsync(storeUri, new ZarrChunkRequest { ChunkCoordinates = [0, 0], Metadata = meta });
        Assert.Equal(ZarrFormatVersion.V2, meta.Format);
        Assert.NotNull(chunk);
        Assert.Equal(chunkBytes, chunk.Data);
        Assert.Null(await zarr.ReadChunkAsync(storeUri, new ZarrChunkRequest { ChunkCoordinates = [5, 5], Metadata = meta }));

        var cogClient = new HonuaCogClient(http, Microsoft.Extensions.Options.Options.Create(new HonuaCogClientOptions { BaseAddress = new Uri("https://demo.honua.io") }));
        var support = cogClient.CheckSupport(CreateSupportedCogMetadata(), CogTileOutputFormat.Png);
        Assert.True(support.IsSupported);
        Assert.Equal(CogSupportDisposition.DirectServe, support.Disposition);
    }

    [Fact]
    public async Task GeoprocessingSkill_DiscoversPollsJobAndExecutesFluentChain()
    {
        var polls = 0;
        var seenIdempotencyKeys = new List<string?>();
        using var handler = new MockHttpHandler(req => Task.FromResult(HandleProcessesRequest(req, ref polls, seenIdempotencyKeys)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://demo.honua.io") };
        var processes = new HonuaProcessesClient(http);

        var catalog = await processes.ListProcessesAsync();
        Assert.Contains(catalog.Processes, p => p.Id == "analytics.buffer-aggregate");

        var job = await processes.SubmitJobAsync("analytics.buffer-aggregate", new HonuaProcessExecuteRequest
        {
            Inputs = HonuaProcessExecuteInputs.FromDirectInputs(new Dictionary<string, JsonElement>
            {
                ["distance"] = JsonElement.Parse("\"250\""),
            }),
            IdempotencyKey = "gp-skill-1",
        });
        var finalStatus = await processes.WaitForTerminalAsync(job.JobId, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10));
        var results = await processes.GetJobResultsAsync(finalStatus.JobId);
        Assert.Equal("successful", finalStatus.Status);
        Assert.True(results.Outputs.ContainsKey("output"));

        var clipBoundary = HonuaLayerReference.FromGeoJson(
            """{"type":"FeatureCollection","features":[{"type":"Feature","properties":{},"geometry":{"type":"Polygon","coordinates":[[[-158.0,21.0],[-157.0,21.0],[-157.0,22.0],[-158.0,22.0],[-158.0,21.0]]]}}]}""");
        var chain = await processes
            .Chain(HonuaLayerReference.FromCatalogLayer(1), new HonuaGeoprocessingChainOptions { IdempotencyPrefix = "chain-1" })
            .Buffer(250, new HonuaBufferOptions { Unit = "meters", Dissolve = true })
            .Clip(clipBoundary)
            .RunAsync();
        Assert.Equal(2, chain.Steps.Count);
        Assert.Contains("gp-skill-1", seenIdempotencyKeys);
    }

    [Fact]
    public async Task OgcWfsAndEdrSkill_QueriesWfsTransactionAndEdrPositionCube()
    {
        using var handler = new MockHttpHandler(req => Task.FromResult(HandleWfsAndEdrRequest(req)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://demo.honua.io") };

        var wfs = new HonuaWfsClient(http);
        var caps = await wfs.GetCapabilitiesAsync();
        Assert.Single(caps.FeatureTypes);
        Assert.Equal(2L, await wfs.GetFeatureCountAsync("honua:parcels"));

        var features = new List<WfsFeature>();
        await foreach (var page in wfs.GetFeaturePagesAsync(new GetFeaturesRequest { TypeNames = "honua:parcels", Count = 10, MaxPages = 2 }))
        {
            features.AddRange(page.Features);
        }
        Assert.Single(features);
        Assert.Throws<ArgumentException>(() => wfs.GetFeaturesAsyncEnumerable(new GetFeaturesRequest { TypeNames = "honua:parcels", MaxPages = 2 }));

        var tx = await wfs.TransactionAsync(new WfsTransactionRequest
        {
            RollbackOnFailure = true,
            Operations = [new WfsInsertOperation { TypeName = "honua:parcels", Handle = "ins-1", Properties = new Dictionary<string, JsonElement> { ["name"] = JsonElement.Parse("\"Site A\"") } }],
        });
        Assert.Equal(1, tx.TotalInserted);

        var edr = new HonuaEdrClient(http);
        var cols = await edr.GetCollectionsAsync();
        var pos = await edr.QueryPositionAsync("weather", new EdrPositionRequest { Coords = "POINT(-157.8583 21.3069)", ParameterNames = ["temperature"] });
        var cube = await edr.QueryCubeAsync("weather", new EdrCubeRequest { Bbox = "-158.1,21.2,-157.7,21.5", ParameterNames = ["temperature"] });
        Assert.Single(cols.Collections);
        Assert.Equal("Coverage", pos?.Type);
        Assert.Equal("Coverage", cube?.Type);
    }

    private static HttpResponseMessage HandleProcessesRequest(
        HttpRequestMessage req, ref int polls, List<string?> idempotencyKeys)
    {
        if (req.Headers.TryGetValues("Idempotency-Key", out var keys))
        {
            idempotencyKeys.Add(keys.FirstOrDefault());
        }

        var path = req.RequestUri!.AbsolutePath;
        if (path == "/ogc/processes/processes")
        {
            return JsonResponse("""{"processes":[{"id":"analytics.buffer-aggregate","title":"Buffer"},{"id":"overlay.clip","title":"Clip"}]}""");
        }

        if (req.Method == HttpMethod.Post && path.EndsWith("/execution", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"jobID":"job-1","status":"accepted"}""", Encoding.UTF8, "application/json"),
            };
        }

        if (path == "/ogc/processes/jobs/job-1")
        {
            var status = Interlocked.Increment(ref polls) >= 1 ? "successful" : "running";
            return JsonResponse($$"""{"jobID":"job-1","status":"{{status}}"}""");
        }

        if (path == "/ogc/processes/jobs/job-1/results")
        {
            return JsonResponse("""{"output":{"href":"honua-feature-stream:job-1/out"}}""");
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage HandleWfsAndEdrRequest(HttpRequestMessage req)
    {
        var path = req.RequestUri!.AbsolutePath;
        var query = req.RequestUri.Query;
        if (path.EndsWith("/wfs", StringComparison.Ordinal) && req.Method == HttpMethod.Post)
        {
            return XmlResponse("""<?xml version="1.0" encoding="UTF-8"?><wfs:TransactionResponse xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:fes="http://www.opengis.net/fes/2.0" version="2.0.0"><wfs:TransactionSummary><wfs:totalInserted>1</wfs:totalInserted><wfs:totalUpdated>0</wfs:totalUpdated><wfs:totalReplaced>0</wfs:totalReplaced><wfs:totalDeleted>0</wfs:totalDeleted></wfs:TransactionSummary><wfs:InsertResults><wfs:Feature handle="ins-1"><fes:ResourceId rid="parcels.1"/></wfs:Feature></wfs:InsertResults></wfs:TransactionResponse>""");
        }

        if (query.Contains("REQUEST=GetCapabilities", StringComparison.OrdinalIgnoreCase))
        {
            return XmlResponse("""<?xml version="1.0" encoding="UTF-8"?><wfs:WFS_Capabilities xmlns:wfs="http://www.opengis.net/wfs/2.0" version="2.0.0"><wfs:FeatureTypeList><wfs:FeatureType><wfs:Name>honua:parcels</wfs:Name><wfs:Title>Parcels</wfs:Title></wfs:FeatureType></wfs:FeatureTypeList></wfs:WFS_Capabilities>""");
        }

        if (query.Contains("resultType=hits", StringComparison.OrdinalIgnoreCase))
        {
            return XmlResponse("""<?xml version="1.0" encoding="UTF-8"?><wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0" numberMatched="2" numberReturned="0"/>""");
        }

        if (query.Contains("REQUEST=GetFeature", StringComparison.OrdinalIgnoreCase))
        {
            return JsonResponse("""{"type":"FeatureCollection","numberMatched":1,"numberReturned":1,"features":[{"type":"Feature","id":"parcels.1","geometry":{"type":"Point","coordinates":[-157.85,21.30]},"properties":{"name":"Site A"}}]}""");
        }

        return path switch
        {
            "/edr/collections" => JsonResponse("""{"collections":[{"id":"weather","title":"Weather","links":[],"crs":["CRS84"],"output_formats":["CoverageJSON"],"parameter_names":{}}],"links":[]}"""),
            "/edr/collections/weather/position" or "/edr/collections/weather/cube" => JsonResponse("""{"type":"Coverage","domain":{"type":"Domain"},"ranges":{}}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    private static CogMetadata CreateSupportedCogMetadata() => new()
    {
        Width = 512,
        Height = 512,
        TileWidth = 256,
        TileHeight = 256,
        BandCount = 3,
        BitsPerSample = 8,
        SampleFormat = 1,
        PixelType = "uint8",
        Compression = "DEFLATE",
        Predictor = 1,
        PhotometricInterpretation = 2,
        PlanarConfiguration = 1,
        Srid = 3857,
        GeoTransform = new CogGeoTransform { OriginX = 0, PixelWidth = 1, RotationX = 0, OriginY = 512, RotationY = 0, PixelHeight = -1 },
        Bounds = new CogBounds { MinX = 0, MinY = 0, MaxX = 512, MaxY = 512 },
        Overviews = [new CogOverviewLevel { Index = 0, Width = 512, Height = 512, TileWidth = 256, TileHeight = 256, TileOffsets = [8], TileByteCounts = [1024] }],
    };

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage XmlResponse(string xml) =>
        new(HttpStatusCode.OK) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Join(dir.FullName, "Honua.Sdk.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate Honua.Sdk.sln.");
    }
}
