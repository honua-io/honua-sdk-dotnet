// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Models;

await VerifyBoundedIdsAsync();

// Optional live check against the server's base-schema.sql fixture.
foreach (var url in args)
{
    await using var live = HonuaClient.Create(new Uri(url), options => options.UseGeoServices = true);
    var layer = live.Layer(new PublishedLayerSummary { ServiceName = "test_service", ServiceLayerIndex = 0, StorageLayerId = 37 }, FeatureProtocolIds.GeoServicesFeatureService);
    var all = await layer.QueryAllAsync(new SourceQuery { OrderBy = "objectid ASC" });
    var keys = await layer.QueryAllAsync(new SourceQuery { ReturnIdsOnly = true });
    var request = new SourceQuery { Offset = 1, Limit = 5, OrderBy = "objectid ASC" };
    var window = await layer.QueryAllAsync(request);
    var selectedIds = await layer.QueryObjectIdsAsync(request);
    var idWindow = await layer.QueryAllAsync(request with { ReturnIdsOnly = true });
    var empty = await layer.QueryAllAsync(new SourceQuery { Limit = 0 });
    var ordered = keys.ObjectIds.Order().Select(id => id.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    if (ordered.Distinct().Count() != 10 || !all.Features.Select(row => row.Id).SequenceEqual(ordered)
        || !selectedIds.SequenceEqual(ordered.Skip(1).Take(5))
        || !idWindow.ObjectIds.SequenceEqual(keys.ObjectIds.Order().Skip(1).Take(5))
        || !window.Features.Select(row => row.Id).SequenceEqual(ordered.Skip(1).Take(5)) || empty.Features.Count != 0)
    {
        throw new InvalidOperationException("Installed SDK returned inconsistent live features, object IDs or query windows.");
    }

    Console.WriteLine($"Verified IDs {string.Join(',', ordered)}, offset 1, limit 5, and limit 0.");
}

static async Task VerifyBoundedIdsAsync()
{
    using var first = JsonPage("""{"objectIdFieldName":"id","features":[{"attributes":{"id":1}},{"attributes":{"id":2}}],"exceededTransferLimit":true}""");
    using var last = JsonPage("""{"objectIdFieldName":"id","features":[{"attributes":{"id":3}},{"attributes":{"id":4}}],"exceededTransferLimit":false}""");
    await using var client = HonuaClient.Create(new Uri("https://example.invalid/"), options =>
    {
        options.UseGeoServices = true;
        options.PrimaryHttpMessageHandlerFactory = () => new FeatureHandler(first, last);
    });
    var published = new PublishedLayerSummary { ServiceName = "parks", ServiceLayerIndex = 0, StorageLayerId = 37 };
    var source = client.Layer(published, FeatureProtocolIds.GeoServicesFeatureService);
    var ids = await source.QueryAllAsync(new SourceQuery { ReturnIdsOnly = true, Limit = 3 });
    if (!ids.ObjectIds.SequenceEqual([1L, 2L, 3L]) || !ids.HasMoreResults)
    {
        throw new InvalidOperationException("Installed SDK failed to collect a bounded ID result.");
    }
}

static HttpResponseMessage JsonPage(string json) =>
    new() { Content = new StringContent(json, Encoding.UTF8, "application/json") };

sealed class FeatureHandler(HttpResponseMessage first, HttpResponseMessage last) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        if (!uri.AbsolutePath.EndsWith("/parks/FeatureServer/0/query", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unexpected layer address {uri.AbsolutePath}");
        }

        return Task.FromResult(uri.Query.Contains("resultOffset=2", StringComparison.Ordinal) ? last : first);
    }
}
