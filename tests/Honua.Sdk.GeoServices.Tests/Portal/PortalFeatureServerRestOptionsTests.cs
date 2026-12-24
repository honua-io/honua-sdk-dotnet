// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Tests.Portal;

public sealed class PortalFeatureServerRestOptionsTests
{
    [Fact]
    public void PrimaryHttpMessageHandlerFactory_SetterWiresCustomHandlerAndValidatesRedirectSafety()
    {
        var inner = new HonuaPortalClientOptions();
        var options = new ServiceCollectionExtensions.PortalFeatureServerRestOptions(inner);

        var customCalls = 0;
        options.PrimaryHttpMessageHandlerFactory = () =>
        {
            customCalls++;
            return new MockHttpHandler(_ => throw new InvalidOperationException("No HTTP call expected."));
        };

        using var handler = options.PrimaryHttpMessageHandlerFactory!();
        Assert.Equal(1, customCalls);
        Assert.IsType<MockHttpHandler>(handler);

        options.PrimaryHttpMessageHandlerFactory = () => new HttpClientHandler { AllowAutoRedirect = true };
        Assert.Throws<HonuaConfigurationException>(() => options.PrimaryHttpMessageHandlerFactory!());

        options.PrimaryHttpMessageHandlerFactory = null;
        using var defaultHandler = options.PrimaryHttpMessageHandlerFactory!();
        Assert.NotNull(defaultHandler);
    }

    [Fact]
    public async Task AddHonuaPortal_PostConfigurePrimaryHandlerFactory_IsWiredToPortalFeatureServerClient()
    {
        var customInvoked = false;
        var services = new ServiceCollection();
        services.AddHonuaPortal(options =>
        {
            options.BaseAddress = new Uri("https://portal.example");
            options.EnableRetry = false;
        });
        services.PostConfigure<HonuaPortalClientOptions>(options =>
        {
            options.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(_ =>
            {
                customInvoked = true;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            });
        });

        using var provider = services.BuildServiceProvider();
        var handlerFactory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
        using var handler = handlerFactory.CreateHandler(ServiceCollectionExtensions.PortalFeatureServerPrimaryHttpClientName);
        using var client = new HttpClient(handler, disposeHandler: false);
        using var response = await client.GetAsync(new Uri("https://portal.example/rest/services/Test/FeatureServer"));

        Assert.True(customInvoked);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
