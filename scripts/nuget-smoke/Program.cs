// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Models;

await using var client = HonuaClient.Create(new Uri("https://example.invalid/"), options =>
{
    options.UseGeoServices = true;
    options.PrimaryHttpMessageHandlerFactory = () => new FeatureHandler();
});
var published = new PublishedLayerSummary { ServiceName = "parks", ServiceLayerIndex = 0, StorageLayerId = 37 };
var source = client.Layer(published, FeatureProtocolIds.GeoServicesFeatureService);
var ids = await source.QueryAllAsync(new SourceQuery { ReturnIdsOnly = true, Limit = 3 });
if (!ids.ObjectIds.SequenceEqual([1L, 2L, 3L]) || !ids.HasMoreResults)
{
    throw new InvalidOperationException("Installed SDK failed to collect a bounded ID result.");
}

sealed class FeatureHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        if (!uri.AbsolutePath.EndsWith("/parks/FeatureServer/0/query", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unexpected layer address {uri.AbsolutePath}");
        }

        var json = uri.Query.Contains("resultOffset=2", StringComparison.Ordinal)
            ? """{"objectIds":[3,4],"exceededTransferLimit":false}"""
            : """{"objectIds":[1,2],"exceededTransferLimit":true}""";
        return Task.FromResult(new HttpResponseMessage { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }
}
