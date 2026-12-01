// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.GeoServices.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Tests.StaticMap;

public sealed class HonuaStaticMapClientTests
{
    [Fact]
    public void BuildUrl_CenterZoom_FormatsPathAndQueryParameters()
    {
        var client = CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var url = client.BuildUrl(new StaticMapRequest
        {
            ServiceId = "parcels",
            Center = new StaticMapCenter(-122.4194, 37.7749, 12),
            Width = 800,
            Height = 600,
            Format = StaticMapFormat.Webp,
            Dpi = 150,
            LayerIds = [0, 2],
            Markers =
            [
                new StaticMapMarker(-122.42, 37.78, "#FF0000"),
                new StaticMapMarker(-122.40, 37.77),
            ],
            Path = new StaticMapPath
            {
                Color = "blue",
                StrokeWidth = 3.5f,
                Vertices =
                [
                    new StaticMapCoordinate(-122.42, 37.78),
                    new StaticMapCoordinate(-122.40, 37.77),
                ],
            },
            Filter = "status = 'open'",
        });

        Assert.Equal(
            "http://localhost:5000/static/parcels/-122.4194,37.7749,12/800x600.webp"
            + "?dpi=150"
            + "&layers=0%2C2"
            + "&markers=-122.42%2C37.78%2C%23FF0000%7C-122.4%2C37.77"
            + "&path=blue%3A3.5%7C-122.42%2C37.78%7C-122.4%2C37.77"
            + "&filter=status%20%3D%20%27open%27",
            url.AbsoluteUri);
    }

    [Fact]
    public void BuildUrl_BboxAndAntimeridianWrap_FormatsBboxRoute()
    {
        var client = CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var url = client.BuildUrl(new StaticMapRequest
        {
            ServiceId = "world",
            Bounds = new StaticMapBounds(170, -10, -170, 10),
            Width = 600,
            Height = 400,
            Format = StaticMapFormat.Jpeg,
        });

        Assert.Equal("http://localhost:5000/static/world/bbox/170,-10,-170,10/600x400.jpeg", url.AbsoluteUri);
    }

    [Fact]
    public void BuildUrl_WithoutBaseAddress_ReturnsRelativeUri()
    {
        using var http = new HttpClient(new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));
        var client = new HonuaStaticMapClient(http);

        var url = client.BuildUrl(new StaticMapRequest
        {
            ServiceId = "basemap",
            Center = new StaticMapCenter(0, 0, 2),
        });

        Assert.False(url.IsAbsoluteUri);
        Assert.Equal("/static/basemap/0,0,2/600x400.png", url.OriginalString);
    }

    [Fact]
    public void BuildUrl_PathWithColorOnly_EmitsStylePrefixWithDefaultStrokeWidth()
    {
        var client = CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var url = client.BuildUrl(new StaticMapRequest
        {
            ServiceId = "roads",
            Center = new StaticMapCenter(0, 0, 4),
            Path = new StaticMapPath
            {
                Color = "#00FF00",
                Vertices = [new StaticMapCoordinate(0, 0), new StaticMapCoordinate(1, 1)],
            },
        });

        Assert.Contains("path=%2300FF00%3A2%7C0%2C0%7C1%2C1", url.AbsoluteUri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 400)]
    [InlineData(4097, 400)]
    [InlineData(400, 0)]
    [InlineData(400, 4097)]
    public void BuildUrl_InvalidDimensions_ThrowsArgumentOutOfRangeException(int width, int height)
    {
        var client = CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.BuildUrl(new StaticMapRequest
        {
            ServiceId = "svc",
            Center = new StaticMapCenter(0, 0, 4),
            Width = width,
            Height = height,
        }));
    }

    [Fact]
    public void BuildUrl_ValidationGuards_RejectInvalidInputs()
    {
        var client = CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var center = new StaticMapCenter(0, 0, 4);

        Assert.Throws<ArgumentException>(() => client.BuildUrl(new StaticMapRequest { ServiceId = "svc" }));
        Assert.Throws<ArgumentException>(() => client.BuildUrl(new StaticMapRequest { ServiceId = "svc", Center = center, Bounds = new StaticMapBounds(-1, -1, 1, 1) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.BuildUrl(new StaticMapRequest { ServiceId = "svc", Center = new StaticMapCenter(0, 0, 23) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.BuildUrl(new StaticMapRequest { ServiceId = "svc", Center = center, Dpi = 96 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.BuildUrl(new StaticMapRequest { ServiceId = "svc", Center = center, Width = 4096, Height = 4096, Dpi = 150 }));
        Assert.Throws<ArgumentException>(() => client.BuildUrl(new StaticMapRequest { ServiceId = "svc", Bounds = new StaticMapBounds(-1, 10, 1, 10) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.BuildUrl(new StaticMapRequest { ServiceId = "svc", Center = center, Path = new StaticMapPath { Vertices = [new StaticMapCoordinate(0, 0)] } }));
    }

    [Fact]
    public async Task GetMapAsync_ReturnsBoundedImageAndDisposesCleanly()
    {
        var expectedBytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3 };
        HttpMethod? method = null;
        Uri? uri = null;

        var client = CreateClient(request =>
        {
            method = request.Method;
            uri = request.RequestUri;
            return Task.FromResult(CreateImageResponse(expectedBytes, "image/png", "\"v1\""));
        });

        StaticMapImageResult result;
        await using (result = await client.GetMapAsync(new StaticMapRequest
        {
            ServiceId = "parcels",
            Center = new StaticMapCenter(-122.4194, 37.7749, 12),
        }))
        {
            Assert.Equal(HttpMethod.Get, method);
            Assert.Equal("http://localhost:5000/static/parcels/-122.4194,37.7749,12/600x400.png", uri?.AbsoluteUri);
            Assert.False(result.IsNotModified);
            Assert.Equal("image/png", result.ContentType);
            Assert.Equal("\"v1\"", result.ETag);
            Assert.Equal(expectedBytes.Length, result.ContentLength);
            Assert.Equal(expectedBytes, result.Bytes.ToArray());

            using var copy = new MemoryStream();
            await result.Content.CopyToAsync(copy);
            Assert.Equal(expectedBytes, copy.ToArray());
        }

        Assert.Throws<ObjectDisposedException>(() => _ = result.Content);
        Assert.Throws<ObjectDisposedException>(() => _ = result.Bytes);
    }

    [Fact]
    public async Task GetMapAsync_WithIfNoneMatch_ReturnsNotModifiedResult()
    {
        string? sentIfNoneMatch = null;
        var client = CreateClient(request =>
        {
            sentIfNoneMatch = request.Headers.IfNoneMatch.ToString();
            return Task.FromResult(CreateNotModifiedResponse("\"abc\""));
        });

        using var result = await client.GetMapAsync(new StaticMapRequest
        {
            ServiceId = "parcels",
            Center = new StaticMapCenter(0, 0, 1),
            IfNoneMatch = "\"abc\"",
        });

        Assert.Equal("\"abc\"", sentIfNoneMatch);
        Assert.True(result.IsNotModified);
        Assert.Equal("\"abc\"", result.ETag);
        Assert.Equal(0, result.ContentLength);
        Assert.True(result.Bytes.IsEmpty);
    }

    [Fact]
    public async Task GetMapAsync_OversizedDeclaredContentLength_ThrowsResponseTooLarge()
    {
        var client = CreateClient(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[64]),
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return Task.FromResult(response);
        }, maxResponseBytes: 32);

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerResponseTooLargeException>(() =>
            client.GetMapAsync(new StaticMapRequest
            {
                ServiceId = "parcels",
                Center = new StaticMapCenter(0, 0, 1),
            }));

        Assert.Equal(32, ex.MaxResponseBytes);
        Assert.Equal(64, ex.DeclaredContentLength);
        Assert.Equal(HonuaFailureKind.Validation, ex.FailureReceipt?.Kind);
    }

    [Fact]
    public async Task GetMapAsync_OversizedChunkedStream_ThrowsResponseTooLarge()
    {
        var client = CreateClient(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new NonSeekableReadStream(new byte[100])),
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return Task.FromResult(response);
        });

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerResponseTooLargeException>(() =>
            client.GetMapAsync(new StaticMapRequest
            {
                ServiceId = "parcels",
                Center = new StaticMapCenter(0, 0, 1),
                MaxResponseBytes = 50,
            }));

        Assert.Equal(50, ex.MaxResponseBytes);
        Assert.Null(ex.DeclaredContentLength);
    }

    [Fact]
    public async Task GetMapAsync_ProblemDetailsError_ThrowsHonuaFeatureServerExceptionWithReceipt()
    {
        var client = CreateClient(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.PaymentRequired)
            {
                Content = new StringContent(
                    """{"type":"about:blank","title":"Payment Required","status":402,"detail":"High-DPI static map rendering requires Pro."}""",
                    Encoding.UTF8,
                    "application/problem+json"),
            };
            return Task.FromResult(response);
        });

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.GetMapAsync(new StaticMapRequest
            {
                ServiceId = "parcels",
                Center = new StaticMapCenter(0, 0, 4),
                Dpi = 150,
            }));

        Assert.Equal(HttpStatusCode.PaymentRequired, ex.StatusCode);
        Assert.Contains("High-DPI", ex.Message, StringComparison.Ordinal);
        Assert.NotNull(ex.FailureReceipt);
        Assert.Equal(402, ex.FailureReceipt.TransportStatus);
    }

    [Fact]
    public async Task GetMapAsync_ServiceUnavailableWithRetryAfter_PreservesRetryAfter()
    {
        var client = CreateClient(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent(
                    """{"title":"Service Unavailable","status":503,"detail":"Render capacity exceeded."}""",
                    Encoding.UTF8,
                    "application/problem+json"),
            };
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(12));
            return Task.FromResult(response);
        });

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.GetMapAsync(new StaticMapRequest
            {
                ServiceId = "parcels",
                Center = new StaticMapCenter(0, 0, 4),
            }));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(12), ex.RetryAfter);
    }

    [Fact]
    public void AddHonuaStaticMap_RegistersClientAndValidatesOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaStaticMap(o =>
        {
            o.BaseAddress = new Uri("https://maps.example.com");
            o.StaticMapMaxResponseBytes = 4 * 1024 * 1024;
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaStaticMapClient>();
        var url = client.BuildUrl(new StaticMapRequest
        {
            ServiceId = "demo",
            Center = new StaticMapCenter(-157.8, 21.3, 10),
        });
        Assert.Equal("https://maps.example.com/static/demo/-157.8,21.3,10/600x400.png", url.AbsoluteUri);

        Assert.Throws<HonuaConfigurationException>(() => new ServiceCollection().AddHonuaStaticMap(o =>
        {
            o.BaseAddress = new Uri("https://maps.example.com");
            o.StaticMapMaxResponseBytes = 0;
        }));
    }

    private static HonuaStaticMapClient CreateClient(
        Func<HttpRequestMessage, Task<HttpResponseMessage>> handler,
        long maxResponseBytes = HonuaStaticMapClient.DefaultMaxResponseBytes)
    {
        var httpClient = new HttpClient(new MockHttpHandler(handler))
        {
            BaseAddress = new Uri("http://localhost:5000"),
        };
        return new HonuaStaticMapClient(httpClient, maxResponseBytes);
    }

    private static HttpResponseMessage CreateImageResponse(byte[] bytes, string mediaType, string? eTag = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(bytes),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        if (eTag is not null)
        {
            response.Headers.ETag = new EntityTagHeaderValue(eTag);
        }

        return response;
    }

    private static HttpResponseMessage CreateNotModifiedResponse(string eTag)
    {
        var response = new HttpResponseMessage(HttpStatusCode.NotModified);
        response.Headers.ETag = new EntityTagHeaderValue(eTag);
        return response;
    }

    private sealed class NonSeekableReadStream(byte[] data) : Stream
    {
        private int _offset;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var take = Math.Min(count, data.Length - _offset);
            Buffer.BlockCopy(data, _offset, buffer, offset, take);
            _offset += take;
            return take;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
