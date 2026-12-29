// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.Testing;

namespace Honua.Sdk.OgcFeatures.Tests.OData;

public sealed class ODataContinuationLinkMessageTests
{
    [Theory]
    [InlineData("https://reader:secret@other.example.test/odata/Parcels")]
    [InlineData("//reader:secret@other.example.test/odata/Parcels")]
    [InlineData("ftp://reader:secret@other.example.test/odata/Parcels")]
    [InlineData("\\\\reader:secret@other.example.test\\odata")]
    public async Task RejectedLink_LeavesOutUserInformation(string link)
    {
        var page = JsonSerializer.Serialize(new Dictionary<string, object> { ["value"] = Array.Empty<int>(), ["@odata.nextLink"] = link });
        using var http = new HttpClient(new MockHttpHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page, Encoding.UTF8, "application/json") })))
        {
            BaseAddress = new Uri("https://gis.example.test"),
        };

        var failure = await Assert.ThrowsAsync<HonuaODataException>(async () =>
        {
            await foreach (var _ in new HonuaODataClient(http).QueryPagesAsync("Parcels"))
            {
            }
        });

        Assert.DoesNotContain("secret", failure.ToString(), StringComparison.Ordinal);
    }
}
