// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class ResultCrsTests
{
    [Theory]
    [InlineData("""{"wkid":26904}""", "EPSG:26904")]
    [InlineData("""{"wkid":102100,"latestWkid":3857}""", "EPSG:3857")]
    [InlineData("""{"wkid":102100}""", "EPSG:3857")]
    [InlineData("""{"wkt":"LOCAL_CS[\"site\"]"}""", "LOCAL_CS[\"site\"]")]
    [InlineData("null", null)]
    public async Task Query_StatesTheCrsThatTheServerReturned(string spatialReference, string? crs)
    {
        var client = TestHelpers.CreatePagedFeatureServerClient(
            $$$"""{"objectIdFieldName":"id","spatialReference":{{{spatialReference}}},"features":[{"attributes":{"id":1}}]}""");
        var request = new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            OutputCrs = "EPSG:4326",
        };

        Assert.Equal(crs, (await client.QueryAsync(request)).Crs);
        Assert.Equal(crs, (await client.QueryPagesAsync(request).SingleAsync()).Crs);

        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parks",
                Protocol = FeatureProtocolIds.GeoServicesFeatureService,
                Locator = new SourceLocator { ServiceId = "svc", LayerId = 0 },
            },
            client);
        Assert.Equal(crs, (await source.QueryAllAsync()).Crs);
    }
}
