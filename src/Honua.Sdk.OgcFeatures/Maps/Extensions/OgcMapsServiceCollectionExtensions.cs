// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.OgcFeatures.Maps.Extensions;

/// <summary>Dependency injection registration extensions for the Honua OGC API Maps client.</summary>
public static class OgcMapsServiceCollectionExtensions
{
    private static readonly OgcRestClientSpec<HonuaOgcMapsClientOptions> Spec = new(
        "ogc-maps",
        HonuaOgcMapsClientOptions.Validate,
        HonuaOgcMapsClientOptions.ValidateBaseAddress);

    /// <summary>Registers <see cref="IHonuaOgcMapsClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaOgcMaps(
        this IServiceCollection services,
        Action<HonuaOgcMapsClientOptions> configure)
        => OgcRestRegistrationHelper.RegisterTypedClient<IHonuaOgcMapsClient, HonuaOgcMapsClient, HonuaOgcMapsClientOptions>(
            services,
            configure,
            Spec);
}
