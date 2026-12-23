// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;
using Honua.Sdk.Testing;

namespace Honua.Sdk.Admin.Tests;

public sealed class AdminCatalogListTests
{
    [Fact]
    public async Task ListServicesPageAsync_ReadsOnePageWithoutRequestingTheRest()
    {
        var calls = 0;
        var client = TestHelpers.CreateClient(req =>
        {
            calls++;
            var query = req.RequestUri!.Query;
            Assert.Contains("page=2", query, StringComparison.Ordinal);
            Assert.Contains("pageSize=25", query, StringComparison.Ordinal);
            Assert.Contains("q=parks", query, StringComparison.Ordinal);
            Assert.Contains("folderId=root", query, StringComparison.Ordinal);
            return Task.FromResult(TestHelpers.CreateJsonResponse(new
            {
                items = Enumerable.Range(0, 25).Select(index => new
                {
                    serviceName = index == 0 ? "parks" : $"parks-{index}",
                    description = "Parks",
                    layerCount = 40,
                    enabledProtocols = new[] { "FeatureServer" }
                }).ToArray(),
                page = 2,
                pageSize = 25,
                total = 2000,
                layerTotal = 40
            }));
        });

        var page = await client.ListServicesPageAsync(new ServiceListQuery
        {
            Page = 2,
            PageSize = 25,
            NameQuery = " parks ",
            FolderId = "root"
        });

        Assert.Equal(1, calls);
        Assert.Equal(2, page.Page);
        Assert.Equal(25, page.PageSize);
        Assert.Equal(2000, page.Total);
        Assert.Equal(40, page.LayerTotal);
        Assert.Equal(25, page.Items.Count);
        Assert.Equal("parks", page.Items[0].ServiceName);
    }

    [Fact]
    public async Task ListServicesAsync_WalksPagesUntilTheTotalIsRead()
    {
        var calls = 0;
        var client = TestHelpers.CreateClient(req =>
        {
            calls++;
            var pageNumber = req.RequestUri!.Query.Contains("page=2", StringComparison.Ordinal) ? 2 : 1;
            var count = pageNumber == 1 ? 100 : 1;
            return Task.FromResult(TestHelpers.CreateJsonResponse(new
            {
                items = Enumerable.Range(0, count).Select(index => new
                {
                    serviceName = $"svc-{pageNumber}-{index}",
                    layerCount = 1,
                    enabledProtocols = Array.Empty<string>()
                }).ToArray(),
                page = pageNumber,
                pageSize = 100,
                total = 101,
                layerTotal = 101
            }));
        });

        var services = await client.ListServicesAsync();

        Assert.Equal(2, calls);
        Assert.Equal(101, services.Count);
        Assert.Equal("svc-1-0", services[0].ServiceName);
        Assert.Equal("svc-2-0", services[100].ServiceName);
    }

    [Fact]
    public async Task ListLayersPageAsync_SendsTheServiceAndNameQuery()
    {
        const string connectionId = "11111111-1111-1111-1111-111111111111";
        var calls = 0;
        var client = TestHelpers.CreateClient(req =>
        {
            calls++;
            var query = req.RequestUri!.Query;
            Assert.Contains("page=1", query, StringComparison.Ordinal);
            Assert.Contains("pageSize=10", query, StringComparison.Ordinal);
            Assert.Contains("q=roads", query, StringComparison.Ordinal);
            Assert.Contains("serviceName=transport", query, StringComparison.Ordinal);
            return Task.FromResult(TestHelpers.CreateJsonResponse(new
            {
                items = Enumerable.Range(0, 10).Select(index => new
                {
                    layerId = index == 0 ? 7 : index,
                    layerName = index == 0 ? "roads" : $"roads-{index}",
                    serviceName = "transport"
                }).ToArray(),
                page = 1,
                pageSize = 10,
                total = 40
            }));
        });

        var page = await client.ListLayersPageAsync(connectionId, new LayerListQuery
        {
            Page = 1,
            PageSize = 10,
            NameQuery = "roads",
            ServiceName = "transport"
        });

        Assert.Equal(1, calls);
        Assert.Equal(1, page.Page);
        Assert.Equal(10, page.PageSize);
        Assert.Equal(40, page.Total);
        Assert.Equal(10, page.Items.Count);
        Assert.Equal(7, page.Items[0].LayerId);
    }

    [Fact]
    public async Task ListServicesPageAsync_RejectsAPageSizeAboveTheCapBeforeHttp()
    {
        var calls = 0;
        var client = TestHelpers.CreateClient(_ =>
        {
            calls++;
            return Task.FromResult(TestHelpers.CreateJsonResponse(TestHelpers.EmptyServicePage()));
        });

        var error = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.ListServicesPageAsync(new ServiceListQuery { PageSize = 101 }));

        Assert.Equal("pageSize", error.ParamName);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task ListServicesAsync_FullPageHoldsTheTotal_StopsWithoutReadingAnotherPage()
    {
        var calls = 0;
        var client = TestHelpers.CreateClient(_ =>
        {
            calls++;
            return Task.FromResult(ServicePage(count: 100, total: 100));
        });

        var services = await client.ListServicesAsync();

        Assert.Equal(1, calls);
        Assert.Equal(100, services.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public Task ListServicesAsync_PagesEndBeforeTheTotal_Throws(int returned)
        => ExpectedFailure.WaitingOnAsync("NET-051 (tracked by #781)", "No exception was thrown", async () =>
        {
            var calls = 0;
            var client = TestHelpers.CreateClient(_ => Task.FromResult(ServicePage(++calls == 1 ? returned : 0, total: 50)));

            await Assert.ThrowsAnyAsync<Exception>(() => client.ListServicesAsync());
        });

    private static HttpResponseMessage ServicePage(int count, int total)
        => TestHelpers.CreateJsonResponse(new
        {
            items = Enumerable.Range(0, count).Select(index => new
            {
                serviceName = $"svc-{index}",
                layerCount = 1,
                enabledProtocols = Array.Empty<string>()
            }).ToArray(),
            page = 1,
            pageSize = 100,
            total,
            layerTotal = count
        });

    [Fact]
    public async Task ListLayersAsync_ReadsTheNextPageAndKeepsTheServiceName()
    {
        const string connectionId = "11111111-1111-1111-1111-111111111111";
        var calls = 0;
        var client = TestHelpers.CreateClient(req =>
        {
            calls++;
            var query = req.RequestUri!.Query;
            Assert.Contains("serviceName=roads", query, StringComparison.Ordinal);
            Assert.Contains(calls == 1 ? "page=1" : "page=2", query, StringComparison.Ordinal);
            var count = calls == 1 ? 100 : 1;
            return Task.FromResult(TestHelpers.CreateJsonResponse(new
            {
                items = Enumerable.Range(0, count).Select(index => new
                {
                    layerId = index + 1,
                    layerName = $"layer-{calls}-{index}",
                    serviceName = "roads"
                }).ToArray(),
                page = calls,
                pageSize = 100,
                total = 101
            }));
        });

        var layers = await client.ListLayersAsync(connectionId, serviceName: "roads");

        Assert.Equal(2, calls);
        Assert.Equal(101, layers.Count);
        Assert.Equal("layer-2-0", layers[100].LayerName);
    }

    [Fact]
    public async Task ListServicesAsync_ThrowsWhenServerDoesNotAdvancePage()
    {
        var calls = 0;
        var client = TestHelpers.CreateClient(_ =>
        {
            calls++;
            return Task.FromResult(TestHelpers.CreateJsonResponse(new
            {
                items = Enumerable.Range(0, 100).Select(index => new
                {
                    serviceName = $"svc-{index}",
                    layerCount = 1,
                    enabledProtocols = Array.Empty<string>()
                }).ToArray(),
                page = 0,
                pageSize = 100,
                total = 500,
                layerTotal = 500
            }));
        });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.ListServicesAsync());

        Assert.Equal(1, calls);
        Assert.Contains("did not advance", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AdminCatalogWalker_ThrowsWhenMaxPageLimitExceeded()
    {
        var calls = 0;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AdminCatalogWalker.ReadAllAsync(
                (page, _) =>
                {
                    calls++;
                    return Task.FromResult(new AdminCatalogWalker.Slice<int>([page], page, PageSize: 1, Total: 100));
                },
                CancellationToken.None,
                maxPages: 3));

        Assert.Equal(3, calls);
        Assert.Contains("safety limit", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
