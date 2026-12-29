// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class FeatureDxErgonomicsTests
{
    [Fact]
    public void FromAttributes_ConvertsPlainValuesAndRejectsNonFiniteOrUnsupported()
    {
        var feature = FeatureEditFeature.FromAttributes(
            new Dictionary<string, object?>
            {
                ["name"] = "Kapiolani",
                ["acres"] = 300.5,
                ["open"] = true,
                ["count"] = 12,
                ["note"] = null,
            },
            id: "1",
            objectId: 1);

        Assert.Equal("1", feature.Id);
        Assert.Equal(1L, feature.ObjectId);
        Assert.Equal("Kapiolani", feature.Attributes["name"].GetString());
        Assert.Equal(300.5, feature.Attributes["acres"].GetDouble());
        Assert.True(feature.Attributes["open"].GetBoolean());
        Assert.Equal(12, feature.Attributes["count"].GetInt32());
        Assert.Equal(JsonValueKind.Null, feature.Attributes["note"].ValueKind);

        Assert.Throws<ArgumentException>(() => FeatureEditFeature.FromAttributes(new Dictionary<string, object?> { ["x"] = double.NaN }));
        Assert.Throws<ArgumentException>(() => FeatureEditFeature.FromAttributes(new Dictionary<string, object?> { ["x"] = new object() }));
    }

    [Fact]
    public async Task QueryFeaturesAsync_StreamsRecordsAcrossMultiplePages()
    {
        var queryClient = new PagedStubQueryClient();
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parks/0",
                Protocol = FeatureProtocolIds.GeoServicesFeatureService,
                Locator = new SourceLocator { ServiceId = "parks", LayerId = 0 },
            },
            queryClient);

        var ids = new List<string?>();
        await foreach (var feature in source.QueryFeaturesAsync())
        {
            ids.Add(feature.Id);
        }

        Assert.Equal(["1", "2", "3"], ids);
    }

    private sealed class PagedStubQueryClient : IHonuaFeatureQueryClient
    {
        public string ProviderName => FeatureProtocolIds.GeoServicesFeatureService;

        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
            FeatureQueryRequest request,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            yield return new FeatureQueryResult { ProviderName = ProviderName, Features = [new FeatureRecord { Id = "1" }, new FeatureRecord { Id = "2" }], HasMoreResults = true };
            yield return new FeatureQueryResult { ProviderName = ProviderName, Features = [new FeatureRecord { Id = "3" }], HasMoreResults = false };
        }
    }
}
