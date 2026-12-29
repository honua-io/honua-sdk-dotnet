// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Extensions;
using Honua.Sdk.OgcFeatures.OData.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Honua.Sdk.OgcFeatures.Tests.OData;

public sealed class HonuaODataCrudAndResilienceTests
{
    [Fact]
    public async Task CrudOperations_SendExpectedMethodsPathsHeadersAndPayloads()
    {
        var captured = new List<(HttpMethod Method, string Path, string? IfMatch, string? Body)>();
        using var handler = CreateCrudMockHandler(captured);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);
        var key = ODataEntityKey.ForFeature(layerId: 0, objectId: 7);

        using var createDoc = JsonDocument.Parse("""{"name":"Created"}""");
        var created = await client.CreateEntityAsync("Layers(0)/Features", new ODataEntityWriteRequest { Payload = createDoc.RootElement });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("\"v1\"", created.ETag);
        Assert.Equal("https://honua.test/odata/Features(LayerId=0,ObjectId=7)", created.Location?.AbsoluteUri);
        Assert.Equal(7, created.Entity!.Value.GetProperty("ObjectId").GetInt32());

        var fetched = await client.GetEntityAsync(key);
        Assert.Equal("Fetched", fetched.Entity!.Value.GetProperty("name").GetString());

        using var putDoc = JsonDocument.Parse("""{"name":"Replaced"}""");
        var updated = await client.UpdateEntityAsync(key, new ODataEntityWriteRequest
        {
            Payload = putDoc.RootElement,
            Options = new ODataWriteOptions { IfMatch = "\"v1\"" },
        });
        Assert.Equal("\"v2\"", updated.ETag);

        using var patchDoc = JsonDocument.Parse("""{"name":"Patched"}""");
        var patched = await client.PatchEntityAsync(key, new ODataEntityWriteRequest
        {
            Payload = patchDoc.RootElement,
            Options = new ODataWriteOptions { IfMatch = "\"v2\"" },
        });
        Assert.Equal(HttpStatusCode.NoContent, patched.StatusCode);
        Assert.Null(patched.Entity);

        await client.DeleteEntityAsync(key, new ODataWriteOptions { IfMatch = "\"v2\"" });

        Assert.Equal(5, captured.Count);
        Assert.Equal((HttpMethod.Post, "/odata/Layers(0)/Features", null), (captured[0].Method, captured[0].Path, captured[0].IfMatch));
        Assert.Equal((HttpMethod.Get, "/odata/Features(LayerId=0,ObjectId=7)", null), (captured[1].Method, captured[1].Path, captured[1].IfMatch));
        Assert.Equal((HttpMethod.Put, "/odata/Features(LayerId=0,ObjectId=7)", "\"v1\""), (captured[2].Method, captured[2].Path, captured[2].IfMatch));
        Assert.Equal((HttpMethod.Patch, "/odata/Features(LayerId=0,ObjectId=7)", "\"v2\""), (captured[3].Method, captured[3].Path, captured[3].IfMatch));
        Assert.Equal((HttpMethod.Delete, "/odata/Features(LayerId=0,ObjectId=7)", "\"v2\""), (captured[4].Method, captured[4].Path, captured[4].IfMatch));
    }

    [Fact]
    public async Task ErrorEnvelopesAndBoundsAndPathValidation_ThrowTypedExceptions()
    {
        using var errorHandler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent("""{"error":{"code":"ConcurrentUpdate","message":"Row changed under lock."}}""", Encoding.UTF8, "application/json"),
        }));
        using var errorHttp = new HttpClient(errorHandler) { BaseAddress = new Uri("https://honua.test") };
        var errorClient = new HonuaODataClient(errorHttp);

        using var doc = JsonDocument.Parse("""{"name":"x"}""");
        var ex = await Assert.ThrowsAsync<HonuaODataException>(() =>
            errorClient.PatchEntityAsync(ODataEntityKey.ForFeature(0, 1), new ODataEntityWriteRequest { Payload = doc.RootElement }));
        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
        Assert.Equal("ConcurrentUpdate", ex.ErrorCode);
        Assert.Equal("Row changed under lock.", ex.Message);
        Assert.Equal(HonuaFailureKind.Conflict, ex.FailureReceipt?.Kind);

        using var bigHandler = new MockHttpHandler(_ => Task.FromResult(HonuaODataClientTests.JsonResponse(new string('a', 1024))));
        using var bigHttp = new HttpClient(bigHandler) { BaseAddress = new Uri("https://honua.test") };
        var boundedClient = new HonuaODataClient(bigHttp, new HonuaODataClientOptions { MaxResponseBytes = 128 });
        await Assert.ThrowsAsync<HonuaODataException>(() => boundedClient.QueryEntitiesAsync("Features"));

        await Assert.ThrowsAsync<ArgumentException>(() => errorClient.QueryEntitiesAsync("../admin"));
        await Assert.ThrowsAsync<ArgumentException>(() => errorClient.GetEntityAsync(new ODataEntityKey("Features", "1/../../secret")));
    }

    [Fact]
    public async Task CancellationToken_PropagatesToHttpTransport()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        using var handler = new MockHttpHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(HonuaODataClientTests.JsonResponse("""{"value":[]}"""));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.QueryEntitiesAsync("Features", cancellationToken: cts.Token));
    }

    [Fact]
    public void DiRegistration_SupportsActionUriAndProtocolConfigurationOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaOData(new Uri("https://honua.test"), o => o.ApiKey = "secret-key");
        using var provider = services.BuildServiceProvider();
        Assert.IsType<HonuaODataClient>(provider.GetRequiredService<IHonuaODataClient>());

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OData:BaseAddress"] = "https://honua.test",
                ["OData:BasePath"] = "/custom/odata",
                ["OData:MaxResponseBytes"] = "4096",
                ["OData:MaxAutoPages"] = "12",
            })
            .Build();
        var configServices = new ServiceCollection();
        configServices.AddHonuaOData(config.GetSection("OData"));
        using var configProvider = configServices.BuildServiceProvider();
        Assert.IsType<HonuaODataClient>(configProvider.GetRequiredService<IHonuaODataClient>());
        var bound = configProvider.GetRequiredService<IOptions<HonuaODataClientOptions>>().Value;
        Assert.Equal("/custom/odata", bound.BasePath);
        Assert.Equal(4096L, bound.MaxResponseBytes);
        Assert.Equal(12, bound.MaxAutoPages);

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaOData(o =>
        {
            o.BaseAddress = new Uri("https://honua.test");
            o.MaxResponseBytes = 0;
        }));

        var malformed = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OData:BaseAddress"] = "https://honua.test",
                ["OData:MaxAutoPages"] = "many",
            })
            .Build();
        Assert.Throws<HonuaConfigurationException>(() => new ServiceCollection().AddHonuaOData(malformed.GetSection("OData")));
    }

    private static MockHttpHandler CreateCrudMockHandler(List<(HttpMethod Method, string Path, string? IfMatch, string? Body)> captured)
        => new(async req =>
        {
            var ifMatch = req.Headers.TryGetValues("If-Match", out var vals) ? vals.FirstOrDefault() : null;
            var body = req.Content is null ? null : await req.Content.ReadAsStringAsync();
            captured.Add((req.Method, req.RequestUri!.PathAndQuery, ifMatch, body));
            return BuildCrudResponse(req.Method);
        });

    private static HttpResponseMessage BuildCrudResponse(HttpMethod method)
    {
        if (method == HttpMethod.Post)
        {
            var created = new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"ObjectId":7,"name":"Created"}""", Encoding.UTF8, "application/json"),
            };
            created.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
            created.Headers.Location = new Uri("https://honua.test/odata/Features(LayerId=0,ObjectId=7)");
            return created;
        }

        if (method == HttpMethod.Put)
        {
            var replaced = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"ObjectId":7,"name":"Replaced"}""", Encoding.UTF8, "application/json"),
            };
            replaced.Headers.ETag = new EntityTagHeaderValue("\"v2\"");
            return replaced;
        }

        if (method == HttpMethod.Patch || method == HttpMethod.Delete)
        {
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        return HonuaODataClientTests.JsonResponse("""{"ObjectId":7,"name":"Fetched"}""");
    }

    [Theory]
    [InlineData("50%", "'50%25'")]
    [InlineData("a%2Cb", "'a%252Cb'")]
    public async Task KeyWithAPercentSign_IsSentAsWritten(string value, string expected)
    {
        Uri? sent = null;
        using var handler = new MockHttpHandler(request =>
        {
            sent = request.RequestUri;
            return Task.FromResult(HonuaODataClientTests.JsonResponse("""{"Code":"x"}"""));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };

        await new HonuaODataClient(http).GetEntityAsync(new ODataEntityKey("Zones", $"'{value}'"));

        Assert.EndsWith($"/Zones({expected})", sent!.AbsoluteUri, StringComparison.Ordinal);
    }
}
