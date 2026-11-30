// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Portal.Models;

namespace Honua.Sdk.GeoServices.Tests.Portal;

public sealed class PortalAddressTests
{
    [Theory]
    [InlineData("https://honua.example", "https://honua.example/", "https://honua.example/sharing/rest/")]
    [InlineData("https://honua.example/", "https://honua.example/", "https://honua.example/sharing/rest/")]
    [InlineData("https://honua.example/sharing/rest", "https://honua.example/", "https://honua.example/sharing/rest/")]
    [InlineData("https://honua.example/sharing/rest/", "https://honua.example/", "https://honua.example/sharing/rest/")]
    [InlineData("https://honua.example/SHARING/REST/", "https://honua.example/", "https://honua.example/sharing/rest/")]
    [InlineData("https://honua.example/gis", "https://honua.example/gis/", "https://honua.example/gis/sharing/rest/")]
    [InlineData("https://honua.example/gis/", "https://honua.example/gis/", "https://honua.example/gis/sharing/rest/")]
    [InlineData("https://honua.example/gis/sharing/rest", "https://honua.example/gis/", "https://honua.example/gis/sharing/rest/")]
    [InlineData("https://honua.example/gis/sharing/rest/", "https://honua.example/gis/", "https://honua.example/gis/sharing/rest/")]
    [InlineData("http://localhost:8080", "http://localhost:8080/", "http://localhost:8080/sharing/rest/")]
    [InlineData("http://127.0.0.1:5000/sharing/rest", "http://127.0.0.1:5000/", "http://127.0.0.1:5000/sharing/rest/")]
    public void Parse_NormalizesRootAndSharingRestUrls(string input, string expectedRoot, string expectedSharingRest)
    {
        var fromString = PortalAddress.Parse(input);
        var fromUri = PortalAddress.Parse(new Uri(input, UriKind.Absolute));

        Assert.Equal(new Uri(expectedRoot), fromString.RootAddress);
        Assert.Equal(new Uri(expectedSharingRest), fromString.SharingRestAddress);
        Assert.Equal(fromString, fromUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/sharing/rest")]
    [InlineData("ftp://honua.example")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://user:pass@honua.example")]
    [InlineData("https://honua.example?f=json")]
    [InlineData("https://honua.example/sharing/rest?f=json")]
    [InlineData("https://honua.example/sharing/rest#section")]
    [InlineData("https://honua.example/a/../sharing/rest")]
    [InlineData("https://honua.example/sharing/rest\r\n")]
    public void TryParse_RejectsInvalidPortalUrls(string input)
    {
        Assert.False(PortalAddress.TryParse(input, out var address));
        Assert.Null(address);
        Assert.Throws<ArgumentException>(() => PortalAddress.Parse(input));
    }

    [Fact]
    public void Parse_NullThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PortalAddress.Parse((string)null!));
        Assert.Throws<ArgumentNullException>(() => PortalAddress.Parse((Uri)null!));
        Assert.False(PortalAddress.TryParse((Uri?)null, out _));
        Assert.False(PortalAddress.TryParse(new Uri("/sharing/rest", UriKind.Relative), out _));
    }

    [Theory]
    [InlineData("https://honua.example/rest/services/portal_public/FeatureServer", "https://honua.example/", "rest/services", "portal_public", "https://honua.example/rest/services/portal_public/FeatureServer", null)]
    [InlineData("https://honua.example/rest/services/portal_public/FeatureServer/", "https://honua.example/", "rest/services", "portal_public", "https://honua.example/rest/services/portal_public/FeatureServer", null)]
    [InlineData("https://honua.example/rest/services/portal_public/FeatureServer/0", "https://honua.example/", "rest/services", "portal_public", "https://honua.example/rest/services/portal_public/FeatureServer", 0)]
    [InlineData("https://honua.example/gis/rest/services/Utilities/Water/FeatureServer/12", "https://honua.example/gis/", "rest/services", "Utilities/Water", "https://honua.example/gis/rest/services/Utilities/Water/FeatureServer", 12)]
    public void FeatureServiceResolution_ParsesAbsoluteUrls(
        string input,
        string expectedBase,
        string expectedServicesPath,
        string expectedServiceId,
        string expectedServiceAddress,
        int? expectedLayerId)
    {
        var resolution = PortalFeatureServiceResolution.Parse(input);
        var fromUri = PortalFeatureServiceResolution.Parse(new Uri(input, UriKind.Absolute));

        Assert.Equal(new Uri(expectedBase), resolution.BaseAddress);
        Assert.Equal(expectedServicesPath, resolution.ServicesPath);
        Assert.Equal(expectedServiceId, resolution.ServiceId);
        Assert.Equal(new Uri(expectedServiceAddress), resolution.ServiceUrl);
        Assert.Equal(expectedLayerId, resolution.LayerId);
        Assert.Equal(GeoServicesServiceType.FeatureServer, resolution.ServiceRoot.ServiceType);
        Assert.Equal(resolution, fromUri);
    }

    [Fact]
    public void FeatureServiceResolution_ResolvesRootRelativeUrlAgainstPortalRoot()
    {
        var portalRoot = new Uri("https://honua.example/");
        var resolution = PortalFeatureServiceResolution.Parse("/rest/services/portal_public/FeatureServer/3", portalRoot);

        Assert.Equal(new Uri("https://honua.example/"), resolution.BaseAddress);
        Assert.Equal("portal_public", resolution.ServiceId);
        Assert.Equal(3, resolution.LayerId);
        Assert.Equal(new Uri("https://honua.example/rest/services/portal_public/FeatureServer"), resolution.ServiceUrl);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/rest/services/portal_public/FeatureServer")]
    [InlineData("//evil.example/rest/services/portal_public/FeatureServer")]
    [InlineData("https://honua.example/rest/services/portal_public/MapServer")]
    [InlineData("https://honua.example/rest/services/portal_public/ImageServer")]
    [InlineData("https://honua.example/rest/services/portal_public/FeatureServer?token=abc")]
    [InlineData("https://honua.example/rest/services/portal_public/FeatureServer#layer")]
    [InlineData("https://user:pass@honua.example/rest/services/portal_public/FeatureServer")]
    [InlineData("https://honua.example/rest/services/../secret/FeatureServer")]
    [InlineData("ftp://honua.example/rest/services/portal_public/FeatureServer")]
    public void FeatureServiceResolution_RejectsInvalidUrls(string input)
    {
        Assert.False(PortalFeatureServiceResolution.TryParse(input, portalRootAddress: null, out var resolution));
        Assert.Null(resolution);
        Assert.Throws<ArgumentException>(() => PortalFeatureServiceResolution.Parse(input));
    }
}
