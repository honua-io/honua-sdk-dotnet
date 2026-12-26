// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.OgcFeatures.SensorThings.Extensions;

/// <summary>Dependency injection registration extensions for the Honua SensorThings API v1.1 client.</summary>
public static class SensorThingsServiceCollectionExtensions
{
    private static readonly OgcRestClientSpec<HonuaSensorThingsClientOptions> Spec = new(
        "ogc-sensorthings",
        HonuaSensorThingsClientOptions.Validate,
        HonuaSensorThingsClientOptions.ValidateBaseAddress);

    /// <summary>Registers <see cref="IHonuaSensorThingsClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaSensorThings(
        this IServiceCollection services,
        Action<HonuaSensorThingsClientOptions> configure)
        => OgcRestRegistrationHelper.RegisterTypedClient<IHonuaSensorThingsClient, HonuaSensorThingsClient, HonuaSensorThingsClientOptions>(
            services,
            configure,
            Spec);
}
