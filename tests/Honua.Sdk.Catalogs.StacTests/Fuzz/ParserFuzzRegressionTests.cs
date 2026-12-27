// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Catalogs.Stac;
using Xunit;

namespace Honua.Sdk.Catalogs.StacTests.Fuzz;

public sealed class ParserFuzzRegressionTests
{
    [Theory]
    [InlineData("[{}]")]
    [InlineData("""[{"field":123}]""")]
    [InlineData("""[{"field":"id","direction":123}]""")]
    [InlineData("[null]")]
    [InlineData("123")]
    [InlineData("{}")]
    public void MalformedSortBy_ThrowsJsonException(string json)
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new StacSortByConverter());
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<string>(json, options));
    }

    [Fact]
    public void ValidSortBy_RoundTripsCleanly()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new StacSortByConverter());
        var parsed = JsonSerializer.Deserialize<string>("""[{"field":"datetime","direction":"desc"},{"field":"id","direction":"asc"}]""", options);
        Assert.Equal("-datetime,id", parsed);
    }
}
