// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Extensions;
using Honua.Sdk.Coverages.Internal;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Coverages.Wcs.Parsing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class CoveragesRegistrationAndUtilitiesTests
{
    private static readonly Uri TestBaseUri = new("https://honua.test");

    [Fact]
    public async Task AddHonuaCoverages_RegistersClientAndAttachesApiKey()
    {
        var handler = new RecordingHttpMessageHandler(_ =>
            RecordingHttpMessageHandler.JsonResponse("""{"title":"Coverages","links":[]}"""));

        var services = new ServiceCollection();
        services.AddHonuaCoverages(o =>
        {
            o.BaseAddress = TestBaseUri;
            o.ApiKey = "secret-key";
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => handler;
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaOgcCoveragesClient>();
        var raster = provider.GetRequiredService<IHonuaRasterDataClient>();

        Assert.IsType<HonuaOgcCoveragesClient>(raster);
        var landing = await client.GetLandingPageAsync();
        Assert.Equal("Coverages", landing.Title);
        Assert.Equal("secret-key", handler.Requests[0].Headers.GetValues("X-API-Key").Single());
    }

    [Fact]
    public async Task AddHonuaWcs_RegistersClientAndAttachesBearerToken()
    {
        var handler = new RecordingHttpMessageHandler(_ =>
            RecordingHttpMessageHandler.XmlResponse("""<wcs:Capabilities version="2.0.1" xmlns:wcs="http://www.opengis.net/wcs/2.0" />"""));

        var services = new ServiceCollection();
        services.AddHonuaWcs(o =>
        {
            o.BaseAddress = TestBaseUri;
            o.DefaultServiceId = "dem";
            o.BearerToken = "jwt-token";
            o.EnableRetry = true;
            o.MaxRetryAttempts = 3;
            o.Timeout = TimeSpan.FromSeconds(30);
            o.PrimaryHttpMessageHandlerFactory = () => handler;
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaWcsClient>();
        var raster = provider.GetRequiredService<IHonuaRasterDataClient>();

        Assert.IsType<HonuaWcsClient>(raster);
        var caps = await client.GetCapabilitiesAsync();
        Assert.Equal("2.0.1", caps.Version);
        Assert.Equal("Bearer", handler.Requests[0].Headers.Authorization?.Scheme);
        Assert.Equal("jwt-token", handler.Requests[0].Headers.Authorization?.Parameter);
    }

    [Fact]
    public void RegistrationValidation_RejectsMissingBaseAddressAndInvalidTimeout()
    {
        var services = new ServiceCollection();

        Assert.Throws<HonuaConfigurationException>(() => services.AddHonuaCoverages(_ => { }));
        Assert.Throws<HonuaConfigurationException>(() => services.AddHonuaWcs(_ => { }));

        Assert.Throws<HonuaConfigurationException>(() => services.AddHonuaCoverages(o =>
        {
            o.BaseAddress = TestBaseUri;
            o.Timeout = TimeSpan.FromMilliseconds(1);
        }));

        Assert.Throws<HonuaConfigurationException>(() => services.AddHonuaWcs(o =>
        {
            o.BaseAddress = TestBaseUri;
            o.Timeout = TimeSpan.FromHours(25);
        }));

        Assert.Throws<ArgumentOutOfRangeException>(() => new HonuaCoveragesClientOptions { MaxRetryAttempts = 1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new HonuaWcsClientOptions { MaxRetryAttempts = 6 });
    }

    [Fact]
    public void ExceptionConstructors_PreserveStatusCodeMessageAndInnerException()
    {
        var inner = new InvalidOperationException("inner");

        var covDefault = new HonuaHttpException();
        var covMsg = new HonuaHttpException("msg");
        var covInner = new HonuaHttpException("msg", inner);
        Assert.Null(covDefault.StatusCode);
        Assert.Equal("msg", covMsg.Message);
        Assert.Same(inner, covInner.InnerException);

        var budgetDefault = new HonuaRasterBudgetException();
        var budgetMsg = new HonuaRasterBudgetException("too large");
        var budgetInner = new HonuaRasterBudgetException("too large", inner);
        Assert.Null(budgetDefault.StatusCode);
        Assert.Equal("too large", budgetMsg.Message);
        Assert.Same(inner, budgetInner.InnerException);

        var wcsDefault = new HonuaOwsException();
        var wcsMsg = new HonuaOwsException("wcs err");
        var wcsInner = new HonuaOwsException("wcs err", inner);
        Assert.Null(wcsDefault.StatusCode);
        Assert.Equal("wcs err", wcsMsg.Message);
        Assert.Same(inner, wcsInner.InnerException);
    }

    [Theory]
    [InlineData("8BUI", RasterPixelType.UnsignedByte)]
    [InlineData("8BSI", RasterPixelType.SignedByte)]
    [InlineData("16BUI", RasterPixelType.UnsignedShort)]
    [InlineData("16BSI", RasterPixelType.SignedShort)]
    [InlineData("32BUI", RasterPixelType.UnsignedInteger)]
    [InlineData("32BSI", RasterPixelType.SignedInteger)]
    [InlineData("32BF", RasterPixelType.SinglePrecision)]
    [InlineData("FLOAT64", RasterPixelType.DoublePrecision)]
    [InlineData("C64", RasterPixelType.ComplexSinglePrecision)]
    [InlineData("C128", RasterPixelType.ComplexDoublePrecision)]
    [InlineData("UNKNOWN_FMT", RasterPixelType.Unknown)]
    [InlineData(null, RasterPixelType.Unknown)]
    public void ParsePixelType_MapsKnownPixelTypeStrings(string? raw, RasterPixelType expected)
    {
        Assert.Equal(expected, CoverageQueryHelpers.ParsePixelType(raw));
    }

    [Fact]
    public void FormatBandNames_EnforcesOneBasedIndexesAndRejectsZeroOrNegative()
    {
        Assert.Equal(["band_1", "band_3"], CoverageQueryHelpers.FormatBandNames([1, 3], "band_"));
        Assert.Equal(["band2"], CoverageQueryHelpers.FormatBandNames([2], "band"));
        Assert.Throws<ArgumentOutOfRangeException>(() => CoverageQueryHelpers.FormatBandNames([0], "band_"));
        Assert.Throws<ArgumentOutOfRangeException>(() => CoverageQueryHelpers.FormatBandNames([-1], "band_"));
    }

    [Fact]
    public void WcsAnswersWithADocumentType_AreRefused()
    {
        Assert.Null(WcsXmlParser.TryParseExceptionReport(
            """<!DOCTYPE ServiceExceptionReport []><ServiceExceptionReport><ServiceException code="X">x</ServiceException></ServiceExceptionReport>"""));
        var failure = Assert.Throws<HonuaOwsException>(() => WcsXmlParser.ParseCapabilities("""<!DOCTYPE Capabilities []><Capabilities version="2.0.1"/>"""));
        Assert.IsType<System.Xml.XmlException>(failure.InnerException);
    }
}
