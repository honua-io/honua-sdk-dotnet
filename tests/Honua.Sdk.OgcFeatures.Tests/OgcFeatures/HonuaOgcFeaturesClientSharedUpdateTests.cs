// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class HonuaOgcFeaturesClientSharedUpdateTests
{
    [Fact]
    public async Task Update_OfOneField_IsAMergePatchHoldingOnlyThatField()
    {
        var sent = await SendUpdateAsync(new FeatureEditFeature
        {
            ObjectId = 7,
            Attributes = new Dictionary<string, JsonElement> { ["status"] = JsonSerializer.SerializeToElement("closed") },
        });

        Assert.Equal(HttpMethod.Patch, sent.Method);
        Assert.Equal("application/merge-patch+json", sent.MediaType);
        Assert.EndsWith("/items/7", sent.Path, StringComparison.Ordinal);
        Assert.Equal("""{"properties":{"status":"closed"}}""", sent.Body);
    }

    [Theory]
    [InlineData("""{"type":"Point","coordinates":[-157.8,21.3]}""")]
    [InlineData("null")]
    public async Task Update_WithAGeometry_SendsItAndNoProperties(string geometry)
    {
        var sent = await SendUpdateAsync(new FeatureEditFeature { Id = "a/7", Geometry = JsonElement.Parse(geometry) });

        Assert.Equal(HttpMethod.Patch, sent.Method);
        Assert.EndsWith("/items/a%2F7", sent.Path, StringComparison.Ordinal);
        Assert.Equal($$"""{"geometry":{{geometry}}}""", sent.Body);
    }

    [Fact]
    public async Task Update_ClearingAField_SendsNullForThatField()
    {
        var sent = await SendUpdateAsync(new FeatureEditFeature
        {
            ObjectId = 7,
            Attributes = new Dictionary<string, JsonElement> { ["status"] = JsonElement.Parse("null") },
        });

        Assert.Equal("""{"properties":{"status":null}}""", sent.Body);
    }

    private static async Task<SentUpdate> SendUpdateAsync(FeatureEditFeature update)
    {
        SentUpdate? sent = null;
        IHonuaFeatureEditClient client = TestHelpers.CreateOgcFeaturesClient(async request =>
        {
            sent = new SentUpdate(
                request.Method,
                request.RequestUri!.AbsolutePath,
                request.Content!.Headers.ContentType?.MediaType,
                await request.Content.ReadAsStringAsync());
            return TestHelpers.CreateNoContentResponse();
        });

        var response = await client.ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { CollectionId = "buildings" },
            Updates = [update],
        });

        Assert.True(response.Succeeded);
        return sent!;
    }

    private sealed record SentUpdate(HttpMethod Method, string Path, string? MediaType, string Body);
}
