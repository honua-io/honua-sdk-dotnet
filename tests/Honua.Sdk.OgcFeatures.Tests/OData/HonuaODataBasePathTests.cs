// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.Tests.OData;

public sealed class HonuaODataBasePathTests
{
    private static readonly ODataEntityKey Feature = ODataEntityKey.ForFeature(0, 7);

    [Theory]
    [InlineData("https://honua.test", "/odata")]
    [InlineData("https://honua.test/", "/odata")]
    [InlineData("https://honua.test/gis", "/gis/odata")]
    [InlineData("https://honua.test/gis/", "/gis/odata")]
    [InlineData("https://honua.test//other.test/gis", "/other.test/gis/odata")]
    public async Task EveryRequest_KeepsTheBasePathOfTheAddress(string address, string serviceRoot)
    {
        var paths = await SentPathsAsync(address, async client =>
        {
            await client.GetServiceDocumentAsync();
            await client.GetMetadataAsync();
            await client.QueryEntitiesAsync("Features");
            await client.QueryNextPageAsync(new Uri("Features?$skiptoken=1", UriKind.Relative));
            await client.GetDeltaAsync("Features");
            await client.GetEntityAsync(Feature);
            using var payload = JsonDocument.Parse("{}");
            var write = new ODataEntityWriteRequest { Payload = payload.RootElement };
            await client.CreateEntityAsync("Features", write);
            await client.UpdateEntityAsync(Feature, write);
            await client.PatchEntityAsync(Feature, write);
            await client.DeleteEntityAsync(Feature);
        });

        Assert.Equal(10, paths.Count);
        Assert.Equal(serviceRoot, paths[0]);
        Assert.All(paths.Skip(1), path => Assert.StartsWith(serviceRoot + "/", path, StringComparison.Ordinal));
    }

    [Fact]
    public async Task QueryPagesAsync_AbsoluteNextLinkUnderTheBasePath_IsFollowed()
    {
        var bodies = new Queue<string>(
        [
            """{"value":[{"id":0}],"@odata.nextLink":"https://honua.test/gis/odata/Features?$skiptoken=1"}""",
            """{"value":[{"id":1}]}""",
        ]);

        var paths = await SentPathsAsync(
            "https://honua.test/gis",
            async client => Assert.Equal(2, await client.QueryPagesAsync("Features").CountAsync()),
            bodies.Dequeue);

        Assert.Equal(["/gis/odata/Features", "/gis/odata/Features"], paths);
    }

    private static async Task<List<string>> SentPathsAsync(
        string address, Func<HonuaODataClient, Task> send, Func<string>? nextBody = null)
    {
        var paths = new List<string>();
        using var handler = new MockHttpHandler(request =>
        {
            paths.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(nextBody?.Invoke() ?? """{"value":[]}""", Encoding.UTF8, "application/json"),
            });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri(address) };
        await send(new HonuaODataClient(http));
        return paths;
    }
}
