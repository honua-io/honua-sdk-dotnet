// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Reflection;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Admin.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Admin.Tests;

public sealed class ClientOptionsTests
{
    [Fact]
    public void DefaultTimeout_IsOneHundredSeconds()
    {
        var options = new HonuaAdminClientOptions();

        Assert.Equal(TimeSpan.FromSeconds(100), options.Timeout);
    }

    [Fact]
    public void AddHonuaAdmin_LeavesTheTimeoutToTheRequestPipeline()
    {
        var timeout = TimeSpan.FromSeconds(42);
        var services = new ServiceCollection();
        services.AddHonuaAdmin(options =>
        {
            options.BaseAddress = new Uri("https://localhost:5001");
            options.EnableRetry = false;
            options.Timeout = timeout;
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaAdminClient>();

        Assert.Equal(Timeout.InfiniteTimeSpan, GetHttpClient(client, "_http").Timeout);
        Assert.IsAssignableFrom<IHonuaAdminExportClient>(client);
        Assert.IsAssignableFrom<IHonuaAdminImportClient>(client);
        Assert.IsAssignableFrom<IHonuaAdminApiKeysClient>(client);
    }

    [Fact]
    public void AddHonuaGeocoding_LeavesTheTimeoutToTheRequestPipeline()
    {
        var timeout = TimeSpan.FromSeconds(37);
        var services = new ServiceCollection();
        services.AddHonuaGeocoding(options =>
        {
            options.BaseAddress = new Uri("https://localhost:5001");
            options.EnableRetry = false;
            options.Timeout = timeout;
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaGeocodingClient>();

        Assert.Equal(Timeout.InfiniteTimeSpan, GetHttpClient(client, "_http").Timeout);
    }

    [Fact]
    public void AddHonuaGeocoding_RegistersDetailedBatchClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaGeocoding(options =>
        {
            options.BaseAddress = new Uri("https://localhost:5001");
            options.EnableRetry = false;
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaBatchGeocodingClient>();

        Assert.IsType<HonuaGeocodingClient>(client);
    }

    [Fact]
    public void AddHonuaCatalog_LeavesTheTimeoutToTheRequestPipeline()
    {
        var timeout = TimeSpan.FromSeconds(39);
        var services = new ServiceCollection();
        services.AddHonuaCatalog(options =>
        {
            options.BaseAddress = new Uri("https://localhost:5001");
            options.EnableRetry = false;
            options.Timeout = timeout;
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaCatalogClient>();

        Assert.Equal(Timeout.InfiniteTimeSpan, GetHttpClient(client, "_http").Timeout);
    }

    [Fact]
    public void AddHonuaAdmin_InvalidTimeout_Throws()
    {
        var services = new ServiceCollection();

        var ex = Assert.Throws<Honua.Sdk.Abstractions.HonuaConfigurationException>(() =>
            services.AddHonuaAdmin(options => { options.BaseAddress = new Uri("https://localhost:5001"); options.Timeout = TimeSpan.FromMilliseconds(10); }));

        Assert.Contains("timeout", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AddHonuaAdmin_UsesPrimaryHttpMessageHandlerFactory()
    {
        var handled = false;
        var services = new ServiceCollection();
        services.AddHonuaAdmin(options =>
        {
            options.BaseAddress = new Uri("https://localhost:5001");
            options.EnableRetry = false;
            options.PrimaryHttpMessageHandlerFactory = () => new DelegateHandler(_ =>
            {
                handled = true;
                return Task.FromResult(TestHelpers.CreateJsonResponse(TestHelpers.EmptyServicePage()));
            });
        });

        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaAdminClient>();

        await client.ListServicesAsync();

        Assert.True(handled);
    }

    [Fact]
    public async Task AddHonuaAdminThenSiblingRegistrations_EachClientUsesOwnSnapshotConsistently()
    {
        string? catalogApiKey = null;
        string? geocodingApiKey = null;
        var services = new ServiceCollection();
        services.AddHonuaAdmin(o => { o.BaseAddress = new Uri("https://admin.honua.example"); o.ApiKey = "admin-key"; o.EnableRetry = true; });
        services.AddHonuaCatalog(o => ConfigureSiblingOptions(o, new SiblingRegistration("https://catalog.honua.example", "catalog-key", 15, key => catalogApiKey = key, () => TestHelpers.CreateJsonResponse(TestHelpers.EmptyServicePage()))));
        services.AddHonuaGeocoding(o => ConfigureSiblingOptions(o, new SiblingRegistration("https://geocoding.honua.example", "geocoding-key", 22, key => geocodingApiKey = key, () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"candidates":[]}""", Encoding.UTF8, "application/json") })));

        await using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IHonuaAdminClient>());
        var catalog = provider.GetRequiredService<IHonuaCatalogClient>();
        var geocoding = provider.GetRequiredService<IHonuaGeocodingClient>();

        Assert.Equal(new Uri("https://catalog.honua.example"), GetHttpClient(catalog, "_http").BaseAddress);
        Assert.Equal(new Uri("https://geocoding.honua.example"), GetHttpClient(geocoding, "_http").BaseAddress);

        await catalog.ListServicesAsync();
        await geocoding.ForwardGeocodeAsync("123 Main St");
        Assert.Equal("catalog-key", catalogApiKey);
        Assert.Equal("geocoding-key", geocodingApiKey);
    }

    [Fact]
    public async Task SiblingRegistrations_EachClientUsesItsOwnTimeout()
    {
        var services = new ServiceCollection();
        services.AddHonuaCatalog(options => ConfigureSilentServer(options, 60));
        services.AddHonuaGeocoding(options => ConfigureSilentServer(options, 90));
        await using var provider = services.BuildServiceProvider();

        var catalog = await Assert.ThrowsAnyAsync<HonuaHttpException>(() =>
            provider.GetRequiredService<IHonuaCatalogClient>().ListServicesAsync());
        var geocoding = await Assert.ThrowsAnyAsync<HonuaHttpException>(() =>
            provider.GetRequiredService<IHonuaGeocodingClient>().ForwardGeocodeAsync("123 Main St"));

        Assert.Contains("Timeout (60 ms)", catalog.Message, StringComparison.Ordinal);
        Assert.Contains("Timeout (90 ms)", geocoding.Message, StringComparison.Ordinal);
    }

    private static void ConfigureSilentServer(HonuaAdminClientOptions options, int timeoutMilliseconds)
    {
        options.BaseAddress = new Uri("https://honua.example");
        options.EnableRetry = false;
        options.Timeout = TimeSpan.FromMilliseconds(timeoutMilliseconds);
        options.PrimaryHttpMessageHandlerFactory = () => new SilentHandler();
    }

    private sealed class SilentHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed record SiblingRegistration(
        string BaseUrl,
        string ApiKey,
        int TimeoutSeconds,
        Action<string?> OnApiKey,
        Func<HttpResponseMessage> ResponseFactory);

    private static void ConfigureSiblingOptions(HonuaAdminClientOptions options, SiblingRegistration cfg)
    {
        options.BaseAddress = new Uri(cfg.BaseUrl);
        options.ApiKey = cfg.ApiKey;
        options.EnableRetry = false;
        options.Timeout = TimeSpan.FromSeconds(cfg.TimeoutSeconds);
        options.PrimaryHttpMessageHandlerFactory = () => new DelegateHandler(req =>
        {
            cfg.OnApiKey(req.Headers.TryGetValues("X-API-Key", out var values) ? values.FirstOrDefault() : null);
            return Task.FromResult(cfg.ResponseFactory());
        });
    }

    private static HttpClient GetHttpClient(object client, string fieldName)
    {
        var field = client.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);

        var value = field!.GetValue(client);
        return Assert.IsType<HttpClient>(value);
    }

    private sealed class DelegateHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _responder;

        public DelegateHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder)
            => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => _responder(request);
    }
}
