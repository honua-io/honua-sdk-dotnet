// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Xml.Linq;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.WfsTests.Fixtures;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class WfsGeometryClearTests
{
    private const string Schema = """
        <xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:gml="http://www.opengis.net/gml/3.2" targetNamespace="http://honua.io/wfs">
          <xsd:element name="parcels" type="ParcelsType"/>
          <xsd:complexType name="ParcelsType">
            <xsd:sequence><xsd:element name="the_geom" type="gml:GeometryPropertyType"/></xsd:sequence>
          </xsd:complexType>
        </xsd:schema>
        """;

    private const string UpdatedOne = """
        <wfs:TransactionResponse xmlns:wfs="http://www.opengis.net/wfs/2.0" version="2.0.0">
          <wfs:TransactionSummary><wfs:totalUpdated>1</wfs:totalUpdated></wfs:TransactionSummary>
        </wfs:TransactionResponse>
        """;

    [Theory]
    [InlineData("null", 1)]
    [InlineData(null, 0)]
    public async Task Update_SendsAPropertyWithoutAValueOnlyForANullGeometry(string? geometry, int expectedClears)
    {
        XDocument? transaction = null;
        IHonuaFeatureEditClient client = TestHelpers.CreateClient(async request =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return TestHelpers.CreateXmlResponse(Schema);
            }

            transaction = XDocument.Parse(await request.Content!.ReadAsStringAsync());
            return TestHelpers.CreateXmlResponse(UpdatedOne);
        });

        await client.ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = "parcels" },
            Updates =
            [
                new FeatureEditFeature
                {
                    ObjectId = 7,
                    Attributes = new Dictionary<string, JsonElement> { ["status"] = JsonElement.Parse("\"open\"") },
                    Geometry = geometry is null ? null : JsonElement.Parse(geometry),
                },
            ],
        });

        XNamespace wfs = "http://www.opengis.net/wfs/2.0";
        var cleared = transaction!.Descendants(wfs + "Property").Where(property => property.Element(wfs + "Value") is null).ToList();
        Assert.Equal(expectedClears, cleared.Count);
        Assert.All(cleared, property => Assert.Equal("the_geom", property.Element(wfs + "ValueReference")?.Value));
    }
}
