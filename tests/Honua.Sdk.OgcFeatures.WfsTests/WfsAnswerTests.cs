// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Wfs.Formats;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.OgcFeatures.WfsTests.Fixtures;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class WfsAnswerTests
{
    private const string LockedEnvelope = """{"error":{"code":"503","message":"The layer is locked."}}""";
    private const string LockedProblem = """{"title":"Unavailable","status":503,"detail":"The layer is locked."}""";
    private static readonly GetFeaturesRequest Parcels = new() { TypeNames = "honua:parcels", Count = 1 };
    private static readonly FeatureSource Source = new() { TypeName = "honua:parcels" };

    [Theory]
    [InlineData(LockedEnvelope)]
    [InlineData(LockedProblem)]
    public async Task ErrorSentWithASuccessStatus_IsRaisedByEveryRead(string body)
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateGeoJsonResponse(body)));
        Func<Task>[] reads =
        [
            () => client.GetFeaturesAsync(Parcels),
            () => client.GetFeaturesAsync(Parcels, new GeoJsonFeatureCollectionHandler()),
            () => client.GetFeaturesVectorAsync(Parcels),
            () => client.QueryAsync(new FeatureQueryRequest { Source = Source }),
        ];

        foreach (var read in reads)
        {
            var failure = await Assert.ThrowsAsync<HonuaOwsException>(read);
            Assert.Equal(("The layer is locked.", HonuaFailureKind.Unavailable, HttpStatusCode.OK), (failure.Message, failure.FailureKind, failure.StatusCode));
        }
    }

    [Fact]
    public async Task ErrorInsteadOfALaterPage_EndsThePagedReadWithTheError()
    {
        var client = TestHelpers.CreateClient(request => Task.FromResult(TestHelpers.CreateGeoJsonResponse(
            request.RequestUri!.Query.Contains("STARTINDEX=1", StringComparison.Ordinal)
                ? LockedEnvelope
                : """{"type":"FeatureCollection","numberMatched":2,"features":[{"type":"Feature","id":"parcels.1","properties":{}}]}""")));

        await Assert.ThrowsAsync<HonuaOwsException>(() => client.GetFeaturesAsyncEnumerable(Parcels).ToListAsync().AsTask());
    }

    [Theory]
    [InlineData("<html>maintenance</html>")]
    [InlineData("""{"type":"FeatureCollection","features":[{"type":"Feat""")]
    [InlineData("""{"type":"FeatureCollection","features":7}""")]
    [InlineData("""{"message":"try later"}""")]
    public async Task UnreadableFeatures_RaiseTheSharedFailure(string body)
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateGeoJsonResponse(body)));

        var failure = await Assert.ThrowsAsync<HonuaOwsException>(() => client.GetFeaturesAsync(Parcels));

        Assert.Equal((HonuaFailureKind.InvalidResponse, body), (failure.FailureKind, failure.ResponseBody));
        await Assert.ThrowsAsync<HonuaOwsException>(() => client.GetFeaturesAsync(Parcels, new GeoJsonFeatureCollectionHandler()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Query_ReturnsTheGeometryOnlyWhenItIsAskedFor(bool includeGeometry)
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateGeoJsonResponse(
            """{"type":"FeatureCollection","features":[{"type":"Feature","id":"parcels.1","geometry":{"type":"Point","coordinates":[1,2]},"properties":{}}]}""")));

        var result = await client.QueryAsync(new FeatureQueryRequest { Source = Source, IncludeGeometry = includeGeometry });

        Assert.Equal(includeGeometry, Assert.Single(result.Features).Geometry is not null);
    }

    [Fact]
    public async Task Query_NorthFirstOutputCrsThatTheServerDoesNotName_IsRefused()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateGeoJsonResponse(
            """{"type":"FeatureCollection","features":[{"type":"Feature","id":"parcels.1","geometry":{"type":"Point","coordinates":[1,2]},"properties":{}}]}""")));

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(
            () => client.QueryAsync(new FeatureQueryRequest { Source = Source, OutputCrs = "EPSG:3851" }));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        Assert.Contains("EPSG:3851", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ForceWriteAndEditSession_AreRefusedBeforeARequestIsSent()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("A request was sent."));

        await Assert.ThrowsAsync<NotSupportedException>(() => client.ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, DeleteObjectIds = [1], ForceWrite = true }));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, DeleteObjectIds = [1], Session = new FeatureEditSession { SessionId = "s" } }));
    }

    [Theory]
    [InlineData("line one\r\nline two")]
    [InlineData("a\rb")]
    [InlineData("a\nb\tc")]
    public async Task EditedText_KeepsItsLineBreaks(string text)
    {
        string? sent = null;
        var client = TestHelpers.CreateClient(async request =>
        {
            sent = await request.Content!.ReadAsStringAsync();
            return TestHelpers.CreateXmlResponse(Receipt("parcels.42"));
        });

        await client.ApplyEditsAsync(Update(text));

        using var reader = System.Xml.XmlReader.Create(new StringReader(sent!));
        Assert.True(reader.ReadToFollowing("Value", "http://www.opengis.net/wfs/2.0"));
        Assert.Equal(text, reader.ReadElementContentAsString());
    }

    [Theory]
    [InlineData("42", true)]
    [InlineData("parcels.42", true)]
    [InlineData("honua.parcels.42", true)]
    [InlineData("parcels.43", false)]
    [InlineData("roads.42", false)]
    public async Task CommittedReceipt_ConfirmsTheEditOfTheFeatureItNames(string receiptId, bool isSameFeature)
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateXmlResponse(Receipt(receiptId))));

        var result = Assert.Single((await client.ApplyEditsAsync(Update("open"))).UpdateResults);

        Assert.Equal((isSameFeature, 42), (result.Succeeded, result.ObjectId));
    }

    private static FeatureEditRequest Update(string text) => new()
    {
        Source = Source,
        Updates =
        [
            new FeatureEditFeature { ObjectId = 42, Attributes = new Dictionary<string, JsonElement> { ["note"] = JsonSerializer.SerializeToElement(text) } },
        ],
    };

    private static string Receipt(string resourceId) => $"""
        <wfs:TransactionResponse xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:fes="http://www.opengis.net/fes/2.0" xmlns:honua="http://honua.io/wfs" version="2.0.0">
          <wfs:TransactionSummary><wfs:totalUpdated>1</wfs:totalUpdated></wfs:TransactionSummary>
          <honua:OperationResults>
            <honua:OperationResult sequence="0" action="Update" committed="true" handle="update-0"><fes:ResourceId rid="{resourceId}"/></honua:OperationResult>
          </honua:OperationResults>
        </wfs:TransactionResponse>
        """;

    [Fact]
    public async Task CustomHandlerThatCannotReadTheAnswer_RaisesTheSharedFailure()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateGeoJsonResponse("""{"type":"Feat""")));

        var failure = await Assert.ThrowsAsync<HonuaOwsException>(() => client.GetFeaturesAsync(Parcels, new DocumentHandler()));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        Assert.IsAssignableFrom<JsonException>(failure.InnerException);
    }

    [Fact]
    public async Task MalformedGml_RaisesTheSharedFailure()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<gml:FeatureCollection", System.Text.Encoding.UTF8, "application/gml+xml"),
        }));

        var failure = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.GetFeaturesVectorAsync(Parcels, Honua.Sdk.Geometry.Vector.VectorPayloadFormat.Gml));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }

    private sealed class DocumentHandler : IWfsOutputFormatHandler<JsonDocument>
    {
        public string MediaType => "application/geo+json";

        public Task<JsonDocument> ReadAsync(Stream responseStream, CancellationToken cancellationToken = default)
            => JsonDocument.ParseAsync(responseStream, cancellationToken: cancellationToken);
    }
}
