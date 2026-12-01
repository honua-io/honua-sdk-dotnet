// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class SourceFacadeTests
{
    [Theory]
    [InlineData("grpc", FeatureProtocolIds.Grpc)]
    [InlineData("geoservices-featureserver", FeatureProtocolIds.GeoServicesFeatureService)]
    [InlineData("FeatureServer", FeatureProtocolIds.GeoServicesFeatureService)]
    [InlineData("ogc-api-features", FeatureProtocolIds.OgcFeatures)]
    [InlineData("wfs", FeatureProtocolIds.Wfs)]
    public void Normalize_MapsProviderAliasesToCanonicalProtocolIds(string alias, string expected)
    {
        Assert.Equal(expected, FeatureProtocolIds.Normalize(alias));
        Assert.True(FeatureProtocolIds.Matches(alias, expected));
    }

    [Fact]
    public void DefaultsFor_ReturnsCanonicalCapabilitySet()
    {
        var geoservices = FeatureProtocolCapabilities.DefaultsFor("geoservices-featureserver");
        var wfs = FeatureProtocolCapabilities.DefaultsFor(FeatureProtocolIds.Wfs);

        Assert.Contains(FeatureCapabilities.Query, geoservices);
        Assert.Contains(FeatureCapabilities.QueryAggregate, geoservices);
        Assert.Contains(FeatureCapabilities.QueryRelated, geoservices);
        Assert.Contains(FeatureCapabilities.ApplyEdits, geoservices);
        Assert.Contains(FeatureCapabilities.Attachments, geoservices);
        Assert.Contains(FeatureCapabilities.Pbf, geoservices);
        Assert.Contains(FeatureCapabilities.Connect, geoservices);
        Assert.Contains(FeatureCapabilities.QueryExtent, wfs);
        Assert.Contains(FeatureCapabilities.QueryObjectIds, wfs);
        Assert.Contains(FeatureCapabilities.ApplyEdits, wfs);
    }

    [Fact]
    public void DefaultsFor_Grpc_MatchesCanonicalSevenCapabilities()
    {
        var grpc = FeatureProtocolCapabilities.DefaultsFor(FeatureProtocolIds.Grpc);

        Assert.Equal(
            [
                FeatureCapabilities.Query,
                FeatureCapabilities.QueryExtent,
                FeatureCapabilities.QueryObjectIds,
                FeatureCapabilities.ApplyEdits,
                FeatureCapabilities.Stream,
                FeatureCapabilities.QueryRelated,
                FeatureCapabilities.Attachments,
            ],
            grpc);
    }

    [Fact]
    public void Contains_NormalizesCapabilitySpelling()
    {
        Assert.True(FeatureCapabilities.Contains(["Query Object IDs"], FeatureCapabilities.QueryObjectIds));
        Assert.True(FeatureCapabilities.Contains(["queryaggregate"], FeatureCapabilities.QueryAggregate));
    }

    [Fact]
    public async Task HonuaSource_GetDescriptorAsync_UsesProviderDescriptorClient()
    {
        var discovered = new SourceDescriptor
        {
            Id = "parks",
            Protocol = FeatureProtocolIds.GeoServicesFeatureService,
            Locator = new SourceLocator { ServiceId = "svc", LayerId = 0 },
            Capabilities = [FeatureCapabilities.Query, FeatureCapabilities.QueryExtent],
            Schema = new SourceSchema
            {
                ObjectIdField = "OBJECTID",
                PrimaryKey = "OBJECTID",
                GeometryType = FeatureSpatialGeometryType.Point,
                SpatialReference = "EPSG:4326",
                Fields =
                [
                    new SourceField
                    {
                        Name = "NAME",
                        Alias = "Park name",
                        Type = "string",
                        Nullable = true,
                        Length = 128
                    }
                ]
            }
        };
        var queryClient = new FakeQueryClient("geoservices-featureserver", _ => []);
        var descriptorClient = new FakeDescriptorClient("geoservices-featureserver", discovered);
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parks",
                Protocol = FeatureProtocolIds.GeoServicesFeatureService,
                Locator = new SourceLocator { ServiceId = "svc", LayerId = 0 }
            },
            queryClient,
            editClient: null,
            nativeClient: queryClient,
            descriptorClient);

        var descriptor = await source.GetDescriptorAsync();

        Assert.Equal("OBJECTID", descriptor.Schema?.ObjectIdField);
        Assert.Equal(FeatureSpatialGeometryType.Point, descriptor.Schema?.GeometryType);
        Assert.Equal("Park name", descriptor.Schema?.Fields[0].Alias);
        Assert.Contains(FeatureCapabilities.QueryExtent, descriptor.Capabilities);
        Assert.Same(queryClient, source.Protocol<FakeQueryClient>());
    }

    [Fact]
    public async Task HonuaSource_QueryAllAsync_DrainsPagesAndSuppliesDescriptorSource()
    {
        FeatureQueryRequest? capturedRequest = null;
        var queryClient = new FakeQueryClient(
            "grpc",
            request =>
            {
                capturedRequest = request;
                return
                [
                    new FeatureQueryResult
                    {
                        ProviderName = "grpc",
                        Features =
                        [
                            new FeatureRecord
                            {
                                Id = "1",
                                Attributes = new Dictionary<string, JsonElement>
                                {
                                    ["name"] = JsonSerializer.SerializeToElement("One")
                                }
                            }
                        ],
                        NumberMatched = 2,
                        NumberReturned = 1,
                        HasMoreResults = true
                    },
                    new FeatureQueryResult
                    {
                        ProviderName = "grpc",
                        Features =
                        [
                            new FeatureRecord
                            {
                                Id = "2",
                                Attributes = new Dictionary<string, JsonElement>
                                {
                                    ["name"] = JsonSerializer.SerializeToElement("Two")
                                }
                            }
                        ],
                        NumberMatched = 2,
                        NumberReturned = 1
                    }
                ];
            });
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parks",
                Protocol = FeatureProtocolIds.Grpc,
                Locator = new SourceLocator { ServiceId = "svc", LayerId = 0 }
            },
            queryClient,
            nativeClient: queryClient);

        var result = await source.QueryAllAsync(new SourceQuery { Where = "1=1", Limit = 100 });

        Assert.NotNull(capturedRequest);
        Assert.Equal("svc", capturedRequest.Source.ServiceId);
        Assert.Equal(0, capturedRequest.Source.LayerId);
        Assert.Equal("1=1", capturedRequest.Filter);
        Assert.Equal(100, capturedRequest.Limit);
        Assert.Equal(2, result.Features.Count);
        Assert.Equal(2, result.NumberMatched);
        Assert.Equal(2, result.NumberReturned);
    }

    [Fact]
    public async Task HonuaSource_QueryAllAsync_RespectsSourceQueryLimit()
    {
        var queryClient = new FakeQueryClient(
            "grpc",
            _ =>
            [
                new FeatureQueryResult
                {
                    ProviderName = "grpc",
                    Features =
                    [
                        new FeatureRecord { Id = "1" },
                        new FeatureRecord { Id = "2" }
                    ],
                    NumberMatched = 3,
                    NumberReturned = 2,
                    HasMoreResults = true
                },
                new FeatureQueryResult
                {
                    ProviderName = "grpc",
                    Features = [new FeatureRecord { Id = "3" }],
                    NumberMatched = 3,
                    NumberReturned = 1
                }
            ]);
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parks",
                Protocol = FeatureProtocolIds.Grpc,
                Locator = new SourceLocator { ServiceId = "svc", LayerId = 0 }
            },
            queryClient);

        var result = await source.QueryAllAsync(new SourceQuery { Limit = 1 });

        Assert.Equal(["1"], result.Features.Select(feature => feature.Id));
        Assert.Equal(3, result.NumberMatched);
        Assert.Equal(1, result.NumberReturned);
    }

    [Fact]
    public async Task HonuaSource_QueryAsync_MapsTimeAndStatisticsFacets()
    {
        FeatureQueryRequest? capturedRequest = null;
        var queryClient = new FakeQueryClient(
            "geoservices-featureserver",
            _ => throw new InvalidOperationException("Single-page query should not use paged streaming."),
            request =>
            {
                capturedRequest = request;
                return new FeatureQueryResult { ProviderName = "geoservices-featureserver" };
            });
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parcels",
                Protocol = FeatureProtocolIds.GeoServicesFeatureService,
                Locator = new SourceLocator { ServiceId = "svc", LayerId = 2 }
            },
            queryClient);
        var timeFilter = new FeatureTimeFilter
        {
            Start = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
            End = new DateTimeOffset(2024, 1, 31, 0, 0, 0, TimeSpan.Zero),
            Relation = FeatureTimeRelation.Within
        };
        var spatialGeometry = JsonSerializer.SerializeToElement(new { x = -118.0, y = 34.0 });

        await source.QueryAsync(new SourceQuery
        {
            TimeFilter = timeFilter,
            OutStatistics =
            [
                new FeatureQueryStatistic
                {
                    OnField = "OBJECTID",
                    StatisticType = FeatureStatisticType.Count,
                    OutField = "COUNT_OBJECTID"
                }
            ],
            GroupBy = ["STATE"],
            Having = "COUNT_OBJECTID > 10",
            SpatialFilter = new FeatureSpatialFilter
            {
                Geometry = spatialGeometry,
                GeometryType = FeatureSpatialGeometryType.Point,
                Crs = "EPSG:4326",
                Relationship = FeatureSpatialRelationship.Within
            }
        });

        Assert.NotNull(capturedRequest);
        Assert.Equal(timeFilter, capturedRequest.TimeFilter);
        Assert.Single(capturedRequest.OutStatistics!);
        Assert.Equal("OBJECTID", capturedRequest.OutStatistics![0].OnField);
        Assert.Equal(FeatureStatisticType.Count, capturedRequest.OutStatistics[0].StatisticType);
        Assert.Equal("COUNT_OBJECTID", capturedRequest.OutStatistics[0].OutField);
        Assert.Equal(["STATE"], capturedRequest.GroupBy);
        Assert.Equal("COUNT_OBJECTID > 10", capturedRequest.Having);
        Assert.NotNull(capturedRequest.SpatialFilter);
        Assert.Equal(FeatureSpatialGeometryType.Point, capturedRequest.SpatialFilter.GeometryType);
        Assert.Equal("EPSG:4326", capturedRequest.SpatialFilter.Crs);
        Assert.Equal(FeatureSpatialRelationship.Within, capturedRequest.SpatialFilter.Relationship);
        Assert.Equal(-118.0, capturedRequest.SpatialFilter.Geometry.GetProperty("x").GetDouble());
    }

    [Fact]
    public async Task HonuaSource_QueryObjectIdsAsync_UsesFeatureIdsAndPrimaryKeyFallback()
    {
        var queryClient = new FakeQueryClient(
            "wfs",
            _ =>
            [
                new FeatureQueryResult
                {
                    ProviderName = "wfs",
                    Features =
                    [
                        new FeatureRecord { Id = "parcels.1" },
                        new FeatureRecord
                        {
                            Attributes = new Dictionary<string, JsonElement>
                            {
                                ["parcel_id"] = JsonSerializer.SerializeToElement("APN-002")
                            }
                        }
                    ],
                    NumberReturned = 2
                }
            ]);
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parcels",
                Protocol = FeatureProtocolIds.Wfs,
                Locator = new SourceLocator { TypeName = "parcels" },
                Schema = new SourceSchema { PrimaryKey = "parcel_id" }
            },
            queryClient);

        var ids = await source.QueryObjectIdsAsync();

        Assert.Equal(["parcels.1", "APN-002"], ids);
    }

    [Fact]
    public async Task HonuaSource_QueryObjectIdsAsync_UsesIdsOnlyResultWhenAvailable()
    {
        FeatureQueryRequest? capturedRequest = null;
        var queryClient = new FakeQueryClient(
            "grpc",
            _ => throw new InvalidOperationException("IDs-only object-id queries should not use paged feature streaming."),
            request =>
            {
                capturedRequest = request;
                return new FeatureQueryResult
                {
                    ProviderName = "grpc",
                    ObjectIds = [10, 20, 10],
                    NumberReturned = 0
                };
            });
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parcels",
                Protocol = FeatureProtocolIds.Grpc,
                Locator = new SourceLocator { ServiceId = "svc", LayerId = 0 }
            },
            queryClient);

        var ids = await source.QueryObjectIdsAsync();

        Assert.NotNull(capturedRequest);
        Assert.True(capturedRequest.ReturnIdsOnly);
        Assert.Equal(["10", "20"], ids);
    }

    [Fact]
    public void FeatureQueryBase_IdsAndObjectIdsShareBackingFieldAndFlowThroughSourceQuery()
    {
        var canonical = new SourceQuery
        {
            Where = "1=1",
            Ids = [101, 202],
        };
        var legacy = new SourceQuery
        {
            Where = "1=1",
            ObjectIds = [101, 202],
        };

        Assert.Equal([101L, 202L], canonical.Ids);
        Assert.Equal([101L, 202L], canonical.ObjectIds);
        Assert.Equal([101L, 202L], legacy.Ids);

        var mapped = canonical.ToFeatureQueryRequest(new FeatureSource { ServiceId = "parcels", LayerId = 0 });
        Assert.Equal([101L, 202L], mapped.Ids);
        Assert.Equal([101L, 202L], mapped.ObjectIds);
    }

    [Fact]
    public async Task HonuaSource_QueryObjectIdsAsync_ZeroLimitReturnsEmpty()
    {
        var queryClient = new FakeQueryClient(
            "wfs",
            _ =>
            [
                new FeatureQueryResult
                {
                    ProviderName = "wfs",
                    Features = [new FeatureRecord { Id = "parcels.1" }],
                    NumberReturned = 1
                }
            ]);
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parcels",
                Protocol = FeatureProtocolIds.Wfs,
                Locator = new SourceLocator { TypeName = "parcels" }
            },
            queryClient);

        var ids = await source.QueryObjectIdsAsync(new SourceQuery { Limit = 0 });

        Assert.Empty(ids);
    }

    [Fact]
    public async Task HonuaSource_QueryObjectIdsAsync_DoesNotRequireQueryCapability()
    {
        FeatureQueryRequest? capturedRequest = null;
        var queryClient = new FakeQueryClient(
            "wfs",
            request =>
            {
                capturedRequest = request;
                return
                [
                    new FeatureQueryResult
                    {
                        ProviderName = "wfs",
                        Features =
                        [
                            new FeatureRecord { Id = "parcels.1" },
                            new FeatureRecord { Id = "parcels.1" },
                            new FeatureRecord { Id = "parcels.2" }
                        ],
                        NumberReturned = 3
                    }
                ];
            });
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "ids-only",
                Protocol = FeatureProtocolIds.Wfs,
                Locator = new SourceLocator { TypeName = "parcels" },
                Capabilities = [FeatureCapabilities.QueryObjectIds]
            },
            queryClient);

        var ids = await source.QueryObjectIdsAsync(new SourceQuery { Limit = 10 });

        Assert.DoesNotContain(FeatureCapabilities.Query, source.Capabilities);
        Assert.Contains(FeatureCapabilities.QueryObjectIds, source.Capabilities);
        Assert.NotNull(capturedRequest);
        Assert.False(capturedRequest.IncludeGeometry);
        Assert.Equal(10, capturedRequest.Limit);
        Assert.Equal(["parcels.1", "parcels.2"], ids);
    }

    [Fact]
    public async Task HonuaSource_ApplyEditsAsync_RejectsUnsupportedEditCapability()
    {
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parcels",
                Protocol = FeatureProtocolIds.Wfs,
                Locator = new SourceLocator { TypeName = "parcels" }
            },
            new FakeQueryClient("wfs", _ => []),
            new FakeEditClient("wfs", new FeatureEditCapabilities
            {
                NativeSurface = "WFS-T Transaction",
                UnsupportedReason = "WFS-T is not implemented."
            }));

        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => source.ApplyEditsAsync(new FeatureEditRequest
            {
                Adds = [new FeatureEditFeature()]
            }));

        Assert.DoesNotContain(FeatureCapabilities.ApplyEdits, source.Capabilities);
        Assert.Contains("applyEdits", ex.Message);
    }

    [Fact]
    public async Task HonuaSource_ApplyEditsAsync_RejectsMismatchedEditClient()
    {
        var editClient = new FakeEditClient(
            "geoservices-featureserver",
            new FeatureEditCapabilities
            {
                SupportsAdds = true,
                SupportsUpdates = true,
                SupportsDeletes = true
            });
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parks",
                Protocol = FeatureProtocolIds.Grpc,
                Locator = new SourceLocator { ServiceId = "parks", LayerId = 0 }
            },
            new FakeQueryClient("grpc", _ => []),
            editClient);

        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => source.ApplyEditsAsync(new FeatureEditRequest
            {
                DeleteObjectIds = [1]
            }));

        Assert.DoesNotContain(FeatureCapabilities.ApplyEdits, source.Capabilities);
        Assert.Contains("applyEdits", ex.Message);
        Assert.Equal(0, editClient.ApplyCalls);
    }

    private sealed class FakeQueryClient(
        string providerName,
        Func<FeatureQueryRequest, IReadOnlyList<FeatureQueryResult>> queryPages,
        Func<FeatureQueryRequest, FeatureQueryResult>? query = null) : IHonuaFeatureQueryClient
    {
        public string ProviderName { get; } = providerName;

        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(query?.Invoke(request) ?? queryPages(request).FirstOrDefault() ?? new FeatureQueryResult { ProviderName = ProviderName });

        public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
            FeatureQueryRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var page in queryPages(request))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return page;
                await Task.Yield();
            }
        }
    }

    private sealed class FakeEditClient(
        string providerName,
        FeatureEditCapabilities capabilities) : IHonuaFeatureEditClient
    {
        public string ProviderName { get; } = providerName;

        public FeatureEditCapabilities EditCapabilities { get; } = capabilities;

        public int ApplyCalls { get; private set; }

        public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
        {
            ApplyCalls++;
            return Task.FromResult(new FeatureEditResponse { ProviderName = ProviderName });
        }
    }

    private sealed class FakeDescriptorClient(
        string providerName,
        SourceDescriptor descriptor) : IHonuaFeatureDescriptorClient
    {
        public string ProviderName { get; } = providerName;

        public Task<SourceDescriptor> GetDescriptorAsync(SourceDescriptor sourceDescriptor, CancellationToken cancellationToken = default)
            => Task.FromResult(descriptor);
    }
}
