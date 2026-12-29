// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.OgcFeatures.Wms.Internal;
using Honua.Sdk.OgcFeatures.Wmts.Internal;
using Xunit;

namespace Honua.Sdk.OgcFeatures.Tests.Fuzz;

public sealed class ParserFuzzRegressionTests
{
    [Fact]
    public void WmsXmlParser_NonFiniteBbox_IsIgnored()
    {
        const string xml = """
            <WMS_Capabilities version="1.3.0">
              <Capability>
                <Layer>
                  <Name>bad</Name>
                  <EX_GeographicBoundingBox>
                    <westBoundLongitude>1e9999</westBoundLongitude>
                    <eastBoundLongitude>NaN</eastBoundLongitude>
                    <southBoundLatitude>-Infinity</southBoundLatitude>
                    <northBoundLatitude>5</northBoundLatitude>
                  </EX_GeographicBoundingBox>
                </Layer>
              </Capability>
            </WMS_Capabilities>
            """;
        var caps = WmsXmlParser.ParseCapabilities(xml);
        Assert.Null(caps.Layers[0].GeographicBoundingBox);
    }

    [Fact]
    public void WmsXmlParser_ExcessiveLayerNesting_ThrowsInvalidDataException()
    {
        var xml = new StringBuilder("""<WMS_Capabilities version="1.3.0"><Capability>""");
        for (var i = 0; i < 80; i++) xml.Append("<Layer><Name>l</Name>");
        for (var i = 0; i < 80; i++) xml.Append("</Layer>");
        xml.Append("</Capability></WMS_Capabilities>");
        Assert.Throws<InvalidDataException>(() => WmsXmlParser.ParseCapabilities(xml.ToString()));
    }

    [Fact]
    public void WmtsXmlParser_NonFiniteTileMatrixValues_DefaultToZero()
    {
        const string xml = """
            <Capabilities version="1.0.0">
              <Contents>
                <TileMatrixSet>
                  <Identifier>s</Identifier>
                  <TileMatrix>
                    <Identifier>0</Identifier>
                    <ScaleDenominator>1e9999</ScaleDenominator>
                    <TopLeftCorner>NaN Infinity</TopLeftCorner>
                    <TileWidth>256</TileWidth>
                    <TileHeight>256</TileHeight>
                    <MatrixWidth>1</MatrixWidth>
                    <MatrixHeight>1</MatrixHeight>
                  </TileMatrix>
                </TileMatrixSet>
              </Contents>
            </Capabilities>
            """;
        var matrix = WmtsXmlParser.ParseCapabilities(xml).TileMatrixSets[0].TileMatrices[0];
        Assert.Equal(0, matrix.ScaleDenominator);
        Assert.Equal(0, matrix.TopLeftX);
        Assert.Equal(0, matrix.TopLeftY);
    }
}
