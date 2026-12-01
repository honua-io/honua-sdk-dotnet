// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Exceptions;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class OgcMergePatchDocumentTests
{
    [Theory]
    [InlineData("""{"receipt":7,"extension":{"value":[null,2]}}""")]
    [InlineData("""[1,"accepted"]""")]
    [InlineData("null")]
    public async Task PatchItemDocumentPreservesMergePatchAndResponse(string response)
    {
        using var patch = JsonDocument.Parse("""{"properties":{"deleted":null},"extension":[1,true]}""");
        var client = TestHelpers.CreateOgcFeaturesClient(async request =>
        {
            Assert.Equal(HttpMethod.Patch, request.Method);
            Assert.Equal("/ogc/features/collections/Water%20Lines/items/A%2FB", request.RequestUri!.PathAndQuery);
            Assert.Equal("application/merge-patch+json", request.Content!.Headers.ContentType!.MediaType);
            using var actual = JsonDocument.Parse(await request.Content.ReadAsStringAsync());
            Assert.True(JsonElement.DeepEquals(patch.RootElement, actual.RootElement));
            return TestHelpers.CreateRawJsonResponse(response);
        });

        using var document = await client.PatchItemDocumentAsync(CreateRequest(patch.RootElement));

        using var expected = JsonDocument.Parse(response);
        Assert.True(JsonElement.DeepEquals(expected.RootElement, document.RootElement));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "   ")]
    [InlineData(HttpStatusCode.NoContent, "")]
    public async Task EmptySuccessReturnsAnEmptyObject(HttpStatusCode status, string body)
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(body, status)));
        using var patch = JsonDocument.Parse("{}");

        using var document = await client.PatchItemDocumentAsync(CreateRequest(patch.RootElement));

        Assert.Equal("{}", document.RootElement.GetRawText());
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, """{"detail":"stale revision"}""", HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.OK, "invalid document", HttpStatusCode.BadGateway)]
    public async Task FailureCarriesStatusAndOriginalBody(HttpStatusCode status, string body, HttpStatusCode expected)
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(body, status)));
        using var patch = JsonDocument.Parse("{}");

        var error = await Assert.ThrowsAsync<HonuaOgcFeaturesException>(
            () => client.PatchItemDocumentAsync(CreateRequest(patch.RootElement)));

        Assert.Equal(expected, error.StatusCode);
        Assert.Equal(body, error.ResponseBody);
        Assert.NotNull(error.FailureReceipt);
    }

    private static OgcPatchItemRequest CreateRequest(JsonElement patch) => new()
    {
        CollectionId = "Water Lines",
        FeatureId = "A/B",
        Patch = patch
    };
}
