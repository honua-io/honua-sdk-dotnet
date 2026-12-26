// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Coverages.Wcs.Parsing;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class WcsAdversarialAuditTests
{
    [Fact]
    public void ParseCapabilities_CornerBoxWithNaN_DoesNotShiftThirdCoordinateIntoMinY()
    {
        const string xml = """
            <wcs:Capabilities xmlns:wcs="http://www.opengis.net/wcs/2.0"
                              xmlns:ows="http://www.opengis.net/ows/2.0"
                              version="2.0.1">
              <wcs:Contents>
                <wcs:CoverageSummary>
                  <wcs:CoverageId>dem</wcs:CoverageId>
                  <ows:WGS84BoundingBox>
                    <ows:LowerCorner>10 NaN 20</ows:LowerCorner>
                    <ows:UpperCorner>30 40</ows:UpperCorner>
                  </ows:WGS84BoundingBox>
                </wcs:CoverageSummary>
              </wcs:Contents>
            </wcs:Capabilities>
            """;

        var caps = WcsXmlParser.ParseCapabilities(xml);
        var summary = Assert.Single(caps.Coverages);

        Assert.Null(summary.Wgs84BoundingBox);
    }
}
