// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices.VersionManagement;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Extensions;

/// <summary>Dependency injection registration extensions for the Honua VersionManagementServer client.</summary>
public static class VersionManagementServiceCollectionExtensions
{
    private const string HttpClientName = "Honua.Sdk.GeoServices.VersionManagement";

    /// <summary>Registers <see cref="IHonuaVersionManagementClient"/> and <see cref="HonuaVersionManagementClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaVersionManagement(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
        => GeoServicesNamedClientRegistration.Register<HonuaVersionManagementClient, IHonuaVersionManagementClient>(
            services,
            configure,
            new GeoServicesClientRegistration<HonuaVersionManagementClient>(
                HttpClientName,
                static httpClient => new HonuaVersionManagementClient(httpClient)));
}
