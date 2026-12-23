// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using System.Text;
using Honua.Sdk.OgcFeatures.Maps;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.OgcFeatures.Tests;

public sealed class ResilienceSemanticsConformanceTests
{
    [Fact]
    public void RetryCount_SynchronizesWithEnableRetryAndMaxRetryAttempts()
    {
        var options = new HonuaODataClientOptions();
        Assert.True(options.EnableRetry);
        Assert.Equal(3, options.MaxRetryAttempts);
        Assert.Equal(2, options.RetryCount);

        options.RetryCount = 0;
        Assert.False(options.EnableRetry);
        Assert.Equal(0, options.RetryCount);

        options.RetryCount = 3;
        Assert.True(options.EnableRetry);
        Assert.Equal(4, options.MaxRetryAttempts);
        Assert.Equal(3, options.RetryCount);

        options.MaxRetryAttempts = 5;
        Assert.Equal(4, options.RetryCount);

        options.EnableRetry = false;
        Assert.Equal(0, options.RetryCount);

        Assert.Throws<ArgumentOutOfRangeException>(() => options.RetryCount = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => options.RetryCount = 5);
    }

    [Fact]
    public async Task RetryCountZero_DisablesRetriesCompletely()
    {
        var attempts = 0;
        var services = new ServiceCollection();
        services.AddHonuaOgcMaps(new Uri("https://honua.test"), o =>
        {
            o.RetryCount = 0;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(_ =>
            {
                Interlocked.Increment(ref attempts);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("unavailable", Encoding.UTF8, "text/plain"),
                });
            });
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaOgcMapsClient>();

        await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetConformanceAsync());
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task RetryCountOne_SendsInitialPlusOneRetryOn503AndRespectsHonuaRetryableFalse()
    {
        var retryableAttempts = 0;
        var services = new ServiceCollection();
        services.AddHonuaOgcMaps(new Uri("https://honua.test"), o =>
        {
            o.RetryCount = 1;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(_ =>
            {
                var attempt = Interlocked.Increment(ref retryableAttempts);
                if (attempt == 1)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"conformsTo":[]}""", Encoding.UTF8, "application/json"),
                });
            });
        });

        using var provider = services.BuildServiceProvider();
        var conformance = await provider.GetRequiredService<IHonuaOgcMapsClient>().GetConformanceAsync();
        Assert.Empty(conformance.ConformsTo);
        Assert.Equal(2, retryableAttempts);

        var suppressedAttempts = 0;
        var suppressedServices = new ServiceCollection();
        suppressedServices.AddHonuaOgcMaps(new Uri("https://honua.test"), o =>
        {
            o.RetryCount = 2;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(_ =>
            {
                Interlocked.Increment(ref suppressedAttempts);
                return Task.FromResult(CreateNonRetryableResponse());
            });
        });

        using var suppressedProvider = suppressedServices.BuildServiceProvider();
        await Assert.ThrowsAsync<HonuaHttpException>(() =>
            suppressedProvider.GetRequiredService<IHonuaOgcMapsClient>().GetConformanceAsync());
        Assert.Equal(1, suppressedAttempts);
    }

    [Fact]
    public async Task UnsafePostWrite_IsNotRetriedByDefaultResiliencePipeline()
    {
        var attempts = 0;
        var services = new ServiceCollection();
        services.AddHonuaOData(new Uri("https://honua.test"), o =>
        {
            o.RetryCount = 2;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(_ =>
            {
                Interlocked.Increment(ref attempts);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            });
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaODataClient>();
        using var doc = System.Text.Json.JsonDocument.Parse("""{"name":"test"}""");

        await Assert.ThrowsAsync<HonuaODataException>(() =>
            client.CreateEntityAsync("Features", new ODataEntityWriteRequest { Payload = doc.RootElement }));
        Assert.Equal(1, attempts);
    }

    [Fact]
    public void ConfigurationBinding_ReadsRetryCountZero()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OData:BaseAddress"] = "https://honua.test",
                ["OData:RetryCount"] = "0",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddHonuaOData(config.GetSection("OData"));
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<HonuaODataClientOptions>>().Value;

        Assert.False(options.EnableRetry);
        Assert.Equal(0, options.RetryCount);
    }

    private static HttpResponseMessage CreateNonRetryableResponse()
    {
        var resp = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        resp.Headers.TryAddWithoutValidation("Honua-Retryable", "false");
        return resp;
    }
}
