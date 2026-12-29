// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.ImageServer;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.GeoServices.VectorTileServer;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.Testing;

namespace Honua.Sdk.GeoServices.Tests;

public sealed class GeoServicesBinaryDownloadTests
{
    private const string ErrorEnvelope = """{"error":{"code":498,"message":"Invalid token.","details":["Sign in again."]}}""";

    private static readonly FeatureAttachmentDownloadRequest AttachmentRequest = new()
    {
        Source = new FeatureSource { ServiceId = "parks", LayerId = 0 },
        ObjectId = 42,
        AttachmentId = 7,
    };

    private static readonly Dictionary<string, Func<HttpClient, Task>> BinaryDownloads = new(StringComparer.Ordinal)
    {
        ["attachment"] = http => new HonuaFeatureServerClient(http).DownloadAttachmentAsync(AttachmentRequest),
        ["columnar query"] = http => new HonuaFeatureServerClient(http).QueryStreamAsync(
            "parks", 0, new FeatureServerQueryParams { Format = FeatureServerFormat.Arrow }),
        ["vector query"] = http => new HonuaFeatureServerClient(http).QueryVectorAsync(
            "parks", 0, new FeatureServerQueryParams(), VectorPayloadFormat.FlatGeobuf),
        ["map export"] = http => new HonuaMapServerClient(http).ExportMapAsync(
            "parks", new MapServerExportRequest { BoundingBox = "0,0,1,1", Width = 8, Height = 8 }),
        ["map tile"] = http => new HonuaMapServerClient(http).GetTileAsync(
            "parks", new MapServerTileRequest { Z = 0, Y = 0, X = 0 }),
        ["raster export"] = http => new HonuaImageServerClient(http).ExportImageAsync(new ExportImageRequest
        {
            ServiceId = "parks",
            BoundingBox = new ImageServerExtent { XMin = 0, YMin = 0, XMax = 1, YMax = 1 },
            Width = 8,
            Height = 8,
        }),
        ["vector tile"] = http => new HonuaVectorTileServerClient(http).GetTileAsync("parks", new VectorTileCoordinates(0, 0, 0)),
        ["sprite"] = http => new HonuaVectorTileServerClient(http).GetSpriteResourceAsync("parks", "sprite.png"),
        ["static map"] = http => new HonuaStaticMapClient(http).GetMapAsync(new StaticMapRequest
        {
            ServiceId = "parks",
            Center = new StaticMapCenter(0, 0, 1),
            Width = 8,
            Height = 8,
        }),
        ["print file"] = http => new HonuaPrintingClient(http).DownloadOutputFileAsync(new Uri("https://example.test/out/map.pdf")),
    };

    public static TheoryData<string, string> EveryDownloadAndErrorMediaType()
    {
        var data = new TheoryData<string, string>();
        foreach (var download in BinaryDownloads.Keys)
        {
            foreach (var mediaType in new[] { "application/json", "text/plain", "application/octet-stream" })
            {
                data.Add(download, mediaType);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryDownloadAndErrorMediaType))]
    public async Task ErrorEnvelope_RaisesTheServerCodeAndMessage(string download, string mediaType)
    {
        var body = new TrackingStream(Encoding.UTF8.GetBytes(ErrorEnvelope));
        using var http = CreateHttpClient(() => CreateResponse(body, mediaType));

        var exception = await Assert.ThrowsAsync<HonuaFeatureServerException>(() => BinaryDownloads[download](http));

        Assert.Equal(498, exception.GeoServicesErrorCode);
        Assert.Equal("Invalid token. Sign in again.", exception.Message);
        Assert.Equal(["Sign in again."], exception.Details);
        Assert.True(body.Disposed);
    }

    [Fact]
    public async Task DownloadAttachment_ErrorEnvelopeWithLeadingProperties_RaisesTheServerCodeAndMessage()
    {
        using var http = CreateHttpClient(() => CreateResponse(
            new MemoryStream("""{"success":false,"error":{"code":404,"message":"Layer not found."}}"""u8.ToArray()),
            "application/json"));

        var exception = await Assert.ThrowsAsync<HonuaFeatureServerException>(() => BinaryDownloads["attachment"](http));

        Assert.Equal(404, exception.GeoServicesErrorCode);
        Assert.Equal(HttpStatusCode.OK, exception.StatusCode);
        Assert.Equal(HonuaFailureKind.NotFound, exception.FailureKind);
        Assert.Equal("Layer not found.", exception.Message);
    }

    [Fact]
    public async Task DownloadAttachment_SuccessWithoutAFile_Raises()
    {
        using var http = CreateHttpClient(() => new HttpResponseMessage(HttpStatusCode.NoContent));

        var exception = await Assert.ThrowsAsync<HonuaFeatureServerException>(() => BinaryDownloads["attachment"](http));

        Assert.Equal(HonuaFailureKind.InvalidResponse, exception.FailureKind);
    }

    public static TheoryData<string, string, string?> StoredFiles() => new()
    {
        { """{"error":null,"site":"North"}""", "application/json", null },
        { """[{"error":{"code":400,"message":"logged"}}]""", "application/json", null },
        { "  { \"site\" : \"North\" }\r\n", "application/geo+json", "site.geojson" },
        { ErrorEnvelope, "application/json", "failure-log.json" },
        { "{ not json", "application/json", null },
        { "", "text/plain", "empty.txt" },
        { """{"notes":"PADDING"}""".Replace("PADDING", new string('x', 200_000), StringComparison.Ordinal), "application/json", null },
    };

    [Theory]
    [MemberData(nameof(StoredFiles))]
    public async Task DownloadAttachment_ReturnsTheStoredBytes(string stored, string mediaType, string? fileName)
    {
        byte[] storedBytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(stored)];
        using var http = CreateHttpClient(() =>
        {
            var response = CreateResponse(new MemoryStream(storedBytes), mediaType);
            response.Content.Headers.ContentLength = storedBytes.Length;
            if (fileName is not null)
            {
                response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = fileName };
            }

            return response;
        });

        var attachment = await new HonuaFeatureServerClient(http).DownloadAttachmentAsync(AttachmentRequest);

        using var copy = new MemoryStream();
        await using (attachment.Content)
        {
            await attachment.Content.CopyToAsync(copy);
        }

        Assert.Equal(storedBytes, copy.ToArray());
        Assert.Equal(mediaType, attachment.Info.ContentType);
        Assert.Equal(storedBytes.Length, attachment.Info.Size);
        Assert.Equal(fileName, attachment.Info.Name);
    }

    [Fact]
    public async Task GetSpriteResource_ReturnsAJsonSpriteIndex()
    {
        var index = """{"park":{"width":16,"height":16}}"""u8.ToArray();
        using var http = CreateHttpClient(() => CreateResponse(new MemoryStream(index), "application/json"));

        var sprite = await new HonuaVectorTileServerClient(http).GetSpriteResourceAsync("parks", "sprite.json");

        Assert.Equal(index, sprite.Bytes);
    }

    private static HttpClient CreateHttpClient(Func<HttpResponseMessage> respond)
        => new(new MockHttpHandler(_ => Task.FromResult(respond()))) { BaseAddress = new Uri("https://example.test") };

    private static HttpResponseMessage CreateResponse(Stream body, string mediaType)
    {
        var content = new StreamContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private sealed class TrackingStream(byte[] bytes) : MemoryStream(bytes)
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
