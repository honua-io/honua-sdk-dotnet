// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.OgcFeatures.OData.Extensions;

/// <summary>Dependency injection registration extensions for the Honua OData v4 client.</summary>
public static class ODataServiceCollectionExtensions
{
    private static readonly OgcRestClientSpec<HonuaODataClientOptions> Spec = new(
        "odata",
        HonuaODataClientOptions.Validate,
        HonuaODataClientOptions.ValidateBaseAddress);

    /// <summary>Registers <see cref="IHonuaODataClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaOData(
        this IServiceCollection services,
        Action<HonuaODataClientOptions> configure)
        => OgcRestRegistrationHelper.RegisterTypedClient<IHonuaODataClient, HonuaODataClient, HonuaODataClientOptions>(
            services,
            configure,
            Spec);
}
