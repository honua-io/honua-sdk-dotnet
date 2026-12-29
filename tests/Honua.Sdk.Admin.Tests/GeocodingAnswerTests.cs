// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Geocoding;
using static Honua.Sdk.Admin.Tests.HonuaGeocodingClientTests;

namespace Honua.Sdk.Admin.Tests;

public sealed class GeocodingAnswerTests
{
    [Fact]
    public async Task ReverseGeocode_PlaceWithoutAnAddress_ReturnsNull()
    {
        var client = CreateGeocodingClient(request => Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("/reverseGeocode", StringComparison.Ordinal)
            ? NotFoundReply()
            : CreateGeoJsonResponse("""{"currentVersion":11.1}""")));

        Assert.Null(await client.ReverseGeocodeAsync(0, 0));
    }

    [Fact]
    public async Task ReverseGeocode_MissingLocator_IsThrown()
    {
        var client = CreateGeocodingClient(_ => Task.FromResult(NotFoundReply()));

        var exception = await Assert.ThrowsAsync<HonuaAdminApiException>(() => client.ReverseGeocodeAsync(0, 0));

        Assert.Equal(HonuaFailureKind.NotFound, exception.FailureKind);
    }

    private static HttpResponseMessage NotFoundReply() => new(HttpStatusCode.NotFound)
    {
        Content = new StringContent("""{"error":{"code":404,"message":"Not found"}}""", System.Text.Encoding.UTF8, "application/json"),
    };

    [Fact]
    public async Task BatchGeocode_ResultsNumberedByTheSentId_BelongToTheirAddress()
    {
        var results = await BatchOf(["first", "second"], BatchLocation(2, 20), BatchLocation(1, 10));

        Assert.Equal([("first", 10d), ("second", 20d)], results.Select(result => (result.InputAddress, result.Result!.Latitude)));
    }

    [Fact]
    public async Task BatchGeocode_EveryResultNumberedFromZero_BelongsToItsAddress()
    {
        var results = await BatchOf(["first", "second"], BatchLocation(1, 20), BatchLocation(0, 10));

        Assert.Equal([(1, "first", 10d), (2, "second", 20d)], results.Select(result => (result.InputId, result.InputAddress, result.Result!.Latitude)));
    }

    [Fact]
    public async Task BatchGeocode_SomeResultsNumberedFromZero_AreRejected()
    {
        var exception = await Assert.ThrowsAsync<HonuaAdminApiException>(
            () => BatchOf(["first", "second", "third"], BatchLocation(0, 10), BatchLocation(1, 20)));

        Assert.Equal(HonuaFailureKind.InvalidResponse, exception.FailureKind);
        Assert.Contains("record 0", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchGeocode_ResultWithoutAnIdNextToRecordZero_IsRejected()
    {
        var exception = await Assert.ThrowsAsync<HonuaAdminApiException>(
            () => BatchOf(["first", "second"], """{"address":"a","location":{"x":1,"y":10},"score":99,"attributes":{}}""", BatchLocation(0, 20)));

        Assert.Contains("record 0", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"ResultID":3}""", "record 3")]
    [InlineData("""{"ResultID":"x"}""", "not a number")]
    [InlineData("""{"ResultID":1,"SingleLine":"second"}""", "another address")]
    public async Task BatchGeocode_ResultOfAnotherRecord_IsRejected(string attributes, string reason)
    {
        var location = $$"""{"address":"a","location":{"x":1,"y":2},"score":99,"attributes":{{attributes}}}""";

        var exception = await Assert.ThrowsAsync<HonuaAdminApiException>(() => BatchOf(["first", "second"], location));

        Assert.Contains(reason, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchGeocode_TwoResultsForOneRecord_AreRejected()
        => await Assert.ThrowsAsync<HonuaAdminApiException>(() => BatchOf(["first", "second"], BatchLocation(1, 10), BatchLocation(1, 20)));

    private static string BatchLocation(int resultId, double latitude) =>
        $$$"""{"address":"a","location":{"x":1,"y":{{{latitude}}}},"score":99,"attributes":{"ResultID":{{{resultId}}}}}""";

    private static Task<IReadOnlyList<BatchGeocodeResult>> BatchOf(string[] addresses, params string[] locations) =>
        CreateGeocodingClient(_ => Task.FromResult(CreateGeoJsonResponse($$"""{"locations":[{{string.Join(',', locations)}}]}""")))
            .BatchGeocodeDetailedAsync(addresses);

    [Theory]
    [InlineData("USA")]
    [InlineData("U1")]
    [InlineData("")]
    public async Task CountryCodeTheServerCannotRead_IsRefusedBeforeTheRequest(string code)
    {
        var client = CreateGeocodingClient(_ => throw new InvalidOperationException("A request was sent."));

        await Assert.ThrowsAsync<ArgumentException>(() => client.ForwardGeocodeAsync("a", new ForwardGeocodeOptions { CountryCodes = [code] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SuggestAsync("a", new SuggestOptions { CountryCodes = [code] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.BatchGeocodeDetailedAsync(["a"], new BatchGeocodeOptions { CountryCodes = [null!, code] }));
    }
}
