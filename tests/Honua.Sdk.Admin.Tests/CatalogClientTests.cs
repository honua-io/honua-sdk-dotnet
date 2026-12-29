// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Tests.Fixtures;

namespace Honua.Sdk.Admin.Tests;

public sealed class CatalogClientTests
{
    private static HonuaCatalogClient CreateCatalogClient(
        Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
    {
        var mockHandler = new MockHttpHandler(handler);
        var httpClient = new HttpClient(mockHandler)
        {
            BaseAddress = new Uri("http://localhost:5000")
        };
        return new HonuaCatalogClient(httpClient);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("park")]
    public async Task DefaultSearchAndLayerReads_UseCanonicalRoutes(string? query)
    {
        var requests = new List<string>();
        var client = CreateCatalogClient(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            requests.Add(path);
            return Task.FromResult(CatalogRoute(req.RequestUri!) switch
            {
                "/api/v1/admin/services/" => TestHelpers.CreateJsonResponse(ServicePage(new
                {
                    serviceName = "parks",
                    description = "Park service",
                    layerCount = 1,
                    enabledProtocols = new[] { "FeatureServer" }
                })),
                "/rest/services/parks/FeatureServer?f=json" => TestHelpers.CreateRawJsonResponse(new
                {
                    capabilities = "Query",
                    layers = new[] { new { id = 0, name = "Parks" } }
                }),
                "/rest/services/parks/FeatureServer/0?f=json" => TestHelpers.CreateRawJsonResponse(new
                {
                    id = 0,
                    name = "Parks",
                    geometryType = "esriGeometryPoint",
                    capabilities = "Query"
                }),
                _ => TestHelpers.CreateErrorResponse(HttpStatusCode.NotFound, "route not served")
            });
        });

        var search = await client.SearchAsync(new CatalogQueryOptions { Query = query });
        var layerSearch = await client.SearchAsync(new CatalogQueryOptions
        {
            Kinds = [CatalogItemKind.Layer],
            ServiceTypes = ["FeatureServer"],
            Limit = 10
        });
        var layers = await client.ListLayersAsync(new CatalogQueryOptions { Query = query });
        var layer = await client.GetLayerAsync("parks", 0);
        Assert.Equal(2, search.TotalCount);
        Assert.Single(layerSearch.Items);
        Assert.Single(layers);
        Assert.NotNull(layer);
        Assert.Equal("parks/0", layer.Id);
        Assert.DoesNotContain(requests, path => path.Contains("metadata", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task DefaultSearch_PropagatesServiceFailures(HttpStatusCode status)
    {
        var client = CreateCatalogClient(_ => Task.FromResult(TestHelpers.CreateErrorResponse(status, "server failure")));
        var error = await Assert.ThrowsAsync<HonuaAdminApiException>(() => client.SearchAsync());
        Assert.Equal(status, error.StatusCode);
    }

    [Fact]
    public async Task ServiceListAndLookup_UseCanonicalServiceEndpointWithoutLegacyMetadataRoutes()
    {
        var requests = new List<string>();
        var client = CreateCatalogClient(req =>
        {
            var pathAndQuery = req.RequestUri!.PathAndQuery;
            requests.Add(pathAndQuery);
            return Task.FromResult(CatalogRoute(req.RequestUri!) switch
            {
                "/api/v1/admin/services/" => TestHelpers.CreateJsonResponse(ServicePage(new
                {
                    serviceName = "parks",
                    description = "Parks service",
                    layerCount = 1,
                    enabledProtocols = Array.Empty<string>()
                })),
                _ => TestHelpers.CreateErrorResponse(HttpStatusCode.NotFound, "not found")
            });
        });

        var services = await client.ListServicesAsync();
        var service = await client.GetServiceAsync("parks");

        Assert.Equal("parks", Assert.Single(services).Name);
        Assert.NotNull(service);
        Assert.Equal("parks", service.Name);
        Assert.Equal(2, requests.Count(path => path.StartsWith("/api/v1/admin/services/?", StringComparison.Ordinal)));
        Assert.Contains(requests, path => path.Contains("q=parks", StringComparison.Ordinal));
        Assert.DoesNotContain(requests, path => path.StartsWith("/api/v1/admin/metadata/resources", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SearchAsync_ReturnsServicesAndLayersWithTheirMetadata()
    {
        var requests = new Dictionary<string, int>(StringComparer.Ordinal);
        var client = CreateCatalogClient(req =>
        {
            var pathAndQuery = req.RequestUri!.PathAndQuery;
            requests[pathAndQuery] = requests.GetValueOrDefault(pathAndQuery) + 1;
            return CatalogRoute(req.RequestUri!) switch
            {
                "/api/v1/admin/services/" => Task.FromResult(TestHelpers.CreateJsonResponse(ServicePage(new
                {
                    serviceName = "parks",
                    description = "Parks service",
                    layerCount = 1,
                    enabledProtocols = new[] { "FeatureServer", "MapServer" }
                }))),
                "/rest/services/parks/FeatureServer?f=json" => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    serviceDescription = "Parks FeatureServer",
                    capabilities = "Query,Extract",
                    fullExtent = new
                    {
                        xmin = -158.3,
                        ymin = 21.2,
                        xmax = -157.6,
                        ymax = 21.8,
                        spatialReference = new { wkt = "PROJCS[\"Site grid\"]" }
                    },
                    layers = new[] { new { id = 0, name = "Parks" } }
                })),
                "/rest/services/parks/FeatureServer/0?f=json" => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    id = 0,
                    name = "Parks",
                    description = "Park points",
                    geometryType = "esriGeometryPoint",
                    capabilities = "Query,Create,Update",
                    hasAttachments = true,
                    supportsStatistics = true,
                    objectIdField = "OBJECTID",
                    extent = new
                    {
                        xmin = -158.1,
                        ymin = 21.3,
                        xmax = -157.7,
                        ymax = 21.6,
                        spatialReference = new { wkid = 4326, latestWkid = 4326 }
                    }
                })),
                _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
                {
                    Content = new StringContent("""{"message":"not found"}""")
                })
            };
        });

        var result = await client.SearchAsync(new CatalogQueryOptions
        {
            Kinds = [CatalogItemKind.Service, CatalogItemKind.Layer]
        });

        Assert.Equal(2, result.TotalCount);
        Assert.Null(result.NextOffset);

        var service = Assert.Single(result.Items, item => item.Kind == CatalogItemKind.Service);
        Assert.Equal("parks", service.Service!.Name);
        Assert.Contains("MapServer", service.ServiceTypes);
        Assert.Equal("PROJCS[\"Site grid\"]", service.Extent!.Crs);

        var layer = Assert.Single(result.Items, item => item.Kind == CatalogItemKind.Layer);
        Assert.Equal("Parks", layer.Layer!.Name);
        Assert.Equal("Point", layer.GeometryType);
        Assert.Contains("Attachments", layer.Capabilities);
        Assert.Equal("parks", layer.Layer.SourceDescriptor!.Locator.ServiceId);
        Assert.Equal(0, layer.Layer.SourceDescriptor!.Locator.LayerId);

        Assert.Equal(1, requests["/rest/services/parks/FeatureServer?f=json"]);
    }

    [Fact]
    public async Task SearchAsync_FiltersAndPaginatesCatalogItems()
    {
        var client = CreateCatalogClient(req =>
        {
            var pathAndQuery = req.RequestUri!.PathAndQuery;
            return CatalogRoute(req.RequestUri!) switch
            {
                "/api/v1/admin/services/" => Task.FromResult(TestHelpers.CreateJsonResponse(ServicePage(new
                {
                    serviceName = "parks",
                    description = "Parks service",
                    layerCount = 1,
                    enabledProtocols = new[] { "FeatureServer" }
                }))),
                "/rest/services/parks/FeatureServer?f=json" => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    capabilities = "Query",
                    layers = new[] { new { id = 0, name = "Parks" } }
                })),
                "/rest/services/parks/FeatureServer/0?f=json" => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    id = 0,
                    name = "Parks",
                    geometryType = "esriGeometryPoint",
                    capabilities = "Query",
                    hasAttachments = true
                })),
                _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
                {
                    Content = new StringContent("""{"message":"not found"}""")
                })
            };
        });

        var result = await client.SearchAsync(new CatalogQueryOptions
        {
            Kinds = [CatalogItemKind.Layer],
            Query = "park",
            ServiceTypes = ["FeatureServer"],
            GeometryTypes = ["Point"],
            Capabilities = ["Attachments"],
            Limit = 1
        });

        var item = Assert.Single(result.Items);
        Assert.Equal(CatalogItemKind.Layer, item.Kind);
        Assert.Equal(1, result.TotalCount);
        Assert.Null(result.NextOffset);
    }

    [Fact]
    public async Task SearchAsync_LayerOnlyLimitedQuerySkipsMissingLayerDetailsBeforePaging()
    {
        var requests = new Dictionary<string, int>(StringComparer.Ordinal);
        var client = CreateCatalogClient(req =>
        {
            var pathAndQuery = req.RequestUri!.PathAndQuery;
            requests[pathAndQuery] = requests.GetValueOrDefault(pathAndQuery) + 1;
            return CatalogRoute(req.RequestUri!) switch
            {
                "/api/v1/admin/services/" => Task.FromResult(TestHelpers.CreateJsonResponse(ServicePage(
                    new
                    {
                        serviceName = "alpha",
                        layerCount = 2,
                        enabledProtocols = new[] { "FeatureServer" }
                    },
                    new
                    {
                        serviceName = "beta",
                        layerCount = 2,
                        enabledProtocols = new[] { "FeatureServer" }
                    }))),
                "/rest/services/alpha/FeatureServer?f=json" => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    capabilities = "Query",
                    layers = new[] { new { id = 0, name = "Alpha zero" }, new { id = 1, name = "Alpha one" } }
                })),
                "/rest/services/beta/FeatureServer?f=json" => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    capabilities = "Query",
                    layers = new[] { new { id = 0, name = "Beta zero" }, new { id = 1, name = "Beta one" } }
                })),
                "/rest/services/alpha/FeatureServer/0?f=json" => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    id = 0,
                    name = "Alpha zero",
                    geometryType = "esriGeometryPoint",
                    capabilities = "Query"
                })),
                "/rest/services/beta/FeatureServer/0?f=json" => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    id = 0,
                    name = "Beta zero",
                    geometryType = "esriGeometryPoint",
                    capabilities = "Query"
                })),
                _ => Task.FromResult(TestHelpers.CreateRawJsonResponse(new { message = "not found" }, HttpStatusCode.NotFound))
            };
        });

        var result = await client.SearchAsync(new CatalogQueryOptions
        {
            Kinds = [CatalogItemKind.Layer],
            SortBy = CatalogSortBy.ServiceName,
            Limit = 2
        });

        Assert.Collection(
            result.Items,
            item =>
            {
                Assert.Equal("alpha", item.ServiceName);
                Assert.Equal(0, item.LayerId);
            },
            item =>
            {
                Assert.Equal("beta", item.ServiceName);
                Assert.Equal(0, item.LayerId);
            });
        Assert.Equal(2, result.TotalCount);
        Assert.Null(result.NextOffset);
        Assert.Equal(1, requests["/rest/services/alpha/FeatureServer?f=json"]);
        Assert.Equal(1, requests["/rest/services/beta/FeatureServer?f=json"]);
        Assert.Equal(1, requests["/rest/services/alpha/FeatureServer/0?f=json"]);
        Assert.Equal(1, requests["/rest/services/alpha/FeatureServer/1?f=json"]);
        Assert.Equal(1, requests["/rest/services/beta/FeatureServer/0?f=json"]);
        Assert.Equal(1, requests["/rest/services/beta/FeatureServer/1?f=json"]);
    }

    private static string CatalogRoute(Uri uri) =>
        uri.AbsolutePath == "/api/v1/admin/services/" ? uri.AbsolutePath : uri.PathAndQuery;

    private static object ServicePage(params object[] items) => new
    {
        items,
        page = 1,
        pageSize = 100,
        total = items.Length,
        layerTotal = 0
    };

    [Fact]
    public async Task GetLayerAsync_MissingLayerReportedWithHttp200_ReturnsNull()
    {
        var client = ClientForFeatureServerReply("/rest/services/parks/FeatureServer/9?f=json", GeoServicesError(404));

        Assert.Null(await client.GetLayerAsync("parks", 9));
    }

    [Theory]
    [InlineData(499, HonuaFailureKind.Authentication)]
    [InlineData(500, HonuaFailureKind.Server)]
    public async Task ErrorReportedWithHttp200_IsThrown(int code, HonuaFailureKind kind)
    {
        var layers = ClientForFeatureServerReply("/rest/services/parks/FeatureServer/0?f=json", GeoServicesError(code));
        var services = ClientForFeatureServerReply("/rest/services/parks/FeatureServer?f=json", GeoServicesError(code));

        Assert.Equal(kind, (await Assert.ThrowsAsync<HonuaAdminApiException>(() => layers.GetLayerAsync("parks", 0))).FailureKind);
        Assert.Equal(kind, (await Assert.ThrowsAsync<HonuaAdminApiException>(() => services.ListServicesAsync())).FailureKind);
    }

    [Fact]
    public async Task GetLayerAsync_ReplyWithoutALayerId_IsAnInvalidResponse()
    {
        var client = ClientForFeatureServerReply("/rest/services/parks/FeatureServer/0?f=json", new { name = "Trails" });

        var exception = await Assert.ThrowsAnyAsync<HonuaHttpException>(() => client.GetLayerAsync("parks", 0));

        Assert.Equal(HonuaFailureKind.InvalidResponse, exception.FailureKind);
    }

    private static object GeoServicesError(int code) => new { error = new { code, message = "The request failed.", details = Array.Empty<string>() } };

    private static HonuaCatalogClient ClientForFeatureServerReply(string path, object reply) => CreateCatalogClient(request =>
        Task.FromResult(request.RequestUri!.PathAndQuery switch
        {
            var sent when sent == path => TestHelpers.CreateRawJsonResponse(reply),
            "/rest/services/parks/FeatureServer?f=json" => TestHelpers.CreateRawJsonResponse(new { layers = new[] { new { id = 0, name = "Trails" } } }),
            _ => TestHelpers.CreateJsonResponse(ServicePage(new { serviceName = "parks", enabledProtocols = new[] { "FeatureServer" } })),
        }));
}
