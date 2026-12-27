// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Admin.Geocoding;
using Xunit;

namespace Honua.Sdk.Admin.Tests;

public sealed class GeocodingFiniteCoordAdversarialTests
{
    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity, 0)]
    public async Task ReverseGeocodeAsync_RejectsNonFiniteCoordinates(double latitude, double longitude)
    {
        using var http = new HttpClient(new UnusedHandler()) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaGeocodingClient(http);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.ReverseGeocodeAsync(latitude, longitude));
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.PositiveInfinity)]
    public async Task ForwardGeocodeAsync_RejectsNonFiniteLocationPoint(double x, double y)
    {
        using var http = new HttpClient(new UnusedHandler()) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaGeocodingClient(http);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.ForwardGeocodeAsync(
                "1 Main St",
                new ForwardGeocodeOptions { Location = new GeocodePoint(x, y) }));
    }

    [Theory]
    [InlineData(double.NaN, 0, 1, 1)]
    [InlineData(0, 0, 1, double.PositiveInfinity)]
    public async Task ForwardGeocodeAsync_RejectsNonFiniteSearchExtent(double xmin, double ymin, double xmax, double ymax)
    {
        using var http = new HttpClient(new UnusedHandler()) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaGeocodingClient(http);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.ForwardGeocodeAsync(
                "1 Main St",
                new ForwardGeocodeOptions { SearchExtent = new GeocodeExtent(xmin, ymin, xmax, ymax) }));
    }

    private sealed class UnusedHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
    }
}
