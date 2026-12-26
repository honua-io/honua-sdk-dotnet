// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.OgcFeatures.Edr.Extensions;

/// <summary>Dependency injection registration extensions for the Honua OGC API - EDR client.</summary>
public static class EdrServiceCollectionExtensions
{
    private static readonly OgcRestClientSpec<HonuaEdrClientOptions> Spec = new(
        "ogc-edr",
        HonuaEdrClientOptions.Validate,
        HonuaEdrClientOptions.ValidateBaseAddress);

    /// <summary>Registers <see cref="IHonuaEdrClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaEdr(
        this IServiceCollection services,
        Action<HonuaEdrClientOptions> configure)
        => OgcRestRegistrationHelper.RegisterTypedClient<IHonuaEdrClient, HonuaEdrClient, HonuaEdrClientOptions>(
            services,
            configure,
            Spec);
}
