// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Admin.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Admin.Tests;

public sealed class HonuaGeocodingDataPlaneDiTests
{
    [Fact]
    public async Task AddHonuaGeocodingClient_ConfiguresCustomLocatorAndResolvesWithoutAdminOptions()
    {
        string? capturedPath = null;
        string? capturedApiKey = null;

        var services = new ServiceCollection();
        services.AddHonuaGeocodingClient(new Uri("https://geo.honua.test"), options =>
        {
            options.ApiKey = "geo-secret";
            options.LocatorName = "ParcelsLocator";
            options.EnableRetry = false;
            options.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(req =>
            {
                capturedPath = req.RequestUri!.AbsolutePath;
                capturedApiKey = req.Headers.TryGetValues("X-API-Key", out var vals) ? vals.FirstOrDefault() : null;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"candidates":[{"address":"123 Main St","location":{"x":-122.4,"y":37.8},"score":99}]}""",
                        Encoding.UTF8,
                        "application/json"),
                });
            });
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaGeocodingClient>();
        var batchClient = provider.GetRequiredService<IHonuaBatchGeocodingClient>();

        Assert.NotNull(batchClient);
        var results = await client.ForwardGeocodeAsync("123 Main St");

        Assert.Single(results);
        Assert.Equal("123 Main St", results[0].Address);
        Assert.Equal("/rest/services/ParcelsLocator/GeocodeServer/findAddressCandidates", capturedPath);
        Assert.Equal("geo-secret", capturedApiKey);
    }

    [Fact]
    public void AddHonuaGeocodingClient_BindsConfigurationSectionAndValidatesLocatorName()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Geocoding:BaseAddress"] = "https://geo.honua.test",
                ["Geocoding:LocatorName"] = "CustomWorld",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddHonuaGeocodingClient(config.GetSection("Geocoding"));
        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IHonuaGeocodingClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaGeocodingClient(o =>
        {
            o.BaseAddress = new Uri("https://geo.honua.test");
            o.LocatorName = "   ";
        }));
    }
}
