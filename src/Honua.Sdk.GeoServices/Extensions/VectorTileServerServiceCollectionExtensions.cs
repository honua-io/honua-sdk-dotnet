// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices.VectorTileServer;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Extensions;

/// <summary>Dependency injection registration extensions for the Honua VectorTileServer client.</summary>
public static class VectorTileServerServiceCollectionExtensions
{
    private const string HttpClientName = "Honua.Sdk.GeoServices.VectorTileServer";

    /// <summary>Registers <see cref="IHonuaVectorTileServerClient"/> and <see cref="HonuaVectorTileServerClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaVectorTileServer(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
        => GeoServicesNamedClientRegistration.Register<HonuaVectorTileServerClient, IHonuaVectorTileServerClient>(
            services,
            configure,
            new GeoServicesClientRegistration<HonuaVectorTileServerClient>(
                HttpClientName,
                static httpClient => new HonuaVectorTileServerClient(httpClient)));
}
