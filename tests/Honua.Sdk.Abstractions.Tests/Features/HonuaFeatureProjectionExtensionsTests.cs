// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Abstractions.Tests.Features;

public sealed class HonuaFeatureProjectionExtensionsTests
{
    [Fact]
    public void Deserialize_MapsAttributesSyntheticIdAndGeometry_AotSafely()
    {
        var record = new FeatureRecord
        {
            Id = "parcel-42",
            Attributes = new Dictionary<string, JsonElement>
            {
                ["name"] = JsonElement.Parse("\"Honolulu Lot\""),
                ["areaSqm"] = JsonElement.Parse("1250.5")
            },
            Geometry = JsonElement.Parse("""{"type":"Point","coordinates":[-157.86,21.31]}""")
        };

        var parcel = record.Deserialize(ProjectionTestJsonContext.Default.ParcelRecord);

        Assert.Equal("parcel-42", parcel.Id);
        Assert.Equal("Honolulu Lot", parcel.Name);
        Assert.Equal(1250.5, parcel.AreaSqm);
        Assert.True(parcel.Geometry.HasValue);
        Assert.Equal("Point", parcel.Geometry.Value.GetProperty("type").GetString());
    }

    [Fact]
    public void Deserialize_FillsANumericId()
    {
        var record = new FeatureRecord { Id = "42" };

        Assert.Equal(42, record.Deserialize(ProjectionTestJsonContext.Default.NumberedRecord).Id);
        Assert.Equal(42, record.Deserialize(ProjectionTestJsonContext.Default.OptionallyNumberedRecord).Id);
        Assert.Throws<JsonException>(() => new FeatureRecord { Id = "parcel-42" }.Deserialize(ProjectionTestJsonContext.Default.NumberedRecord));
    }

    [Fact]
    public void Project_KeepsEveryMemberOfThePage()
    {
        var page = new FeatureQueryResult
        {
            ProviderName = "features",
            NumberMatched = 9,
            NumberReturned = 2,
            ObjectIds = [4, 7],
            Extent = new FeatureBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4 },
            Crs = "EPSG:3857",
            HasMoreResults = true,
            ObjectIdFieldName = "id",
        };

        var projected = page.Project(ProjectionTestJsonContext.Default.ParcelRecord);

        foreach (var member in typeof(FeatureQueryResult).GetProperties().Where(member => member.Name != nameof(page.Features)))
        {
            var copy = typeof(FeatureQueryResult<ParcelRecord>).GetProperty(member.Name);
            Assert.True(copy is not null, $"The projected page has no {member.Name}.");
            Assert.Equal(member.GetValue(page), copy.GetValue(projected));
        }
    }

    [Fact]
    public void Deserialize_RespectsStrictUnmappedMembers_WhenTargetOmitsIdAndGeometry()
    {
        var record = new FeatureRecord
        {
            Id = "strict-1",
            Attributes = new Dictionary<string, JsonElement>
            {
                ["name"] = JsonElement.Parse("\"Strict Parcel\"")
            },
            Geometry = JsonElement.Parse("""{"type":"Point","coordinates":[0,0]}""")
        };

        var strict = record.Deserialize(ProjectionTestJsonContext.Default.StrictAttributeRecord);

        Assert.Equal("Strict Parcel", strict.Name);
    }

    [Fact]
    public void Deserialize_DoesNotOverwriteExplicitIdAttribute()
    {
        var record = new FeatureRecord
        {
            Id = "fallback-id",
            Attributes = new Dictionary<string, JsonElement>
            {
                ["id"] = JsonElement.Parse("\"attribute-id\""),
                ["name"] = JsonElement.Parse("\"Custom\"")
            }
        };

        var parcel = record.Deserialize(ProjectionTestJsonContext.Default.ParcelRecord);

        Assert.Equal("attribute-id", parcel.Id);
    }

    [Fact]
    public async Task QueryAsync_QueryPagesAsync_And_QueryAllAsync_ProjectSourceResults()
    {
        var source = new StubHonuaSource(BuildSamplePages());

        var singlePage = await source.QueryAsync(ProjectionTestJsonContext.Default.ParcelRecord);
        Assert.Equal("ogc-features", singlePage.ProviderName);
        Assert.Equal(2, singlePage.NumberMatched);
        Assert.True(singlePage.HasMoreResults);
        Assert.Single(singlePage.Features);
        Assert.Equal("Alpha", singlePage.Features[0].Name);

        var streamed = new List<ParcelRecord>();
        await foreach (var page in source.QueryPagesAsync(new SourceQuery { Limit = 10 }, ProjectionTestJsonContext.Default.ParcelRecord))
        {
            streamed.AddRange(page.Features);
        }

        Assert.Equal(["Alpha", "Beta"], streamed.Select(item => item.Name).ToArray());

        var all = await source.QueryAllAsync(ProjectionTestJsonContext.Default.ParcelRecord);
        Assert.Equal(2, all.Features.Count);
        Assert.Equal(["1", "2"], all.Features.Select(item => item.Id ?? string.Empty).ToArray());
    }

    private static FeatureQueryResult[] BuildSamplePages() =>
    [
        new FeatureQueryResult
        {
            ProviderName = "ogc-features",
            NumberMatched = 2,
            NumberReturned = 1,
            HasMoreResults = true,
            ObjectIdFieldName = "objectid",
            Features =
            [
                new FeatureRecord
                {
                    Id = "1",
                    Attributes = new Dictionary<string, JsonElement>
                    {
                        ["name"] = JsonElement.Parse("\"Alpha\""),
                        ["areaSqm"] = JsonElement.Parse("100")
                    }
                }
            ]
        },
        new FeatureQueryResult
        {
            ProviderName = "ogc-features",
            NumberMatched = 2,
            NumberReturned = 1,
            HasMoreResults = false,
            ObjectIdFieldName = "objectid",
            Features =
            [
                new FeatureRecord
                {
                    Id = "2",
                    Attributes = new Dictionary<string, JsonElement>
                    {
                        ["name"] = JsonElement.Parse("\"Beta\""),
                        ["areaSqm"] = JsonElement.Parse("200")
                    }
                }
            ]
        }
    ];

    private sealed class StubHonuaSource(IReadOnlyList<FeatureQueryResult> pages) : IHonuaSource
    {
        public SourceDescriptor Descriptor { get; } = new()
        {
            Id = "parcels",
            Protocol = FeatureProtocolIds.OgcFeatures,
            Locator = new SourceLocator { CollectionId = "parcels" }
        };

        public IReadOnlyList<string> Capabilities { get; } = [FeatureCapabilities.Query, FeatureCapabilities.Stream];

        public Task<FeatureQueryResult> QueryAsync(SourceQuery? query = null, CancellationToken cancellationToken = default)
            => Task.FromResult(pages[0]);

        public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
            SourceQuery? query = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var page in pages)
            {
                await Task.Yield();
                yield return page;
            }
        }

        public Task<FeatureQueryResult> QueryAllAsync(SourceQuery? query = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new FeatureQueryResult
            {
                ProviderName = pages[0].ProviderName,
                NumberMatched = pages[0].NumberMatched,
                NumberReturned = pages.Sum(p => p.Features.Count),
                Features = pages.SelectMany(p => p.Features).ToList()
            });

        public Task<IReadOnlyList<string>> QueryObjectIdsAsync(SourceQuery? query = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>([]);

        public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public object? Protocol(string protocolId) => null;

        public TClient? Protocol<TClient>(string? protocolId = null) where TClient : class => null;
    }

    internal sealed record NumberedRecord(long Id);

    internal sealed record OptionallyNumberedRecord(int? Id);

    internal sealed record ParcelRecord
    {
        public string? Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public double AreaSqm { get; init; }

        public JsonElement? Geometry { get; init; }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record StrictAttributeRecord
    {
        public string Name { get; init; } = string.Empty;
    }
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(HonuaFeatureProjectionExtensionsTests.ParcelRecord))]
[JsonSerializable(typeof(HonuaFeatureProjectionExtensionsTests.NumberedRecord))]
[JsonSerializable(typeof(HonuaFeatureProjectionExtensionsTests.OptionallyNumberedRecord))]
[JsonSerializable(typeof(HonuaFeatureProjectionExtensionsTests.StrictAttributeRecord))]
internal sealed partial class ProjectionTestJsonContext : JsonSerializerContext
{
}
