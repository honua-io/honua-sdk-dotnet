// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs.Exceptions;
using Honua.Sdk.OgcFeatures.WfsTests.Fixtures;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class DescribeFeatureTypeTests
{
    private const string ValidSchema = """
        <?xml version="1.0" encoding="UTF-8"?>
        <xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"
          xmlns:gml="http://www.opengis.net/gml/3.2"
          targetNamespace="http://honua.io/parcels"
          elementFormDefault="qualified">
          <xsd:element name="parcels" type="parcels:parcelsType"
            xmlns:parcels="http://honua.io/parcels"
            substitutionGroup="gml:AbstractFeature"/>
          <xsd:complexType name="parcelsType">
            <xsd:complexContent>
              <xsd:extension base="gml:AbstractFeatureType">
                <xsd:sequence>
                  <xsd:element name="geometry" type="gml:PointPropertyType" minOccurs="0" maxOccurs="1" nillable="true"/>
                  <xsd:element name="parcel_id" type="xsd:string" minOccurs="1" maxOccurs="1" nillable="false"/>
                  <xsd:element name="area_sqm" type="xsd:double" minOccurs="0" maxOccurs="1" nillable="true"/>
                </xsd:sequence>
              </xsd:extension>
            </xsd:complexContent>
          </xsd:complexType>
        </xsd:schema>
        """;

    [Fact]
    public async Task DescribeFeatureType_Success_ParsesSchema()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Contains("REQUEST=DescribeFeatureType", req.RequestUri!.Query);
            Assert.Contains("TYPENAMES=parcels", req.RequestUri.Query);
            return Task.FromResult(TestHelpers.CreateXmlResponse(ValidSchema));
        });

        var schema = await client.DescribeFeatureTypeAsync("parcels");

        Assert.Equal("http://honua.io/parcels", schema.TargetNamespace);
        Assert.Equal("parcels", schema.ElementName);
        Assert.Equal(3, schema.Properties.Count);
    }

    [Fact]
    public async Task DescribeFeatureType_ParsesPropertyDetails()
    {
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateXmlResponse(ValidSchema)));

        var schema = await client.DescribeFeatureTypeAsync("parcels");

        var geometry = schema.Properties[0];
        Assert.Equal("geometry", geometry.Name);
        Assert.Equal("gml:PointPropertyType", geometry.Type);
        Assert.Equal(0, geometry.MinOccurs);
        Assert.True(geometry.Nillable);

        var parcelId = schema.Properties[1];
        Assert.Equal("parcel_id", parcelId.Name);
        Assert.Equal("xsd:string", parcelId.Type);
        Assert.Equal(1, parcelId.MinOccurs);
        Assert.False(parcelId.Nillable);
    }

    [Fact]
    public async Task GetDescriptorAsync_ServiceWithoutTransactions_DoesNotReportEdits()
    {
        const string queryOnlyCapabilities = """
            <wfs:WFS_Capabilities version="2.0.0" xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:ows="http://www.opengis.net/ows/1.1">
              <ows:OperationsMetadata><ows:Operation name="GetFeature"/></ows:OperationsMetadata>
            </wfs:WFS_Capabilities>
            """;
        var client = TestHelpers.CreateClient(request => Task.FromResult(TestHelpers.CreateXmlResponse(
            request.RequestUri!.Query.Contains("REQUEST=GetCapabilities", StringComparison.Ordinal) ? queryOnlyCapabilities : ValidSchema)));

        var descriptor = await ((IHonuaFeatureDescriptorClient)client).GetDescriptorAsync(new SourceDescriptor
        {
            Id = "parcels",
            Protocol = FeatureProtocolIds.Wfs,
            Locator = new SourceLocator { TypeName = "parcels" },
        });

        Assert.Contains(FeatureCapabilities.Query, descriptor.Capabilities!);
        Assert.DoesNotContain(FeatureCapabilities.ApplyEdits, descriptor.Capabilities!);
        Assert.False(descriptor.Schema!.EditCapabilities!.SupportsAdds);
    }

    [Fact]
    public async Task GetDescriptorAsync_SharedAbstraction_MapsCapabilitiesAndSchema()
    {
        var capabilities = """
            <?xml version="1.0" encoding="UTF-8"?>
            <wfs:WFS_Capabilities version="2.0.0"
              xmlns:wfs="http://www.opengis.net/wfs/2.0"
              xmlns:ows="http://www.opengis.net/ows/1.1">
              <ows:OperationsMetadata><ows:Operation name="Transaction"/></ows:OperationsMetadata>
              <wfs:FeatureTypeList>
                <wfs:FeatureType>
                  <wfs:Name>parcels</wfs:Name>
                  <wfs:DefaultCRS>urn:ogc:def:crs:EPSG::4326</wfs:DefaultCRS>
                  <ows:WGS84BoundingBox>
                    <ows:LowerCorner>-180 -90</ows:LowerCorner>
                    <ows:UpperCorner>180 90</ows:UpperCorner>
                  </ows:WGS84BoundingBox>
                </wfs:FeatureType>
              </wfs:FeatureTypeList>
            </wfs:WFS_Capabilities>
            """;
        var client = TestHelpers.CreateClient(req =>
        {
            var query = req.RequestUri!.Query;
            return Task.FromResult(query.Contains("REQUEST=GetCapabilities", StringComparison.Ordinal)
                ? TestHelpers.CreateXmlResponse(capabilities)
                : TestHelpers.CreateXmlResponse(ValidSchema));
        });

        var descriptor = await ((IHonuaFeatureDescriptorClient)client).GetDescriptorAsync(new SourceDescriptor
        {
            Id = "parcels",
            Protocol = FeatureProtocolIds.Wfs,
            Locator = new SourceLocator { TypeName = "parcels" }
        });

        Assert.NotNull(descriptor.Schema);
        Assert.Equal(FeatureSpatialGeometryType.Point, descriptor.Schema.GeometryType);
        Assert.Equal("urn:ogc:def:crs:EPSG::4326", descriptor.Schema.SpatialReference);
        Assert.Equal("http://www.opengis.net/def/crs/OGC/1.3/CRS84", descriptor.Schema.Extent?.Crs);
        Assert.Contains(FeatureCapabilities.QueryObjectIds, descriptor.Capabilities!);
        Assert.Contains(FeatureCapabilities.ApplyEdits, descriptor.Capabilities!);
        var parcelId = Assert.Single(descriptor.Schema.Fields, field => field.Name == "parcel_id");
        Assert.Equal("xsd:string", parcelId.Type);
        Assert.False(parcelId.Nullable);
        Assert.True(parcelId.Required);
        Assert.Equal("WFS-T Transaction", descriptor.Schema.EditCapabilities?.NativeSurface);
    }

    [Fact]
    public async Task DescribeFeatureType_NullTypeName_ThrowsArgumentNullException()
    {
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateXmlResponse("<xsd:schema/>")));

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => client.DescribeFeatureTypeAsync(null!));
    }

    [Fact]
    public async Task DescribeFeatureType_ExceptionReport_ThrowsHonuaOwsException()
    {
        var exceptionXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="2.0.0">
              <ows:Exception exceptionCode="InvalidParameterValue" locator="TYPENAMES">
                <ows:ExceptionText>Feature type 'bad' not found</ows:ExceptionText>
              </ows:Exception>
            </ows:ExceptionReport>
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateXmlResponse(exceptionXml, HttpStatusCode.BadRequest)));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.DescribeFeatureTypeAsync("bad"));

        Assert.Equal("InvalidParameterValue", ex.ExceptionCode);
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
    }

    [Fact]
    public async Task AnswersWithADocumentType_AreRefused()
    {
        var schema = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateXmlResponse(
            """<!DOCTYPE schema [<!ENTITY name "parcels">]><schema xmlns="http://www.w3.org/2001/XMLSchema"/>""")));
        var capabilities = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateXmlResponse(
            """<!DOCTYPE WFS_Capabilities [<!ENTITY name "parcels">]><WFS_Capabilities version="2.0.0"/>""")));

        var schemaFailure = await Assert.ThrowsAsync<HonuaOwsException>(() => schema.DescribeFeatureTypeAsync("parcels"));
        var capabilitiesFailure = await Assert.ThrowsAsync<HonuaOwsException>(() => capabilities.GetCapabilitiesAsync());

        Assert.IsType<System.Xml.XmlException>(schemaFailure.InnerException);
        Assert.IsType<System.Xml.XmlException>(capabilitiesFailure.InnerException);
    }

    [Fact]
    public void ExceptionReportWithADocumentType_IsNotRead()
        => Assert.Null(Honua.Sdk.Internal.Ogc.OwsExceptionReportParser.TryParse(
            """<!DOCTYPE ExceptionReport []><ExceptionReport><Exception exceptionCode="NoApplicableCode"/></ExceptionReport>"""));
}
