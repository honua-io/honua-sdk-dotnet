// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class SourceAddressTests
{
    private const string Layer = "rest/services/parks/FeatureServer/0";
    private const string Collection = "ogc/features/collections/parks";

    [Theory]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "https://other.test/gis/" + Layer)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "https://honua.test/" + Layer)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "https://honua.test/gis/other/" + Layer)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "https://honua.test@other.test/gis/" + Layer)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "http://honua.test/gis/" + Layer)]
    [InlineData(FeatureProtocolIds.OgcFeatures, "https://other.test/gis/" + Collection)]
    [InlineData(FeatureProtocolIds.OgcFeatures, "https://honua.test/" + Collection)]
    [InlineData(FeatureProtocolIds.OgcFeatures, "//other.test/gis/" + Collection)]
    [InlineData(FeatureProtocolIds.OgcFeatures, " //other.test/gis/" + Collection)]
    [InlineData(FeatureProtocolIds.Wfs, "https://other.test/gis/wfs")]
    [InlineData(FeatureProtocolIds.Wfs, "https://honua.test/gis/wfs-archive")]
    [InlineData(FeatureProtocolIds.Wfs, "https://honua.test/gis/wfs/other")]
    [InlineData(FeatureProtocolIds.Grpc, "https://other.test/gis")]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "other.test/gis/" + Layer)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "other.test:8080/gis/" + Layer)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "ftp://other.test/gis/" + Layer)]
    [InlineData(FeatureProtocolIds.OgcFeatures, "other.test/gis/" + Collection)]
    [InlineData(FeatureProtocolIds.OgcFeatures, "\\\\other.test\\gis\\" + Collection)]
    public void FromDescriptor_AddressOfAnotherServer_Throws(string protocol, string address)
    {
        using var provider = CreateProvider();

        var error = Assert.Throws<HonuaConfigurationException>(() => Open(provider, protocol, address));

        Assert.Contains("https://honua.test/gis", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "https://honua.test/gis/" + Layer)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "https://HONUA.test:443/gis/" + Layer)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, "/" + Layer)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, null)]
    [InlineData(FeatureProtocolIds.OgcFeatures, "https://honua.test/gis/" + Collection)]
    [InlineData(FeatureProtocolIds.OgcFeatures, "//honua.test/gis/" + Collection)]
    [InlineData(FeatureProtocolIds.Wfs, "https://honua.test/gis/wfs?SERVICE=WFS")]
    [InlineData(FeatureProtocolIds.Grpc, "https://honua.test/gis/" + Layer)]
    [InlineData(FeatureProtocolIds.Grpc, "https://honua.test/gis")]
    public void FromDescriptor_AddressOfTheConfiguredServer_Opens(string protocol, string? address)
    {
        using var provider = CreateProvider();

        Assert.Equal(address, Open(provider, protocol, address).Descriptor.Locator.Url);
    }

    private static IHonuaSource Open(IServiceProvider provider, string protocol, string? address)
        => provider.GetRequiredService<IHonuaSourceFactory>().FromDescriptor(new SourceDescriptor
        {
            Id = "parks",
            Protocol = protocol,
            Locator = new SourceLocator
            {
                Url = address,
                ServiceId = "parks",
                LayerId = 0,
                CollectionId = "parks",
                TypeName = "honua:parks",
            },
        });

    private static ServiceProvider CreateProvider()
        => new ServiceCollection()
            .AddHonua(options =>
            {
                options.BaseAddress = new Uri("https://honua.test/gis");
                options.UseGeoServices = true;
                options.UseWfs = true;
            })
            .BuildServiceProvider();
}
