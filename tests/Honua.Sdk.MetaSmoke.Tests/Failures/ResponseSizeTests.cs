// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.IO.Pipelines;
using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.GeoServices;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.ImageServer;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Tiles;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Extensions;
using Honua.Sdk.Processes.Models;
using Honua.Sdk.Spec;
using Honua.Sdk.Spec.Extensions;
using Honua.Sdk.Spec.Models;
using Honua.Sdk.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

public sealed class ResponseSizeTests
{
    private const long DefaultLimit = 64L * 1024 * 1024;

    private static readonly Dictionary<string, Func<RestClientHost, Task<long>>> Downloads = new()
    {
        ["Artifact"] = async host => (await host.Client<HonuaSpecClient>().GetArtifactAsync("hash")).Content.Length,
        ["CogTile"] = async host => (await host.Client<HonuaCogClient>().GetTileAsync(1, new() { Z = 0, X = 0, Y = 0 })).Content.Length,
        ["RawProcessResult"] = async host => (await host.Client<HonuaProcessesClient>().ExecuteSyncAsync(
            "buffer", new HonuaProcessExecuteRequest { Inputs = new(), Response = "raw" }, TimeSpan.FromMinutes(1))).RawContent.Length,
        ["VectorTile"] = async host => (await host.Client<HonuaOgcTilesClient>().GetTileAsync("parcels", "WebMercatorQuad", 0, 0, 0)).Content.Length,
    };

    private static readonly Dictionary<string, Func<RestClientHost, Task>> FeaturePages = new()
    {
        ["OgcFeatures"] = host => host.Client<HonuaOgcFeaturesClient>().GetItemsAsync("parcels"),
        ["OgcVector"] = host => host.Client<HonuaOgcFeaturesClient>().GetItemsVectorAsync("parcels"),
        ["WfsFeatures"] = host => host.Client<HonuaWfsClient>().GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" }),
        ["WfsVector"] = host => host.Client<HonuaWfsClient>().GetFeaturesVectorAsync(new GetFeaturesRequest { TypeNames = "parcels" }),
        ["FeatureServer"] = host => host.Client<HonuaFeatureServerClient>().QueryAsync("parcels", 0, new FeatureServerQueryParams()),
        ["FeatureServerVector"] = host => host.Client<HonuaFeatureServerClient>().QueryVectorAsync(
            "parcels", 0, new FeatureServerQueryParams(), VectorPayloadFormat.FlatGeobuf),
    };

    public static TheoryData<string> DownloadNames => [.. Downloads.Keys];

    public static TheoryData<string> FeaturePageNames => [.. FeaturePages.Keys];

    [Theory]
    [MemberData(nameof(DownloadNames))]
    public async Task DownloadOverTheDefaultLimit_IsRefused(string download)
    {
        using var host = new RestClientHost(Download(() => Declaring(DefaultLimit + 1)));

        AssertTooLarge(await Assert.ThrowsAnyAsync<HonuaHttpException>(() => Downloads[download](host)));
    }

    [Theory]
    [MemberData(nameof(FeaturePageNames))]
    public async Task FeaturePageOverTheDefaultLimit_IsRefused(string page)
    {
        var mediaType = page == "FeatureServerVector" ? "application/octet-stream" : "application/geo+json";
        using var host = new RestClientHost((_, _) => Task.FromResult(Filled(mediaType, " ", padding: ' ')));

        var failure = await Assert.ThrowsAnyAsync<HonuaHttpException>(() => FeaturePages[page](host));

        AssertTooLarge(failure);
        Assert.Equal(page.StartsWith("FeatureServer", StringComparison.Ordinal), failure is HonuaFeatureServerResponseTooLargeException);
    }

    [Theory]
    [InlineData("OgcFeatures")]
    [InlineData("OgcVector")]
    [InlineData("FeatureServer")]
    [InlineData("WfsFeatures")]
    [InlineData("WfsVector")]
    public async Task FeaturePageLimit_CanBeChanged(string page)
    {
        const string features = """{"type":"FeatureCollection","features":[]}""";
        ServerReply reply = (_, _) => Task.FromResult(Reply("application/geo+json", [Encoding.UTF8.GetBytes(features)]));
        using var lowered = new RestClientHost(reply, new() { Configure = options => SetLimits(options, features.Length - 1) });
        using var raised = new RestClientHost(reply, new() { Configure = options => SetLimits(options, features.Length) });

        AssertTooLarge(await Assert.ThrowsAnyAsync<HonuaHttpException>(() => FeaturePages[page](lowered)));
        await FeaturePages[page](raised);
    }

    [Theory]
    [MemberData(nameof(DownloadNames))]
    public async Task DownloadLargerThanMemoryHolds_IsRefusedWhateverTheLimit(string download)
    {
        using var host = new RestClientHost(
            Download(() => Declaring(Array.MaxLength + 1L)), new() { Configure = options => SetLimits(options, long.MaxValue) });

        var failure = await Assert.ThrowsAnyAsync<HonuaHttpException>(() => Downloads[download](host));

        AssertTooLarge(failure);
        Assert.Contains($"{Array.MaxLength} bytes", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("OgcFeatures")]
    [InlineData("FeatureServer")]
    public async Task FeaturePageLargerThanAStringHolds_IsRefusedWhateverTheLimit(string page)
    {
        using var host = new RestClientHost(
            (_, _) => Task.FromResult(Declaring(1L << 30, "application/geo+json")), new() { Configure = options => SetLimits(options, long.MaxValue) });

        AssertTooLarge(await Assert.ThrowsAnyAsync<HonuaHttpException>(() => FeaturePages[page](host)));
    }

    [Theory]
    [InlineData("OgcFeatures")]
    [InlineData("FeatureServer")]
    public async Task GeoParquetPage_FollowsTheRaisedLimit(string client)
    {
        using var host = new RestClientHost(
            (_, _) => Task.FromResult(Filled("application/vnd.apache.parquet", "PAR1")), new() { Configure = options => SetLimits(options, 2 * DefaultLimit) });

        var failure = await Record.ExceptionAsync(() => client == "OgcFeatures"
            ? host.Client<HonuaOgcFeaturesClient>().GetItemsVectorAsync("parcels", format: VectorPayloadFormat.GeoParquet)
            : host.Client<HonuaFeatureServerClient>().QueryVectorAsync("parcels", 0, new FeatureServerQueryParams(), VectorPayloadFormat.GeoParquet));

        Assert.Contains("footer", failure?.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TilesClient_CanBeRegisteredByTheApplication()
    {
        var services = new ServiceCollection();
        services.AddHttpClient<HonuaOgcTilesClient>();
        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<HonuaOgcTilesClient>());
    }

    [Theory]
    [InlineData(1024)]
    [InlineData(2048)]
    [InlineData(4096)]
    public async Task ApplyEvent_IsDeliveredBeforeTheServerSendsMore(int frameLength)
    {
        const string start = """data: {"sequence":1,"kind":"ApplyCompleted","applyToken":"a","timestamp":"2026-04-29T07:00:01Z"}""";
        var frame = Encoding.UTF8.GetBytes($"{start.PadRight(frameLength - 2)}\n\n");
        var connection = new Pipe();
        await connection.Writer.WriteAsync(frame);
        var body = new StreamContent(connection.Reader.AsStream());
        body.Headers.ContentType = new("text/event-stream");
        using var host = new RestClientHost((_, _) => Task.FromResult(new HttpResponseMessage { Content = body }));

        await using var apply = await host.Client<HonuaSpecClient>().ApplyAsync(new() { GrammarVersion = "1", ProcessFamilyVersion = "1" });
        await using var events = apply.Events.GetAsyncEnumerator();

        Assert.True(await events.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task ExceptionReportOverTheDefaultLimit_IsRefused()
    {
        using var host = new RestClientHost((_, _) => Task.FromResult(Filled("application/geo+json", "<ows:ExceptionReport>")));

        AssertTooLarge(await Assert.ThrowsAnyAsync<HonuaHttpException>(() =>
            host.Client<HonuaWfsClient>().GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" })));
    }

    [Fact]
    public async Task ApplyEventOverTheDefaultLimit_IsRefused()
    {
        using var host = new RestClientHost((_, _) => Task.FromResult(Filled("text/event-stream", "data: ")));

        AssertTooLarge(await Assert.ThrowsAnyAsync<HonuaHttpException>(() => ReadEventsAsync(host)));
    }

    [Fact]
    public async Task ExportedImage_ArrivesWhileItIsRead()
    {
        var connection = new Pipe();
        await connection.Writer.WriteAsync(new byte[8192]);
        var body = new StreamContent(connection.Reader.AsStream());
        body.Headers.ContentType = new("image/png");
        using var host = new RestClientHost((_, _) => Task.FromResult(new HttpResponseMessage { Content = body }));

        using var image = await host.Client<HonuaImageServerClient>().ExportImageAsync(
            new() { ServiceId = "imagery", BoundingBox = new(), Width = 1, Height = 1 }).WaitAsync(TimeSpan.FromSeconds(10));
        await connection.Writer.WriteAsync(new byte[8192]);
        await connection.Writer.CompleteAsync();
        using var received = new MemoryStream();
        await image.Content.CopyToAsync(received);

        Assert.Equal(2 * 8192, received.Length);
    }

    [Theory]
    [MemberData(nameof(DownloadNames))]
    public async Task DownloadLimit_CanBeLoweredAndRaised(string download)
    {
        var tenBytes = Download(() => Reply("application/octet-stream", [[1, 2, 3, 4, 5], [6, 7, 8, 9, 10]]));
        using var lowered = new RestClientHost(tenBytes, new() { Configure = options => SetLimits(options, 9) });
        using var raised = new RestClientHost(tenBytes, new() { Configure = options => SetLimits(options, 10) });
        using var unlimited = new RestClientHost(tenBytes, new() { Configure = options => SetLimits(options, long.MaxValue) });

        AssertTooLarge(await Assert.ThrowsAnyAsync<HonuaHttpException>(() => Downloads[download](lowered)));
        Assert.Equal(10, await Downloads[download](raised));
        Assert.Equal(10, await Downloads[download](unlimited));
    }

    [Theory]
    [InlineData(typeof(HonuaSpecClientOptions), "MaxArtifactBytes")]
    [InlineData(typeof(HonuaSpecClientOptions), "MaxEventLength")]
    [InlineData(typeof(HonuaProcessesClientOptions), "MaxRawResultBytes")]
    [InlineData(typeof(HonuaCogClientOptions), "MaxTileBytes")]
    [InlineData(typeof(HonuaOgcFeaturesClientOptions), "MaxTileBytes")]
    [InlineData(typeof(HonuaOgcFeaturesClientOptions), "MaxResponseBytes")]
    [InlineData(typeof(HonuaWfsClientOptions), "MaxResponseBytes")]
    [InlineData(typeof(HonuaGeoServicesClientOptions), "FeatureServerMaxResponseBytes")]
    public void SizeLimitOfZero_IsRefused(Type client, string setting)
    {
        var failure = Record.Exception(() => new RestClientHost(
            Download(() => Declaring(1)),
            new() { Configure = options => (options.GetType() == client ? client.GetProperty(setting) : null)?.SetValue(options, 0L) }));

        Assert.Equal($"{setting} must be greater than zero.", Assert.IsType<HonuaConfigurationException>(failure?.GetBaseException()).Message);
    }

    [Fact]
    public void SizeLimits_AreReadFromConfiguration()
    {
        var section = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Honua:BaseAddress"] = RestClientHost.BaseAddress.AbsoluteUri,
            ["Honua:MaxArtifactBytes"] = "1",
            ["Honua:MaxEventLength"] = "2",
            ["Honua:MaxRawResultBytes"] = "3",
            ["Honua:MaxTileBytes"] = "4",
            ["Honua:MaxResponseBytes"] = "5",
            ["Honua:FeatureServerMaxResponseBytes"] = "6",
        }).Build().GetSection("Honua");
        List<long> limits = [];

        _ = new ServiceCollection()
            .AddHonuaSpec(section, options => limits.AddRange([options.MaxArtifactBytes, options.MaxEventLength]))
            .AddHonuaProcesses(section, options => limits.Add(options.MaxRawResultBytes))
            .AddHonuaCog(section, options => limits.Add(options.MaxTileBytes))
            .AddHonuaOgcTiles(section, options => limits.Add(options.MaxTileBytes))
            .AddHonuaOgcFeatures(section, options => limits.Add(options.MaxResponseBytes))
            .AddHonuaWfs(section, options => limits.Add(options.MaxResponseBytes))
            .AddHonuaFeatureServer(section, options => limits.Add(options.FeatureServerMaxResponseBytes));

        Assert.Equal([1, 2, 3, 4, 4, 5, 5, 6], limits);
    }

    [Fact]
    public async Task ApplyEventLimit_CountsTheDataOfOneEvent()
    {
        const string data = """{"sequence":1,"kind":"ApplyCompleted","applyToken":"a","timestamp":"2026-04-29T07:00:01Z"}""";
        var stream = Encoding.UTF8.GetBytes($": a comment\n\ndata: {data}\n\n");
        ServerReply reply = (_, _) => Task.FromResult(Reply("text/event-stream", [stream]));
        using var lowered = new RestClientHost(reply, new() { Configure = options => SetLimits(options, data.Length - 1) });
        using var raised = new RestClientHost(reply, new() { Configure = options => SetLimits(options, data.Length) });

        AssertTooLarge(await Assert.ThrowsAnyAsync<HonuaHttpException>(() => ReadEventsAsync(lowered)));
        Assert.Single(await ReadEventsAsync(raised));
    }

    [Fact]
    public async Task ApplyEventLimit_DoesNotCountKeepAliveComments()
    {
        const string start = """data: {"sequence":1,"kind":"ApplyCompleted","applyToken":"a",""";
        const string end = """data: "timestamp":"2026-04-29T07:00:01Z"}""";
        var stream = Encoding.UTF8.GetBytes($"{start}\n: {new string('-', 200)}\n{end}\n\n");
        ServerReply reply = (_, _) => Task.FromResult(Reply("text/event-stream", [stream]));
        var data = start.Length + end.Length - (2 * "data: ".Length) + "\n".Length;
        using var lowered = new RestClientHost(reply, new() { Configure = options => SetLimits(options, data - 1) });
        using var raised = new RestClientHost(reply, new() { Configure = options => SetLimits(options, data) });

        AssertTooLarge(await Assert.ThrowsAnyAsync<HonuaHttpException>(() => ReadEventsAsync(lowered)));
        Assert.Single(await ReadEventsAsync(raised));
    }

    private static void SetLimits(IHonuaClientOptions options, long limit)
    {
        switch (options)
        {
            case HonuaSpecClientOptions spec:
                (spec.MaxArtifactBytes, spec.MaxEventLength) = (limit, limit);
                break;
            case HonuaProcessesClientOptions processes:
                processes.MaxRawResultBytes = limit;
                break;
            case HonuaCogClientOptions cog:
                cog.MaxTileBytes = limit;
                break;
            case HonuaOgcFeaturesClientOptions ogc:
                (ogc.MaxTileBytes, ogc.MaxResponseBytes) = (limit, limit);
                break;
            case HonuaGeoServicesClientOptions geoServices:
                geoServices.FeatureServerMaxResponseBytes = limit;
                break;
            case HonuaWfsClientOptions wfs:
                wfs.MaxResponseBytes = limit;
                break;
        }
    }

    private static void AssertTooLarge(HonuaHttpException failure)
    {
        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        Assert.Equal("response_too_large", failure.FailureReceipt.Code);
    }

    private static async Task<List<SpecApplyEvent>> ReadEventsAsync(RestClientHost host)
    {
        await using var stream = await host.Client<HonuaSpecClient>().ApplyAsync(new() { GrammarVersion = "1", ProcessFamilyVersion = "1" });
        List<SpecApplyEvent> events = [];
        await foreach (var applied in stream.Events)
        {
            events.Add(applied);
        }

        return events;
    }

    private static ServerReply Download(Func<HttpResponseMessage> download) => (request, _) => Task.FromResult(
        request.RequestUri!.AbsolutePath.EndsWith("/processes/buffer", StringComparison.Ordinal)
            ? Reply("application/json", ["""{"id":"buffer","version":"1","jobControlOptions":["sync-execute"]}"""u8.ToArray()])
            : download());

    private static HttpResponseMessage Filled(string mediaType, string start, char padding = 'x')
    {
        var bytes = new byte[start.Length + DefaultLimit + 1];
        bytes.AsSpan().Fill((byte)padding);
        Encoding.ASCII.GetBytes(start).CopyTo(bytes, 0);
        var content = new StreamContent(new MemoryStream(bytes));
        content.Headers.ContentType = new(mediaType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static HttpResponseMessage Declaring(long length, string mediaType = "application/octet-stream")
    {
        var response = Reply(mediaType, [[1]]);
        response.Content.Headers.ContentLength = length;
        return response;
    }

    private static HttpResponseMessage Reply(string mediaType, byte[][] pieces)
    {
        var content = new PacedContent(pieces, _ => Task.CompletedTask);
        content.Headers.ContentType = new(mediaType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }
}
