// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.OgcFeatures.Exceptions;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class OgcFeaturesColumnarStreamTests
{
    private static readonly byte[] GeoParquetFixture =
    [
        (byte)'P', (byte)'A', (byte)'R', (byte)'1',
        0x15, 0x00, 0x15, 0x10, 0x2C, 0x00, 0x00, 0x00,
        (byte)'P', (byte)'A', (byte)'R', (byte)'1',
    ];

    private static readonly byte[] ArrowIpcStreamFixture =
    [
        0xFF, 0xFF, 0xFF, 0xFF,
        0x08, 0x00, 0x00, 0x00,
        0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0A, 0x00,
        0xFF, 0xFF, 0xFF, 0xFF,
        0x00, 0x00, 0x00, 0x00,
    ];

    private static readonly byte[] ArrowIpcFileFixture =
    [
        (byte)'A', (byte)'R', (byte)'R', (byte)'O', (byte)'W', (byte)'1', 0x00, 0x00,
        0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00,
        (byte)'A', (byte)'R', (byte)'R', (byte)'O', (byte)'W', (byte)'1',
    ];

    [Fact]
    public async Task GetItemsStreamAsync_Parquet_StreamsFixtureVerbatimAndDisposesResponse()
    {
        await AssertColumnarStreamRoundTripAsync(OgcFeaturesFormat.Parquet, GeoParquetFixture);
    }

    [Fact]
    public async Task GetItemsStreamAsync_Arrow_StreamsFixtureVerbatimAndDisposesResponse()
    {
        await AssertColumnarStreamRoundTripAsync(OgcFeaturesFormat.Arrow, ArrowIpcStreamFixture);
    }

    [Theory]
    [InlineData("application/vnd.apache.parquet")]
    [InlineData("APPLICATION/VND.APACHE.PARQUET")]
    [InlineData("application/x-parquet")]
    [InlineData("application/parquet")]
    [InlineData("application/geoparquet")]
    [InlineData("application/vnd.apache.parquet; charset=binary")]
    public async Task GetItemsStreamAsync_Parquet_AcceptsKnownParquetMediaTypes(string contentTypeHeader)
    {
        var received = await ReadWithContentTypeAsync(OgcFeaturesFormat.Parquet, GeoParquetFixture, contentTypeHeader);
        Assert.Equal(GeoParquetFixture, received);
    }

    [Theory]
    [InlineData("application/vnd.apache.arrow.stream")]
    [InlineData("APPLICATION/VND.APACHE.ARROW.STREAM")]
    [InlineData("application/vnd.apache.arrow.file")]
    [InlineData("application/x-arrow")]
    [InlineData("application/arrow")]
    [InlineData("application/geoarrow")]
    [InlineData("application/vnd.apache.arrow.file; charset=binary")]
    public async Task GetItemsStreamAsync_Arrow_AcceptsKnownArrowMediaTypes(string contentTypeHeader)
    {
        var payload = contentTypeHeader.Contains("file", StringComparison.OrdinalIgnoreCase)
            ? ArrowIpcFileFixture
            : ArrowIpcStreamFixture;
        var received = await ReadWithContentTypeAsync(OgcFeaturesFormat.Arrow, payload, contentTypeHeader);
        Assert.Equal(payload, received);
    }

    [Fact]
    public async Task GetItemsStreamAsync_WithQueryParams_PreservesFormatAndFilterParams()
    {
        string? capturedUrl = null;
        var client = TestHelpers.CreateOgcFeaturesClient(req =>
        {
            capturedUrl = req.RequestUri?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = CreateBinaryContent(ArrowIpcStreamFixture, "application/vnd.apache.arrow.stream")
            });
        });

        await using var stream = await client.GetItemsStreamAsync(
            "parcels",
            new OgcItemsParams
            {
                Format = OgcFeaturesFormat.Arrow,
                Limit = 1000,
                Offset = 50,
                Bbox = [-105.3, 39.9, -105.1, 40.1],
                Filter = "assessed_value > 500000",
                FilterLang = "cql2-text",
                Properties = "parcel_id,assessed_value",
            });

        Assert.NotNull(capturedUrl);
        Assert.Contains("f=arrow", capturedUrl);
        Assert.DoesNotContain("f=json", capturedUrl);
        Assert.Contains("limit=1000", capturedUrl);
        Assert.Contains("offset=50", capturedUrl);
        Assert.Contains("bbox=-105.3", capturedUrl);
        Assert.Contains("filter-lang=cql2-text", capturedUrl);
        Assert.Contains("properties=parcel_id%2Cassessed_value", capturedUrl);
    }

    [Theory]
    [InlineData("application/geo+json")]
    [InlineData("application/json")]
    [InlineData("text/html")]
    [InlineData("application/vnd.apache.arrow.stream")]
    [InlineData("application/octet-stream")]
    [InlineData(null)]
    public async Task GetItemsStreamAsync_Parquet_RejectsUnexpectedContentTypeAndDisposesResponse(string? mediaType)
    {
        await AssertRejectedContentTypeAsync(OgcFeaturesFormat.Parquet, mediaType, "Parquet");
    }

    [Theory]
    [InlineData("application/geo+json")]
    [InlineData("application/json")]
    [InlineData("text/plain")]
    [InlineData("application/vnd.apache.parquet")]
    [InlineData("application/octet-stream")]
    [InlineData(null)]
    public async Task GetItemsStreamAsync_Arrow_RejectsUnexpectedContentTypeAndDisposesResponse(string? mediaType)
    {
        await AssertRejectedContentTypeAsync(OgcFeaturesFormat.Arrow, mediaType, "Arrow");
    }

    [Fact]
    public async Task GetItemsStreamAsync_HttpError_ThrowsHonuaOgcFeaturesExceptionWithProblemDetails()
    {
        const string problem = """
            {
              "type": "https://honua.io/errors/unsupported-format",
              "title": "Format not supported",
              "detail": "Collection does not support f=arrow on this server version.",
              "status": 406
            }
            """;
        var trackingResponse = new TrackingHttpResponseMessage(HttpStatusCode.NotAcceptable)
        {
            Content = new StringContent(problem, Encoding.UTF8, "application/problem+json")
        };

        var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult<HttpResponseMessage>(trackingResponse));

        var ex = await Assert.ThrowsAsync<HonuaOgcFeaturesException>(
            () => client.GetItemsStreamAsync("parcels", OgcFeaturesFormat.Arrow));

        Assert.True(trackingResponse.Disposed);
        Assert.IsAssignableFrom<HonuaException>(ex);
        Assert.Equal(HttpStatusCode.NotAcceptable, ex.StatusCode);
        Assert.Equal("Format not supported", ex.ProblemTitle);
        Assert.Equal("Collection does not support f=arrow on this server version.", ex.ProblemDetail);
    }

    [Fact]
    public async Task GetItemsStreamAsync_NonColumnarFormat_StreamsValidatedResponse()
    {
        var client = TestHelpers.CreateOgcFeaturesClient(req =>
        {
            Assert.Contains("f=csv", req.RequestUri!.Query);
            Assert.Empty(req.Headers.Accept);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("id,name\n1,Kewalo\n", Encoding.UTF8, "text/csv")
            });
        });

        await using var stream = await client.GetItemsStreamAsync("parks", OgcFeaturesFormat.Csv);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        Assert.Equal("id,name\n1,Kewalo\n", await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task GetItemsStreamAsync_DefaultInterfaceMethod_StreamsAndValidatesOnCustomClient()
    {
        var trackingResponse = new TrackingHttpResponseMessage(HttpStatusCode.OK)
        {
            Content = CreateBinaryContent(GeoParquetFixture, "application/vnd.apache.parquet")
        };
        IHonuaOgcFeaturesClient client = new FakeRawOgcFeaturesClient(trackingResponse);

        await using (var stream = await client.GetItemsStreamAsync("parcels", OgcFeaturesFormat.Parquet))
        {
            Assert.Equal(GeoParquetFixture, await ReadAllBytesAsync(stream));
        }

        Assert.True(trackingResponse.Disposed);
    }

    [Fact]
    public async Task GetItemsRawAsync_ParquetAndArrow_NegotiatesQueryAndAcceptHeader()
    {
        var requests = new List<(string Url, string Accept)>();
        var client = TestHelpers.CreateOgcFeaturesClient(req =>
        {
            requests.Add((req.RequestUri!.ToString(), req.Headers.Accept.ToString()));
            var isArrow = req.RequestUri.Query.Contains("f=arrow", StringComparison.Ordinal);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = CreateBinaryContent(
                    isArrow ? ArrowIpcStreamFixture : GeoParquetFixture,
                    isArrow ? "application/vnd.apache.arrow.stream" : "application/vnd.apache.parquet")
            });
        });

        using var parquetResponse = await client.GetItemsRawAsync("parcels", new OgcItemsParams { Format = OgcFeaturesFormat.Parquet });
        Assert.Equal(GeoParquetFixture, await parquetResponse.Content.ReadAsByteArrayAsync());

        using var arrowResponse = await client.GetItemsRawAsync("parcels", new OgcItemsParams { Format = OgcFeaturesFormat.Arrow });
        Assert.Equal(ArrowIpcStreamFixture, await arrowResponse.Content.ReadAsByteArrayAsync());

        Assert.Contains("f=parquet", requests[0].Url);
        Assert.Equal("application/vnd.apache.parquet", requests[0].Accept);
        Assert.Contains("f=arrow", requests[1].Url);
        Assert.Equal("application/vnd.apache.arrow.stream", requests[1].Accept);
    }

    [Fact]
    public void FromOgcFeaturesFormat_ArrowFormat_DirectsCallerToGetItemsStreamAsync()
    {
        var ex = Assert.Throws<NotSupportedException>(() => OgcFeaturesVectorFormats.FromOgcFeaturesFormat(OgcFeaturesFormat.Arrow));
        Assert.Contains("stream-only", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GetItemsStreamAsync", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FromOgcFeaturesFormat_FlatGeobufAndParquet_ResolveToTypedVectorFormats()
    {
        Assert.Equal(VectorPayloadFormat.FlatGeobuf, OgcFeaturesVectorFormats.FromOgcFeaturesFormat(OgcFeaturesFormat.FlatGeobuf));
        Assert.Equal(VectorPayloadFormat.GeoParquet, OgcFeaturesVectorFormats.FromOgcFeaturesFormat(OgcFeaturesFormat.Parquet));
        Assert.Equal(OgcFeaturesFormat.FlatGeobuf, OgcFeaturesVectorFormats.ToOgcFeaturesFormat(VectorPayloadFormat.FlatGeobuf));
        Assert.Equal(OgcFeaturesFormat.Parquet, OgcFeaturesVectorFormats.ToOgcFeaturesFormat(VectorPayloadFormat.GeoParquet));
    }

    [Fact]
    public async Task GetItemsStreamAsync_NullCollectionId_ThrowsArgumentNullException()
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ => throw new InvalidOperationException("HTTP should not be called."));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.GetItemsStreamAsync(null!, OgcFeaturesFormat.Parquet));
    }

    [Fact]
    public async Task GetItemsStreamAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        using var handler = new CancellingHttpMessageHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5000") };
        var client = new HonuaOgcFeaturesClient(http);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetItemsStreamAsync("parcels", OgcFeaturesFormat.Arrow, cts.Token));
    }

    private static async Task AssertColumnarStreamRoundTripAsync(OgcFeaturesFormat format, byte[] fixture)
    {
        var expectedQueryParam = format == OgcFeaturesFormat.Parquet ? "f=parquet" : "f=arrow";
        var expectedMediaType = format == OgcFeaturesFormat.Parquet
            ? "application/vnd.apache.parquet"
            : "application/vnd.apache.arrow.stream";
        string? capturedUrl = null;
        string? capturedAccept = null;
        var disposed = false;

        var client = TestHelpers.CreateOgcFeaturesClient(req =>
        {
            capturedUrl = req.RequestUri?.ToString();
            capturedAccept = req.Headers.Accept.ToString();
            return Task.FromResult<HttpResponseMessage>(new TrackingHttpResponseMessage(HttpStatusCode.OK, () => disposed = true)
            {
                Content = CreateBinaryContent(fixture, expectedMediaType)
            });
        });

        byte[] received;
        await using (var stream = await client.GetItemsStreamAsync("warehouse_parcels", format))
        {
            Assert.False(disposed);
            received = await ReadAllBytesAsync(stream);
        }

        Assert.True(disposed);
        Assert.NotNull(capturedUrl);
        Assert.Contains("/ogc/features/collections/warehouse_parcels/items", capturedUrl);
        Assert.Contains(expectedQueryParam, capturedUrl);
        Assert.Equal(expectedMediaType, capturedAccept);
        Assert.Equal(fixture, received);
    }

    private static async Task<byte[]> ReadWithContentTypeAsync(
        OgcFeaturesFormat format,
        byte[] payload,
        string contentTypeHeader)
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ =>
            Task.FromResult(CreateBinaryResponse(payload, contentTypeHeader)));

        await using var stream = await client.GetItemsStreamAsync("parcels", format);
        return await ReadAllBytesAsync(stream);
    }

    private static async Task AssertRejectedContentTypeAsync(
        OgcFeaturesFormat format,
        string? mediaType,
        string expectedFormatLabel)
    {
        var trackingResponse = new TrackingHttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes("""{"type":"FeatureCollection","features":[]}"""))
        };
        if (mediaType is not null)
        {
            trackingResponse.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        }

        var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult<HttpResponseMessage>(trackingResponse));
        var ex = await Assert.ThrowsAsync<HonuaOgcFeaturesException>(() => client.GetItemsStreamAsync("parcels", format));

        Assert.True(trackingResponse.Disposed);
        Assert.IsAssignableFrom<HonuaException>(ex);
        Assert.Equal(HttpStatusCode.OK, ex.StatusCode);
        Assert.Contains(expectedFormatLabel, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(mediaType ?? "(none)", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("FeatureCollection", ex.ResponseBody);
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream)
    {
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return ms.ToArray();
    }

    private static ByteArrayContent CreateBinaryContent(byte[] payload, string mediaType)
    {
        var content = new ByteArrayContent(payload);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);
        return content;
    }

    private static HttpResponseMessage CreateBinaryResponse(byte[] payload, string contentTypeHeader)
        => new(HttpStatusCode.OK) { Content = CreateBinaryContent(payload, contentTypeHeader) };

    private sealed class CancellingHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private sealed class TrackingHttpResponseMessage(HttpStatusCode statusCode, Action? onDispose = null) : HttpResponseMessage(statusCode)
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Disposed = true;
                onDispose?.Invoke();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class FakeRawOgcFeaturesClient(HttpResponseMessage response) : IHonuaOgcFeaturesClient
    {
        public Task<HttpResponseMessage> GetItemsRawAsync(
            string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default)
        {
            Assert.Equal("parcels", collectionId);
            Assert.Equal(OgcFeaturesFormat.Parquet, query?.Format);
            return Task.FromResult(response);
        }

        public Task<OgcLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OgcConformance> GetConformanceAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<OgcCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OgcCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OgcQueryables> GetQueryablesAsync(string collectionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OgcFeatureCollection> GetItemsAsync(string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OgcFeature> GetItemAsync(string collectionId, string featureId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<OgcFeatureCollection> GetItemsPagesAsync(string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
