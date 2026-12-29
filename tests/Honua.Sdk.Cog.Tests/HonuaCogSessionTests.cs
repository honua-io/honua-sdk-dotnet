// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;
using Microsoft.Extensions.Options;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class HonuaCogSessionTests
{
    [Fact]
    public async Task ReadWindowAsync_DeflateCog_IssuesOnlyRangeRequestsAndDecodesSamples()
    {
        var cogBytes = SyntheticCogBuilder.Build(new SyntheticCogSpec { Compression = 8 });
        using var handler = new RangeCogHttpHandler(cogBytes);
        using var http = new HttpClient(handler);
        using var session = HonuaCogSession.Open(
            new Uri("https://assets.example.com/elevation.tif"),
            new HonuaCogSessionOptions { HttpClient = http });

        var window = await session.ReadWindowAsync(new CogWindowRequest
        {
            Bounds = new CogBounds { MinX = 100, MinY = 160, MaxX = 140, MaxY = 200 },
            Width = 4,
            Height = 4,
        });

        Assert.Equal(4, window.Width);
        Assert.Equal(4, window.Height);
        Assert.Equal(1, window.BandCount);
        Assert.Equal("uint8", window.PixelType);
        Assert.Equal("EPSG:3857", window.Crs);
        Assert.Equal(16, window.RawSamples.Length);
        Assert.Equal(10, window.RawSamples.Span[0]);
        Assert.True(window.Transfer.MetadataRequests >= 1);
        Assert.Equal(1, window.Transfer.WindowRequests);
        Assert.All(handler.ObservedRanges, r => Assert.NotNull(r));
    }

    [Fact]
    public async Task ReadWindowAsync_HorizontalPredictor_DecodesAccurately()
    {
        var rawTile = Enumerable.Range(100, 16).Select(static i => (byte)i).ToArray();
        var pred2Cog = SyntheticCogBuilder.Build(new SyntheticCogSpec
        {
            Width = 4,
            Height = 4,
            TileWidth = 4,
            TileHeight = 4,
            Compression = 8,
            Predictor = 2,
            Tiles = [SyntheticCogBuilder.ApplyHorizontalPredictorByte(rawTile, 4)],
        });

        using var h2 = new RangeCogHttpHandler(pred2Cog);
        using var http2 = new HttpClient(h2);
        using var s2 = HonuaCogSession.Open(new Uri("https://assets.example.com/p2.tif"), new HonuaCogSessionOptions { HttpClient = http2 });
        var w2 = await s2.ReadWindowAsync(new CogWindowRequest
        {
            Bounds = new CogBounds { MinX = 100, MinY = 160, MaxX = 140, MaxY = 200 },
            Width = 4,
            Height = 4,
        });
        Assert.Equal(rawTile, w2.RawSamples.ToArray());
    }

    [Fact]
    public async Task ReadWindowAsync_FloatingPointPredictor_DecodesAccurately()
    {
        var floats = Enumerable.Range(0, 16).Select(static i => 12.5f + i).ToArray();
        var pred3Cog = SyntheticCogBuilder.Build(new SyntheticCogSpec
        {
            Width = 4,
            Height = 4,
            TileWidth = 4,
            TileHeight = 4,
            BitsPerSample = 32,
            SampleFormat = 3,
            Compression = 8,
            Predictor = 3,
            Tiles = [SyntheticCogBuilder.ApplyFloatingPointPredictor(floats, 4)],
        });

        using var h3 = new RangeCogHttpHandler(pred3Cog);
        using var http3 = new HttpClient(h3);
        using var s3 = HonuaCogSession.Open(new Uri("https://assets.example.com/p3.tif"), new HonuaCogSessionOptions { HttpClient = http3 });
        var w3 = await s3.ReadWindowAsync(new CogWindowRequest
        {
            Bounds = new CogBounds { MinX = 100, MinY = 160, MaxX = 140, MaxY = 200 },
            Width = 4,
            Height = 4,
        });
        Assert.Equal(12.5f, BinaryPrimitives.ReadSingleLittleEndian(w3.RawSamples.Span.Slice(0, 4)));
        Assert.Equal(27.5f, BinaryPrimitives.ReadSingleLittleEndian(w3.RawSamples.Span.Slice(15 * 4, 4)));
    }

    [Fact]
    public async Task InspectAsync_Http200WholeFileResponse_ThrowsWholeFileDisallowed()
    {
        using var handler = new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([1, 2, 3, 4]),
        });
        using var http = new HttpClient(handler);
        using var session = HonuaCogSession.Open(new Uri("https://assets.example.com/bad.tif"), new HonuaCogSessionOptions { HttpClient = http });

        var ex = await Assert.ThrowsAsync<HonuaCogException>(() => session.InspectAsync());
        Assert.Equal("whole-file-disallowed", ex.ErrorCode);
        Assert.Equal("rejected", session.GetTransferLedger().Ranges[0].Outcome);
    }

    [Fact]
    public async Task InspectAsync_RedirectResponse_ThrowsRedirectDisallowed()
    {
        using var handler = new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.Found));
        using var http = new HttpClient(handler);
        using var session = HonuaCogSession.Open(new Uri("https://assets.example.com/redir.tif"), new HonuaCogSessionOptions { HttpClient = http });

        var ex = await Assert.ThrowsAsync<HonuaCogException>(() => session.InspectAsync());
        Assert.Equal("redirect-disallowed", ex.ErrorCode);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    public async Task InspectAsync_ContentRangeStartsElsewhere_ThrowsInvalidRangeResponse(int shift)
    {
        var cogBytes = SyntheticCogBuilder.Build(new SyntheticCogSpec());
        using var handler = new DelegateHandler(request =>
        {
            var range = request.Headers.Range!.Ranges.First();
            var start = (int)range.From!.Value;
            var end = Math.Min((int)range.To!.Value, cogBytes.Length - 1 - shift);
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent)
            {
                Content = new ByteArrayContent(cogBytes[start..(end + 1)]),
            };
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(start + shift, end + shift, cogBytes.Length);
            return response;
        });
        using var http = new HttpClient(handler);
        using var session = HonuaCogSession.Open(
            new Uri("https://assets.example.com/shifted.tif"), new HonuaCogSessionOptions { HttpClient = http });

        var error = await Assert.ThrowsAsync<HonuaCogException>(() => session.InspectAsync());

        Assert.Equal("invalid-range-response", error.ErrorCode);
    }

    [Fact]
    public async Task ReadWindowAsync_EtagChangesBetweenRequests_ThrowsAssetChanged()
    {
        var cogBytes = SyntheticCogBuilder.Build(new SyntheticCogSpec());
        var call = 0;
        using var handler = new DelegateHandler(req =>
        {
            call++;
            var range = req.Headers.Range!.Ranges.First();
            var start = (int)range.From!.Value;
            var end = Math.Min((int)range.To!.Value, cogBytes.Length - 1);
            var slice = cogBytes[start..(end + 1)];
            var resp = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(slice) };
            resp.Headers.ETag = EntityTagHeaderValue.Parse(call == 1 ? "\"v1\"" : "\"v2\"");
            resp.Content.Headers.ContentRange = new ContentRangeHeaderValue(start, end, cogBytes.Length);
            return resp;
        });
        using var http = new HttpClient(handler);
        using var session = HonuaCogSession.Open(new Uri("https://assets.example.com/drifting.tif"), new HonuaCogSessionOptions { HttpClient = http });

        var ex = await Assert.ThrowsAsync<HonuaCogException>(() => session.ReadWindowAsync(new CogWindowRequest
        {
            Bounds = new CogBounds { MinX = 100, MinY = 160, MaxX = 140, MaxY = 200 },
            Width = 4,
            Height = 4,
        }));
        Assert.Equal("asset-changed", ex.ErrorCode);
    }

    [Fact]
    public async Task ReadWindowAsync_ExceedingTransferLimits_ThrowsByteOrWindowLimitExceeded()
    {
        var cogBytes = SyntheticCogBuilder.Build(new SyntheticCogSpec());
        using var handler = new RangeCogHttpHandler(cogBytes);
        using var http = new HttpClient(handler);
        using var session = HonuaCogSession.Open(
            new Uri("https://assets.example.com/bounded.tif"),
            new HonuaCogSessionOptions
            {
                HttpClient = http,
                Limits = new HonuaCogTransferLimits { MaxWindowPixels = 8, MaxMetadataBytes = 64_000 },
            });

        var pixelEx = await Assert.ThrowsAsync<HonuaCogException>(() => session.ReadWindowAsync(new CogWindowRequest
        {
            Bounds = new CogBounds { MinX = 100, MinY = 160, MaxX = 140, MaxY = 200 },
            Width = 4,
            Height = 4,
        }));
        Assert.Equal("invalid-window", pixelEx.ErrorCode);

        using var tinyRangeSession = HonuaCogSession.Open(
            new Uri("https://assets.example.com/bounded.tif"),
            new HonuaCogSessionOptions
            {
                HttpClient = http,
                Limits = new HonuaCogTransferLimits { MaxRangeBytes = 128, InitialHeaderBytes = 256 },
            });
        var rangeEx = await Assert.ThrowsAsync<HonuaCogException>(() => tinyRangeSession.InspectAsync());
        Assert.Equal("byte-limit-exceeded", rangeEx.ErrorCode);
    }

    [Fact]
    public void Open_UnsafeUrlOrCleartextCredentials_FailsClosed()
    {
        var userInfoEx = Assert.Throws<HonuaCogException>(() =>
            HonuaCogSession.Open(new Uri("https://user:pass@assets.example.com/dem.tif")));
        Assert.Equal("unsafe-asset-url", userInfoEx.ErrorCode);

        var schemeEx = Assert.Throws<HonuaCogException>(() =>
            HonuaCogSession.Open(new Uri("ftp://assets.example.com/dem.tif")));
        Assert.Equal("unsafe-asset-url", schemeEx.ErrorCode);

        Assert.Throws<InvalidOperationException>(() =>
            HonuaCogSession.Open(
                new Uri("http://assets.example.com/dem.tif"),
                new HonuaCogSessionOptions { Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer secret" } }));
    }

    [Fact]
    public async Task InspectAsync_TightTotalByteBudget_CapsRangeRequestBeforeTransfer()
    {
        var cogBytes = SyntheticCogBuilder.Build(new SyntheticCogSpec { Compression = 1 });
        using var handler = new RangeCogHttpHandler(cogBytes);
        using var http = new HttpClient(handler);
        using var session = HonuaCogSession.Open(
            new Uri("https://assets.example.com/dem.tif"),
            new HonuaCogSessionOptions
            {
                HttpClient = http,
                Limits = new HonuaCogTransferLimits { MaxTotalBytes = 128, MaxMetadataBytes = 128 },
            });

        var ex = await Assert.ThrowsAsync<HonuaCogException>(() => session.InspectAsync());
        Assert.Equal("byte-limit-exceeded", ex.ErrorCode);
        Assert.Single(handler.ObservedRanges);
        Assert.Equal("bytes=0-127", handler.ObservedRanges[0]?.ToString());
        Assert.True(session.GetTransferLedger().BytesFetched <= 128);
    }

    [Fact]
    public async Task ReadWindowAsync_TileExceedingWindowByteBudget_RejectsBeforeHttpCall()
    {
        var cogBytes = SyntheticCogBuilder.Build(new SyntheticCogSpec { Compression = 1 });
        using var handler = new RangeCogHttpHandler(cogBytes);
        using var http = new HttpClient(handler);
        using var session = HonuaCogSession.Open(
            new Uri("https://assets.example.com/dem.tif"),
            new HonuaCogSessionOptions
            {
                HttpClient = http,
                Limits = new HonuaCogTransferLimits { MaxWindowBytes = 4 },
            });

        await session.InspectAsync();
        var callsAfterInspect = handler.ObservedRanges.Count;

        var ex = await Assert.ThrowsAsync<HonuaCogException>(() => session.ReadWindowAsync(new CogWindowRequest
        {
            Bounds = new CogBounds { MinX = 100, MinY = 120, MaxX = 180, MaxY = 200 },
            Width = 4,
            Height = 4,
        }));
        Assert.Equal("byte-limit-exceeded", ex.ErrorCode);
        Assert.Equal(callsAfterInspect, handler.ObservedRanges.Count);
    }

    [Fact]
    public async Task InspectAsync_StalledResponseBody_HonorsSessionTimeout()
    {
        using var handler = new DelegateHandler(_ =>
        {
            var content = new StreamContent(new StallingStream());
            content.Headers.TryAddWithoutValidation("Content-Range", "bytes 0-127/1024");
            return new HttpResponseMessage(HttpStatusCode.PartialContent)
            {
                Content = content,
                Headers = { ETag = new EntityTagHeaderValue("\"stall-v1\"") },
            };
        });
        using var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var session = HonuaCogSession.Open(
            new Uri("https://assets.example.com/dem.tif"),
            new HonuaCogSessionOptions
            {
                HttpClient = http,
                Timeout = TimeSpan.FromMilliseconds(100),
            });

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.InspectAsync());
        Assert.Equal(HonuaFailureKind.Timeout, ex.FailureKind);
        Assert.Contains("Timeout (100 ms)", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RasterDataAdapter_StalledResponseBody_HonorsTheTimeoutOfItsHttpClient()
    {
        using var handler = new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.PartialContent)
        {
            Content = new StreamContent(new StallingStream()) { Headers = { ContentRange = new ContentRangeHeaderValue(0, 127, 1024) } },
            Headers = { ETag = new EntityTagHeaderValue("\"stall-v1\"") },
        });
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMilliseconds(100) };
        var source = new SpatialDataSource { DatasetId = "https://assets.example.com/dem.tif" };

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(
            () => new HonuaCogClient(http, Options.Create(new HonuaCogClientOptions { BaseAddress = new Uri("https://honua.example.com") })).GetRasterMetadataAsync(new RasterMetadataRequest { Source = source }));

        Assert.Contains("100 ms", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CogTileCodec_OverflowingTileDimensions_ThrowsByteLimitExceeded()
    {
        var level = CreateOverflowOverview(65_536);
        var metadata = CreateOverflowMetadata(level, bandCount: 1, pixelType: "uint8");

        var ex = Assert.Throws<HonuaCogException>(() =>
            Internal.CogTileCodec.DecodeTileBytes([], new Internal.CogTileDecodeSpec(metadata, level)));
        Assert.Equal("byte-limit-exceeded", ex.ErrorCode);
    }

    [Fact]
    public void CogWindowReader_OverflowingDecodedBudget_ThrowsByteLimitExceeded()
    {
        var level = CreateOverflowOverview(65_536);
        var metadata = CreateOverflowMetadata(level, bandCount: 4_096, pixelType: "float64");
        var plan = new Internal.CogWindowPlan
        {
            Overview = level,
            OutputWidth = 65_536,
            OutputHeight = 65_536,
            Locate = (column, row) => (column + 0.5, row + 0.5),
            Sampling = Internal.CogWindowSampling.Default,
            MaskTiles = [],
            Tiles = Enumerable.Range(0, 64)
                .Select(i => new Internal.CogTileSliceTarget { TileCol = i, TileRow = 0, Offset = 0, Length = 1 })
                .ToArray(),
        };

        var ex = Assert.Throws<HonuaCogException>(() =>
            Internal.CogWindowReader.ValidateDecodedBudget(plan, metadata, new HonuaCogTransferLimits()));
        Assert.Equal("byte-limit-exceeded", ex.ErrorCode);
    }

    private static CogOverviewLevel CreateOverflowOverview(int dim) => new()
    {
        Index = 0,
        Width = dim,
        Height = dim,
        TileWidth = dim,
        TileHeight = dim,
        TileOffsets = [],
        TileByteCounts = [],
    };

    private static CogMetadata CreateOverflowMetadata(CogOverviewLevel level, int bandCount, string pixelType) => new()
    {
        Width = level.Width,
        Height = level.Height,
        TileWidth = level.TileWidth,
        TileHeight = level.TileHeight,
        BandCount = bandCount,
        BitsPerSample = pixelType == "float64" ? 64 : 8,
        SampleFormat = pixelType == "float64" ? 3 : 1,
        PixelType = pixelType,
        Compression = pixelType == "float64" ? "NONE" : "DEFLATE",
        Predictor = 1,
        PhotometricInterpretation = 1,
        PlanarConfiguration = 1,
        Overviews = [level],
    };

    [Fact]
    public void CogTiffParser_ExcessiveTileDimension_ThrowsInvalidMetadata()
    {
        var cogBytes = SyntheticCogBuilder.Build(new SyntheticCogSpec
        {
            Width = 100_000,
            Height = 100_000,
            TileWidth = 100_000,
            TileHeight = 100_000,
            Tiles = [new byte[4]],
        });

        var ex = Assert.Throws<HonuaCogException>(() =>
            Internal.CogTiffParser.ParseIfdChain(cogBytes, cogBytes.Length, "\"v1\""));
        Assert.Equal("invalid-metadata", ex.ErrorCode);
    }

    [Fact]
    public void DefaultPrimaryHandler_ConfiguresNoRedirectNoCookiesAndPooledLifetime()
    {
        using var handler = HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler();
        if (!OperatingSystem.IsBrowser())
        {
            var sockets = Assert.IsType<SocketsHttpHandler>(handler);
            Assert.False(sockets.AllowAutoRedirect);
            Assert.False(sockets.UseCookies);
            Assert.Equal(TimeSpan.FromMinutes(2), sockets.PooledConnectionLifetime);
        }
    }

    private sealed class StallingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 128;
        public override long Position { get; set; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            return 0;
        }
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, HttpResponseMessage> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(send(request));
    }
}
