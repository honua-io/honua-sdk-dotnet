// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Maps;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Temporal.Models;
using Honua.Sdk.OgcFeatures.Tiles;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wmts;
using Honua.Sdk.Testing;

namespace Honua.Sdk.OgcFeatures.Tests;

public sealed class ErrorBodyWithSuccessStatusTests
{
    private const string Reason = "The parcels table is locked.";
    private const string Problem = $$$"""{"title":"Internal Server Error","status":500,"detail":"{{{Reason}}}"}""";
    private const string NamedError = $$$"""{"error":{"code":"InternalError","message":"{{{Reason}}}"}}""";
    private const string NumberedError = $$$"""{"error":{"code":"503","message":"{{{Reason}}}"}}""";
    private const string NamedAfterAFeature = $$$"""{"error":{"code":"FeatureNotFound","message":"{{{Reason}}}"}}""";
    private const string ProblemNamedAfterAFeature = $$$"""{"type":"FeatureNotFound","title":"Not Found","status":404,"detail":"{{{Reason}}}"}""";
    private const string ErrorWithAFeature = $$$"""{"error":{"feature":{"type":"Feature","id":"1"},"message":"{{{Reason}}}"}}""";
    private const string TextError = $$$"""{"error":"{{{Reason}}}"}""";

    public static TheoryData<string, HonuaFailureKind> ErrorBodies => new()
    {
        { Problem, HonuaFailureKind.Server },
        { NumberedError, HonuaFailureKind.Unavailable },
        { NamedError, HonuaFailureKind.Unknown },
        { ProblemNamedAfterAFeature, HonuaFailureKind.NotFound },
        { ErrorWithAFeature, HonuaFailureKind.Unknown },
        { NamedAfterAFeature, HonuaFailureKind.Unknown },
        { TextError, HonuaFailureKind.Unknown },
    };

    [Theory]
    [MemberData(nameof(ErrorBodies))]
    public async Task OgcFeatures_RaisesTheErrorOnEveryRead(string body, HonuaFailureKind kind)
    {
        var client = new HonuaOgcFeaturesClient(Server(body));

        AssertFailure(await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetItemsAsync("parcels")), kind);
        AssertFailure(await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetItemsStreamAsync("parcels")), kind);
        AssertFailure(await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetItemsStreamAsync("parcels", OgcFeaturesFormat.Parquet)), kind);
        AssertFailure(await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetItemsVectorAsync("parcels")), kind);
        AssertFailure(await Assert.ThrowsAsync<HonuaHttpException>(() => client.ListCollectionsAsync()), kind);
    }

    [Theory]
    [MemberData(nameof(ErrorBodies))]
    public async Task Temporal_RaisesTheErrorOnEveryRead(string body, HonuaFailureKind kind)
    {
        var client = new HonuaTemporalClient(Server(body));
        var diff = new TemporalDiffRequest { From = TemporalCheckpoint.ForGeneration(1) };

        AssertFailure(await Assert.ThrowsAsync<HonuaHttpException>(() => client.QueryAsOfAsync("parcels", 0)), kind);
        AssertFailure(await Assert.ThrowsAsync<HonuaHttpException>(() => client.DiffAsync("parcels", 0, diff)), kind);
        AssertFailure(await Assert.ThrowsAsync<HonuaHttpException>(
            () => client.GetFeatureTimelineAsync("parcels", 0, new TemporalTimelineRequest { FeatureId = 1 })), kind);
    }

    [Theory]
    [MemberData(nameof(ErrorBodies))]
    public async Task OData_RaisesTheErrorOnEveryRead(string body, HonuaFailureKind kind)
    {
        var client = new HonuaODataClient(Server(body));

        AssertFailure(await Assert.ThrowsAsync<HonuaODataException>(() => client.QueryEntitiesAsync("Parcels")), kind);
        AssertFailure(await Assert.ThrowsAsync<HonuaODataException>(() => client.GetServiceDocumentAsync()), kind);
    }

    [Fact]
    public async Task OgcFeature_MayHaveFieldsNamedLikeAnError()
    {
        const string feature = """{"type":"Feature","id":"7","status":500,"title":"Pipe","error":{"message":"none"},"properties":{"error":"none"}}""";
        var client = new HonuaOgcFeaturesClient(Server(feature));

        Assert.Equal("7", (await client.GetItemAsync("pipes", "7")).Id?.ToString());

        await using var download = await client.GetItemsStreamAsync("pipes");
        using var reader = new StreamReader(download);
        Assert.Equal(feature, await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task ODataEntity_MayHaveFieldsNamedLikeAnError()
    {
        const string page = """{"@odata.context":"$metadata#Pipes","status":500,"title":"Pipe","error":{"message":"none"},"value":[{"id":7,"error":"none"}]}""";
        var client = new HonuaODataClient(Server(page));

        Assert.Single((await client.QueryEntitiesAsync("Pipes")).Entities);
    }

    [Theory]
    [InlineData("""{"id":7,"status":500,"title":"Pipe","detail":"Burst"}""")]
    [InlineData("""{"id":7,"error":{"code":"E1","message":"Burst"}}""")]
    [InlineData("""{"status":404,"title":"Pipe"}""")]
    [InlineData("""{"error":"Burst"}""")]
    public async Task ODataEntity_WithoutItsMetadata_MayHaveFieldsNamedLikeAnError(string entity)
    {
        var client = new HonuaODataClient(Server(entity));
        var key = new ODataEntityKey("Pipes", "7");

        Assert.Equal(entity, (await client.GetEntityAsync(key)).Entity?.GetRawText());
        Assert.Equal(entity, (await client.PatchEntityAsync(key, new ODataEntityWriteRequest { Payload = JsonElement.Parse("{}") })).Entity?.GetRawText());
    }

    [Theory]
    [InlineData(NamedError, "application/json", HonuaFailureKind.Unknown)]
    [InlineData(NumberedError, "application/json", HonuaFailureKind.Unavailable)]
    [InlineData(Problem, "application/problem+json", HonuaFailureKind.Server)]
    public async Task ODataEntity_ErrorInsteadOfTheEntity_IsRaised(string body, string mediaType, HonuaFailureKind kind)
    {
        var client = new HonuaODataClient(Server(body, mediaType));

        AssertFailure(await Assert.ThrowsAsync<HonuaODataException>(() => client.GetEntityAsync(new ODataEntityKey("Pipes", "7"))), kind);
    }

    public static TheoryData<string, string, string> MessagesInsteadOfAnImage => new()
    {
        { Problem, "application/problem+json", Reason },
        { "<html><body>Sign in</body></html>", "text/html", "Expected binary content, but received 'text/html'." },
    };

    [Theory]
    [MemberData(nameof(MessagesInsteadOfAnImage))]
    public async Task MapsAndTiles_MessageInsteadOfTheImage_IsRaised(string body, string mediaType, string message)
    {
        var http = Server(body, mediaType);
        var map = new WmsGetMapRequest { Layers = ["parcels"], BoundingBox = "0,0,10,10" };
        var tile = new WmtsGetTileRequest { Layer = "parcels", TileMatrixSet = "WebMercatorQuad", TileMatrix = "0", TileRow = 0, TileCol = 0 };

        await AssertRaisedAsync(() => new HonuaWmsClient(http).GetMapAsync("parcels", map));
        await AssertRaisedAsync(() => new HonuaWmtsClient(http).GetTileAsync("parcels", tile));
        await AssertRaisedAsync(() => new HonuaOgcMapsClient(http).GetMapAsync());
        await AssertRaisedAsync(() => new HonuaOgcTilesClient(http).GetTileAsync("parcels", "WebMercatorQuad", 0, 0, 0));

        async Task AssertRaisedAsync(Func<Task> read)
        {
            var failure = await Assert.ThrowsAnyAsync<HonuaHttpException>(read);
            Assert.Equal((message, body), (failure.Message, failure.ResponseBody));
        }
    }

    private static void AssertFailure(HonuaHttpException failure, HonuaFailureKind kind)
    {
        Assert.Equal(Reason, failure.Message);
        Assert.Equal((kind, HttpStatusCode.OK), (failure.FailureKind, failure.StatusCode));
    }

    private static HttpClient Server(string body, string mediaType = "application/json") => new(new MockHttpHandler((_, _) => Task.FromResult(
        new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, mediaType) })))
    {
        BaseAddress = new Uri("https://gis.example.test"),
    };
}
