// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Extensions;
using Honua.Sdk.GeoServices.FeatureServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class HonuaModuleRegistryTests
{
    private static readonly Uri TestBaseAddress = new("https://localhost:5001");

    [Fact]
    public void All_MatchesEveryPublicUseFlagOneToOne()
    {
        var optionFlags = typeof(HonuaSdkOptions)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(bool) && p.Name.StartsWith("Use", StringComparison.Ordinal))
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        var descriptorFlags = HonuaModuleRegistry.All
            .Select(m => m.FlagName)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(optionFlags, descriptorFlags);
        Assert.Equal(descriptorFlags.Length, descriptorFlags.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void EnableFacadeDefaults_EnablesEveryModuleExceptGeoprocessingProfile()
    {
        var options = new HonuaSdkOptions();
        options.EnableFacadeDefaults();

        foreach (var module in HonuaModuleRegistry.All)
        {
            var expected = module.FlagName != nameof(HonuaSdkOptions.UseGeoprocessingProfile);
            Assert.Equal(expected, module.IsEnabled(options));
        }
    }

    [Fact]
    public void BindFlags_RoundTripsEveryDescriptorFlag()
    {
        var values = new Dictionary<string, string?>();
        var defaults = new HonuaSdkOptions();

        foreach (var module in HonuaModuleRegistry.All)
        {
            values[$"Honua:{module.FlagName}"] = (!module.IsEnabled(defaults)).ToString();
        }

        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var bound = new HonuaSdkOptions();
        HonuaModuleRegistry.BindFlags(config.GetSection("Honua"), bound);

        foreach (var module in HonuaModuleRegistry.All)
        {
            Assert.Equal(!module.IsEnabled(defaults), module.IsEnabled(bound));
        }
    }

    [Fact]
    public void AddHonua_WithAllModulesDisabled_ListsEveryFlagInExceptionMessage()
    {
        var services = new ServiceCollection();

        var ex = Assert.Throws<HonuaConfigurationException>(() =>
            services.AddHonua(o =>
            {
                o.BaseAddress = TestBaseAddress;
                foreach (var module in HonuaModuleRegistry.All)
                {
                    module.SetEnabled(o, false);
                }
            }));

        foreach (var module in HonuaModuleRegistry.All)
        {
            Assert.Contains(module.FlagName, ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AddHonua_WithGeoServicesAndGeoprocessingProfile_RegistersFeatureServerOnce()
    {
        var services = new ServiceCollection();

        services.AddHonua(o =>
        {
            o.BaseAddress = TestBaseAddress;
            o.EnableRetry = false;
            foreach (var module in HonuaModuleRegistry.All)
            {
                module.SetEnabled(o, false);
            }

            o.UseGeoServices = true;
            o.UseGeoprocessingProfile = true;
        });

        var featureServerDescriptors = services.Count(d => d.ServiceType == typeof(IHonuaFeatureServerClient));
        var gatewayDescriptors = services.Count(d => d.ServiceType == typeof(IHonuaFeatureGateway));

        Assert.Equal(1, featureServerDescriptors);
        Assert.Equal(1, gatewayDescriptors);
    }
}
