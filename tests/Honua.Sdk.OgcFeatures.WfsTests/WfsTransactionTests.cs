// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Exceptions;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.OgcFeatures.WfsTests.Fixtures;
using Xunit;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class WfsTransactionTests
{
    private const string SuccessResponseXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <wfs:TransactionResponse xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:fes="http://www.opengis.net/fes/2.0" version="2.0.0">
          <wfs:TransactionSummary>
            <wfs:totalInserted>1</wfs:totalInserted>
            <wfs:totalUpdated>1</wfs:totalUpdated>
            <wfs:totalReplaced>0</wfs:totalReplaced>
            <wfs:totalDeleted>1</wfs:totalDeleted>
          </wfs:TransactionSummary>
          <wfs:InsertResults>
            <wfs:Feature handle="ins-1"><fes:ResourceId rid="parcels.101"/></wfs:Feature>
          </wfs:InsertResults>
        </wfs:TransactionResponse>
        """;

    [Theory]
    [InlineData("EPSG:4326")]
    [InlineData("urn:ogc:def:crs:EPSG::4326")]
    public async Task TransactionAsync_NamesTheLongitudeFirstOrderOfItsGeoJsonCoordinates(string srsName)
    {
        string? body = null;
        var client = TestHelpers.CreateClient(async req =>
        {
            body = await req.Content!.ReadAsStringAsync();
            return TestHelpers.CreateXmlResponse(SuccessResponseXml);
        });

        await client.TransactionAsync(new WfsTransactionRequest { SrsName = srsName, Operations = CreateMixedTransactionOperations() });

        var point = XDocument.Parse(body!).Descendants().First(element => element.Name.LocalName == "Point");
        Assert.Equal("http://www.opengis.net/def/crs/OGC/1.3/CRS84", point.Attribute("srsName")?.Value);
        Assert.Equal("-122.4 37.8", point.Value);
    }

    [Fact]
    public async Task TransactionAsync_BuildsValidWfs20XmlForInsertUpdateDeleteAndParsesSummary()
    {
        string? capturedBody = null;
        HttpMethod? capturedMethod = null;
        string? capturedPath = null;
        var client = TestHelpers.CreateClient(async req =>
        {
            capturedMethod = req.Method;
            capturedPath = req.RequestUri!.PathAndQuery;
            capturedBody = await req.Content!.ReadAsStringAsync();
            return TestHelpers.CreateXmlResponse(SuccessResponseXml);
        });

        var response = await client.TransactionAsync(new WfsTransactionRequest
        {
            SrsName = "EPSG:4326",
            ReleaseAction = "ALL",
            Operations = CreateMixedTransactionOperations(),
        });

        Assert.Equal(HttpMethod.Post, capturedMethod);
        Assert.Equal("/wfs", capturedPath);
        Assert.NotNull(capturedBody);

        var doc = XDocument.Parse(capturedBody!);
        Assert.Equal("Transaction", doc.Root!.Name.LocalName);
        Assert.Equal("2.0.0", doc.Root.Attribute("version")?.Value);
        Assert.Equal("ALL", doc.Root.Attribute("releaseAction")?.Value);
        Assert.Contains("gml:Point", capturedBody, StringComparison.Ordinal);
        Assert.Contains("-122.4 37.8", capturedBody, StringComparison.Ordinal);
        Assert.Contains("gml:Polygon", capturedBody, StringComparison.Ordinal);
        Assert.Contains("parcels.5", capturedBody, StringComparison.Ordinal);
        Assert.Contains("parcels.9", capturedBody, StringComparison.Ordinal);
        var notesEl = doc.Descendants().First(e => e.Name.LocalName == "notes");
        Assert.Equal("true", notesEl.Attribute(XName.Get("nil", "http://www.w3.org/2001/XMLSchema-instance"))?.Value);

        Assert.Equal(1, response.TotalInserted);
        Assert.Equal(1, response.TotalUpdated);
        Assert.Equal(1, response.TotalDeleted);
        var inserted = Assert.Single(response.InsertedFeatures);
        Assert.Equal("parcels.101", inserted.ResourceId);
        Assert.Equal("ins-1", inserted.Handle);
    }

    private static IReadOnlyList<WfsTransactionOperation> CreateMixedTransactionOperations()
    {
        using var nameDoc = JsonDocument.Parse("\"North Parcel\"");
        using var areaDoc = JsonDocument.Parse("1250.5");
        using var nullDoc = JsonDocument.Parse("null");
        using var statusDoc = JsonDocument.Parse("\"active\"");
        using var ptCoords = JsonDocument.Parse("[-122.4, 37.8]");
        using var polyCoords = JsonDocument.Parse("[[[-122.4,37.8],[-122.3,37.8],[-122.3,37.9],[-122.4,37.8]]]");
        return
        [
            new WfsInsertOperation
            {
                TypeName = "honua:parcels",
                Handle = "ins-1",
                Properties = new Dictionary<string, JsonElement>
                {
                    ["name"] = nameDoc.RootElement.Clone(),
                    ["area"] = areaDoc.RootElement.Clone(),
                    ["notes"] = nullDoc.RootElement.Clone(),
                },
                Geometry = new GeoJsonGeometry { Type = "Point", Coordinates = ptCoords.RootElement.Clone() },
            },
            new WfsUpdateOperation
            {
                TypeName = "honua:parcels",
                Handle = "upd-1",
                ResourceId = "parcels.5",
                Properties = new Dictionary<string, JsonElement> { ["status"] = statusDoc.RootElement.Clone() },
                Geometry = new GeoJsonGeometry { Type = "Polygon", Coordinates = polyCoords.RootElement.Clone() },
            },
            new WfsDeleteOperation
            {
                TypeName = "honua:parcels",
                Handle = "del-1",
                ResourceId = "parcels.9",
            },
        ];
    }

    [Fact]
    public async Task TransactionAsync_BestEffortPartialCommit_ParsesHonuaOperationResults()
    {
        const string partialXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <wfs:TransactionResponse xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:fes="http://www.opengis.net/fes/2.0" xmlns:honua="http://honua.io/wfs" version="2.0.0">
              <wfs:TransactionSummary>
                <wfs:totalInserted>1</wfs:totalInserted>
                <wfs:totalDeleted>0</wfs:totalDeleted>
              </wfs:TransactionSummary>
              <wfs:InsertResults>
                <wfs:Feature handle="add-0"><fes:ResourceId rid="parcels.50"/></wfs:Feature>
              </wfs:InsertResults>
              <honua:OperationResults>
                <honua:OperationResult sequence="0" action="Insert" committed="true" handle="add-0">
                  <fes:ResourceId rid="parcels.50"/>
                </honua:OperationResult>
                <honua:OperationResult sequence="1" action="Delete" committed="false" handle="delete-0">
                  <honua:Error>Feature not found</honua:Error>
                </honua:OperationResult>
                <honua:OperationResult sequence="2" action="Update" committed="unknown" handle="update-0">
                  <honua:Error>Commit acknowledgement lost</honua:Error>
                </honua:OperationResult>
              </honua:OperationResults>
            </wfs:TransactionResponse>
            """;

        string? capturedPath = null;
        string? capturedBody = null;
        var client = TestHelpers.CreateClient(async req =>
        {
            capturedPath = req.RequestUri!.PathAndQuery;
            capturedBody = await req.Content!.ReadAsStringAsync();
            return TestHelpers.CreateXmlResponse(partialXml);
        });

        using var propDoc = JsonDocument.Parse("\"Test\"");
        var editResponse = await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = "parcels" },
            RollbackOnFailure = false,
            Adds = [new FeatureEditFeature { Attributes = new Dictionary<string, JsonElement> { ["name"] = propDoc.RootElement } }],
            Updates = [new FeatureEditFeature { ObjectId = 12, Attributes = new Dictionary<string, JsonElement> { ["name"] = propDoc.RootElement } }],
            DeleteIds = ["parcels.999"],
        });

        Assert.Equal("/wfs?rollbackOnFailure=false", capturedPath);
        Assert.Contains("rollbackOnFailure=\"false\"", capturedBody!, StringComparison.Ordinal);
        Assert.False(editResponse.Succeeded);
        Assert.True(Assert.Single(editResponse.AddResults).Succeeded);
        Assert.Equal("parcels.50", editResponse.AddResults[0].Id);
        Assert.False(Assert.Single(editResponse.UpdateResults).Succeeded);
        Assert.Equal("Commit acknowledgement lost", editResponse.UpdateResults[0].Error?.Message);
        Assert.True(editResponse.UpdateResults[0].Error?.CommitUnknown);
        Assert.False(Assert.Single(editResponse.DeleteResults).Succeeded);
        Assert.Equal("Feature not found", editResponse.DeleteResults[0].Error?.Message);
        Assert.False(editResponse.DeleteResults[0].Error?.CommitUnknown);
    }

    [Fact]
    public async Task ApplyEditsAsync_IncompleteInsertSummary_ConfirmsOnlyMatchingHandle()
    {
        const string xml = """
            <TransactionResponse>
              <TransactionSummary><totalInserted>1</totalInserted></TransactionSummary>
              <InsertResults><Feature handle="add-1"><ResourceId rid="parcels.50"/></Feature></InsertResults>
            </TransactionResponse>
            """;
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateXmlResponse(xml)));
        var response = await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = "parcels" },
            Adds = [new FeatureEditFeature(), new FeatureEditFeature()],
        });

        Assert.False(response.Succeeded);
        Assert.True(response.AddResults[0].Error?.CommitUnknown);
        Assert.True(response.AddResults[1].Succeeded);
        Assert.Equal("parcels.50", response.AddResults[1].Id);
    }

    [Theory]
    [InlineData("parcels", "12")]
    [InlineData("honua:parcels", "12")]
    [InlineData("topp:parcels", "topp.parcels.12")]
    public async Task ApplyEditsAsync_NamesAFeatureTheWayItsNamespaceDoes(string typeName, string expected)
    {
        string? transaction = null;
        var client = TestHelpers.CreateClient(async request =>
        {
            if (request.Content is null)
            {
                return TestHelpers.CreateXmlResponse(ForeignSchemaXml);
            }

            transaction = await request.Content.ReadAsStringAsync();
            return TestHelpers.CreateXmlResponse(SuccessResponseXml);
        });

        await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = typeName },
            DeleteObjectIds = [12],
        });

        Assert.Contains($"rid=\"{expected}\"", transaction, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""<honua:OperationResults xmlns:honua="https://honua.io/wfs-t"><honua:OperationResult sequence="0" action="Update" committed="true" handle="update-0"/></honua:OperationResults>""")]
    [InlineData("<TransactionSummary><totalUpdated>5</totalUpdated></TransactionSummary>")]
    [InlineData("")]
    public async Task ApplyEditsAsync_Updates_ReturnTheObjectIdOfEachFeature(string evidence)
    {
        var client = TestHelpers.CreateClient(request => Task.FromResult(TestHelpers.CreateXmlResponse(
            request.Content is null ? ForeignSchemaXml : $"<TransactionResponse>{evidence}</TransactionResponse>")));
        var attributes = new Dictionary<string, JsonElement> { ["name"] = JsonElement.Parse("\"North\"") };

        var response = await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = " topp:parcels " },
            RollbackOnFailure = false,
            Updates =
            [
                new FeatureEditFeature { ObjectId = 12, Attributes = attributes },
                new FeatureEditFeature { Id = "topp.parcels.13", Attributes = attributes },
                new FeatureEditFeature { Id = "parcels.14", Attributes = attributes },
                new FeatureEditFeature { Id = "15", Attributes = attributes },
                new FeatureEditFeature { Id = "parcels.north-16", Attributes = attributes },
            ],
        });

        Assert.Equal([12, 13, 14, 15, null], response.UpdateResults.Select(result => result.ObjectId));
    }

    [Fact]
    public async Task ApplyEditsAsync_CommitCountBelowRequestCount_ConfirmsNoneOfTheOperations()
    {
        const string xml = """
            <TransactionResponse>
              <TransactionSummary><totalUpdated>1</totalUpdated><totalDeleted>2</totalDeleted></TransactionSummary>
            </TransactionResponse>
            """;
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateXmlResponse(xml)));
        using var name = JsonDocument.Parse("\"North\"");
        var attributes = new Dictionary<string, JsonElement> { ["name"] = name.RootElement };

        var response = await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = "parcels" },
            Updates =
            [
                new FeatureEditFeature { ObjectId = 1, Attributes = attributes },
                new FeatureEditFeature { ObjectId = 2, Attributes = attributes },
            ],
            DeleteObjectIds = [3, 4, 5],
        });

        Assert.False(response.Succeeded);
        Assert.Equal(["1", "2"], response.UpdateResults.Select(result => result.Id));
        Assert.Equal([3L, 4L, 5L], response.DeleteResults.Select(result => result.ObjectId));
        Assert.All(response.UpdateResults.Concat(response.DeleteResults), result =>
        {
            Assert.False(result.Succeeded);
            Assert.True(result.Error?.CommitUnknown);
        });
    }

    [Fact]
    public async Task TransactionAsync_SerializesMultiGeometriesAndCustomFilterXml()
    {
        string? capturedBody = null;
        var client = TestHelpers.CreateClient(async req =>
        {
            capturedBody = await req.Content!.ReadAsStringAsync();
            return TestHelpers.CreateXmlResponse(SuccessResponseXml);
        });

        using var lineCoords = JsonDocument.Parse("[[0,0],[1,1]]");
        using var mpCoords = JsonDocument.Parse("[[0,0],[2,2]]");
        using var mlCoords = JsonDocument.Parse("[[[0,0],[1,1]],[[2,2],[3,3]]]");
        using var mpolyCoords = JsonDocument.Parse("[[[[0,0],[1,0],[1,1],[0,0]]]]");

        await client.TransactionAsync(new WfsTransactionRequest
        {
            Operations =
            [
                new WfsInsertOperation { TypeName = "lines", Geometry = new GeoJsonGeometry { Type = "LineString", Coordinates = lineCoords.RootElement } },
                new WfsInsertOperation { TypeName = "pts", Geometry = new GeoJsonGeometry { Type = "MultiPoint", Coordinates = mpCoords.RootElement } },
                new WfsInsertOperation { TypeName = "mlines", Geometry = new GeoJsonGeometry { Type = "MultiLineString", Coordinates = mlCoords.RootElement } },
                new WfsInsertOperation { TypeName = "mpolys", Geometry = new GeoJsonGeometry { Type = "MultiPolygon", Coordinates = mpolyCoords.RootElement } },
                new WfsDeleteOperation
                {
                    TypeName = "parcels",
                    FilterXml = "<fes:Filter xmlns:fes=\"http://www.opengis.net/fes/2.0\"><fes:PropertyIsEqualTo><fes:ValueReference>status</fes:ValueReference><fes:Literal>retired</fes:Literal></fes:PropertyIsEqualTo></fes:Filter>",
                },
            ],
        });

        Assert.Contains("gml:LineString", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("gml:MultiPoint", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("gml:MultiCurve", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("gml:MultiSurface", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("PropertyIsEqualTo", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("<wfs:Delete typeName=\"honua:parcels\"", capturedBody!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendRawTransactionAsync_AndExceptionReport_WorkAsExpected()
    {
        const string rawXml = "<wfs:Transaction xmlns:wfs=\"http://www.opengis.net/wfs/2.0\" service=\"WFS\" version=\"2.0.0\"/>";
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateXmlResponse(SuccessResponseXml)));
        var result = await client.SendRawTransactionAsync(rawXml);
        Assert.Equal(1, result.TotalInserted);

        const string owsError = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="2.0.0">
              <ows:Exception exceptionCode="OperationProcessingFailed" locator="Transaction">
                <ows:ExceptionText>Constraint violation during insert.</ows:ExceptionText>
              </ows:Exception>
            </ows:ExceptionReport>
            """;
        var errorClient = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateXmlResponse(owsError, HttpStatusCode.BadRequest)));
        var ex = await Assert.ThrowsAsync<HonuaOwsException>(() => errorClient.SendRawTransactionAsync(rawXml));
        Assert.Equal("OperationProcessingFailed", ex.ExceptionCode);
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Equal(HonuaFailureKind.Validation, ex.FailureReceipt?.Kind);
    }

    [Fact]
    public async Task ApplyEditsAsync_RejectsValidateOnlyAndMissingTypeName()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("HTTP should not be invoked."));

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
            {
                Source = new FeatureSource { TypeName = "parcels" },
                ValidateOnly = true,
            }));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
            {
                Source = new FeatureSource(),
            }));
    }

    [Fact]
    public async Task TransactionAsync_RejectsMissingOrConflictingFiltersAndInvalidTypeNames()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("HTTP should not be invoked."));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.TransactionAsync(new WfsTransactionRequest { Operations = [] }));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.TransactionAsync(new WfsTransactionRequest
            {
                Operations = [new WfsDeleteOperation { TypeName = "parcels" }],
            }));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.TransactionAsync(new WfsTransactionRequest
            {
                Operations = [new WfsUpdateOperation { TypeName = "parcels", ResourceId = "parcels.1", FilterXml = "<fes:Filter xmlns:fes=\"http://www.opengis.net/fes/2.0\"/>" }],
            }));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.TransactionAsync(new WfsTransactionRequest
            {
                Operations = [new WfsDeleteOperation { TypeName = "topp:parcels", ResourceId = "parcels.1" }],
            }));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.TransactionAsync(new WfsTransactionRequest
            {
                Operations = [new WfsDeleteOperation { TypeName = ":parcels", ResourceId = "parcels.1" }],
            }));
    }

    private const string ForeignSchemaXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:gml="http://www.opengis.net/gml/3.2" targetNamespace="http://www.openplans.org/topp">
          <xsd:element name="parcels" type="ParcelsType"/>
          <xsd:complexType name="ParcelsType">
            <xsd:sequence><xsd:element name="the_geom" type="gml:GeometryPropertyType"/></xsd:sequence>
          </xsd:complexType>
        </xsd:schema>
        """;

    private const string ZeroDeletedSummaryXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <wfs:TransactionResponse xmlns:wfs="http://www.opengis.net/wfs/2.0" version="2.0.0">
          <wfs:TransactionSummary>
            <wfs:totalInserted>1</wfs:totalInserted>
            <wfs:totalUpdated>1</wfs:totalUpdated>
            <wfs:totalDeleted>0</wfs:totalDeleted>
          </wfs:TransactionSummary>
        </wfs:TransactionResponse>
        """;

    [Fact]
    public async Task ApplyEditsAsync_DiscoversForeignPrefixNamespaceAndVerifiesSummaryCounts()
    {
        string? capturedXml = null;
        var client = TestHelpers.CreateClient(async req =>
        {
            if (req.Method == HttpMethod.Get)
            {
                return TestHelpers.CreateXmlResponse(ForeignSchemaXml);
            }

            capturedXml = await req.Content!.ReadAsStringAsync();
            return TestHelpers.CreateXmlResponse(ZeroDeletedSummaryXml);
        });

        using var propDoc = JsonDocument.Parse("\"Updated\"");
        using var geomDoc = JsonDocument.Parse("""{"type":"Point","coordinates":[-122.4,37.8]}""");
        var feature = new FeatureEditFeature { ObjectId = 12, Geometry = geomDoc.RootElement, Attributes = new Dictionary<string, JsonElement> { ["name"] = propDoc.RootElement } };
        var response = await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = "topp:parcels" },
            Adds = [feature],
            Updates = [feature],
            DeleteObjectIds = [99],
        });

        Assert.NotNull(capturedXml);
        Assert.Contains("xmlns:topp=\"http://www.openplans.org/topp\"", capturedXml!, StringComparison.Ordinal);
        Assert.Contains("<topp:the_geom>", capturedXml, StringComparison.Ordinal);
        Assert.Contains("<wfs:ValueReference>the_geom</wfs:ValueReference>", capturedXml, StringComparison.Ordinal);
        Assert.Contains("typeName=\"topp:parcels\"", capturedXml, StringComparison.Ordinal);
        Assert.Contains("rid=\"topp.parcels.12\"", capturedXml, StringComparison.Ordinal);
        Assert.Contains("rid=\"topp.parcels.99\"", capturedXml, StringComparison.Ordinal);
        Assert.Contains("srsName=\"http://www.opengis.net/def/crs/OGC/1.3/CRS84\"", capturedXml, StringComparison.Ordinal);

        Assert.False(response.Succeeded);
        Assert.True(Assert.Single(response.AddResults).Succeeded);
        Assert.True(Assert.Single(response.UpdateResults).Succeeded);
        var failedDelete = Assert.Single(response.DeleteResults);
        Assert.False(failedDelete.Succeeded);
        Assert.Equal("topp.parcels.99", failedDelete.Id);
    }

    [Fact]
    public async Task ApplyEditsAsync_DeleteByStringId_ReturnsTheObjectId()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateXmlResponse(
            "<TransactionResponse><TransactionSummary><totalDeleted>2</totalDeleted></TransactionSummary></TransactionResponse>")));

        var response = await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = "parcels" },
            DeleteIds = ["parcels.7", "parcels.north-8"],
        });

        Assert.Equal([("parcels.7", 7L), ("parcels.north-8", null)], response.DeleteResults.Select(result => (result.Id, result.ObjectId)));
    }
}
