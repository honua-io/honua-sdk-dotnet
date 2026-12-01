// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.AI.Extensions;

/// <summary>Dependency injection registration extensions for <see cref="IHonuaMcpClient"/>.</summary>
public static class McpServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IHonuaMcpClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaMcpClient(
        this IServiceCollection services,
        Action<HonuaMcpClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, HonuaMcpClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaMcpClientOptions>(services, nameof(IHonuaMcpClient));
        var httpBuilder = services.AddHttpClient<HonuaMcpClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaMcpClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaMcpClientOptions>(
            sp.GetRequiredService<IOptions<HonuaMcpClientOptions>>().Value,
            "mcp",
            HonuaMcpClientOptions.ValidateBaseAddress));

        services.AddTransient<IHonuaMcpClient>(sp => sp.GetRequiredService<HonuaMcpClient>());
        httpBuilder.ConfigureHonuaRestHttpClient<HonuaMcpClientOptions>(snapshot);
        return services;
    }
}
