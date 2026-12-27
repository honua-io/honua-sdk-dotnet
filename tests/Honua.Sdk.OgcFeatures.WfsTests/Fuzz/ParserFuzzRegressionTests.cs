// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Wfs.Parsing;
using Xunit;

namespace Honua.Sdk.OgcFeatures.WfsTests.Fuzz;

public sealed class ParserFuzzRegressionTests
{
    [Fact]
    public void WfsCapabilitiesParser_NonFiniteCorners_AreIgnored()
    {
        const string xml = """
            <wfs:WFS_Capabilities version="2.0.0" xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:ows="http://www.opengis.net/ows/1.1">
              <wfs:FeatureTypeList>
                <wfs:FeatureType>
                  <wfs:Name>a</wfs:Name>
                  <ows:WGS84BoundingBox>
                    <ows:LowerCorner>1e9999 NaN</ows:LowerCorner>
                    <ows:UpperCorner>Infinity -1</ows:UpperCorner>
                  </ows:WGS84BoundingBox>
                </wfs:FeatureType>
              </wfs:FeatureTypeList>
            </wfs:WFS_Capabilities>
            """;
        var featureType = WfsCapabilitiesParser.Parse(xml).FeatureTypes[0];
        Assert.Null(featureType.LowerCorner);
        Assert.Null(featureType.UpperCorner);
    }

    [Fact]
    public void WfsTransactionResponseParser_UpdatedPlusReplacedOverflow_Saturates()
    {
        const string xml = """
            <wfs:TransactionResponse xmlns:wfs="http://www.opengis.net/wfs/2.0">
              <wfs:TransactionSummary>
                <wfs:totalUpdated>2147483647</wfs:totalUpdated>
                <wfs:totalReplaced>1</wfs:totalReplaced>
              </wfs:TransactionSummary>
            </wfs:TransactionResponse>
            """;
        var response = WfsTransactionResponseParser.Parse(xml);
        Assert.Equal(int.MaxValue, response.ReportedUpdatedOrReplaced);
    }
}
