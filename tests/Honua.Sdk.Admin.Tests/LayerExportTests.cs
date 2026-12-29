// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;

namespace Honua.Sdk.Admin.Tests;

public sealed class LayerExportTests
{
    private static readonly DatasetJobPollOptions FastPoll = new()
    {
        PollInterval = TimeSpan.FromMilliseconds(5),
        Timeout = TimeSpan.FromSeconds(5),
    };

    [Fact]
    public async Task ExportLayerAsync_SyncDownload_BuildsQueryAndReturnsBoundedStream()
    {
        var tracker = new TrackingMemoryStream(Encoding.UTF8.GetBytes("id,name\n1,A\n"));
        var client = TestHelpers.CreateClient(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/v1/admin/services/city%20maps/layers/2/export", request.RequestUri!.AbsolutePath);
            var query = request.RequestUri.Query;
            Assert.Contains("format=csv", query);
            Assert.Contains("where=pop%20%3E%20100", query);
            Assert.Contains("bbox=-158.3%2C21.2%2C-157.6%2C21.7", query);
            Assert.Contains("outFields=id%2Cname", query);
            Assert.Contains("outSR=4326", query);

            return Task.FromResult(CreateStreamExportResponse(tracker, "text/csv", "\"../city_parcels.csv\""));
        });

        await using (var export = await client.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "city maps",
            LayerId = 2,
            Format = LayerExportFormats.Csv,
            Where = "pop > 100",
            BoundingBox = new LayerExportBoundingBox { XMin = -158.3, YMin = 21.2, XMax = -157.6, YMax = 21.7 },
            OutFields = ["id", "name"],
            OutputSrid = 4326,
        }))
        {
            Assert.False(export.IsQueued);
            Assert.Equal("text/csv", export.ContentType);
            Assert.Equal("city_parcels.csv", export.FileName);
            using var reader = new StreamReader(export.Content!, leaveOpen: true);
            Assert.Equal("id,name\n1,A\n", await reader.ReadToEndAsync());
        }

        Assert.True(tracker.IsDisposed);
    }

    [Fact]
    public async Task ExportLayerAsync_Accepted202_PollsAndDownloadsCompletedArtifact()
    {
        var polls = 0;
        var client = TestHelpers.CreateClient(request => RouteAsyncExportFlow(request, ref polls));

        await using var result = await client.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = 0,
            Format = LayerExportFormats.GeoParquet,
            PollOptions = FastPoll,
        });

        Assert.False(result.IsQueued);
        Assert.Equal("exp-99", result.AcceptedJob!.OperationId);
        Assert.Equal(LayerExportJobStatus.Completed, result.JobProgress!.Status);
        Assert.Equal(2, polls);
        using var reader = new StreamReader(result.Content!, leaveOpen: true);
        Assert.Equal("PAR1-payload", await reader.ReadToEndAsync());
    }

    private static Task<HttpResponseMessage> RouteAsyncExportFlow(HttpRequestMessage request, ref int polls)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/export", StringComparison.Ordinal))
        {
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                operationId = "exp-99",
                message = "Export queued for background processing.",
                totalFeatures = 75_000L,
                statusUrl = "/api/v1/admin/operations/exp-99",
            }, HttpStatusCode.Accepted));
        }

        if (path == "/api/v1/admin/operations/exp-99")
        {
            var status = polls++ == 0 ? 1 : 2;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "exp-99",
                format = "geoparquet",
                serviceName = "parcels",
                serviceLayerIndex = 0,
                status,
                totalFeatures = 75_000L,
                processedFeatures = status == 2 ? 75_000L : 20_000L,
                outputSizeBytes = status == 2 ? 12L : 0L,
                downloadUrl = status == 2 ? "https://downloads.example/exports/exp-99.parquet?sig=abc" : null,
            }));
        }

        Assert.Equal("https://downloads.example/exports/exp-99.parquet?sig=abc", request.RequestUri.AbsoluteUri);
        return Task.FromResult(CreateBytesResponse(Encoding.UTF8.GetBytes("PAR1-payload"), "application/vnd.apache.parquet"));
    }

    [Fact]
    public async Task ExportLayerAsync_Accepted202_ReturnsQueuedWhenWaitForCompletionFalse()
    {
        var calls = 0;
        var client = TestHelpers.CreateClient(_ =>
        {
            calls++;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                operationId = "exp-q",
                message = "Queued",
                totalFeatures = 60_000L,
                statusUrl = "/api/v1/admin/operations/exp-q",
            }, HttpStatusCode.Accepted));
        });

        await using var result = await client.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = 0,
            Format = LayerExportFormats.Shapefile,
            WaitForCompletion = false,
        });

        Assert.Equal(1, calls);
        Assert.True(result.IsQueued);
        Assert.Null(result.Content);
        Assert.Equal("exp-q", result.AcceptedJob!.OperationId);
        Assert.Equal(60_000L, result.AcceptedJob.TotalFeatures);
    }

    [Theory]
    [InlineData("{\"operationId\":")]
    [InlineData("null")]
    public async Task ExportLayerAsync_UnreadableAcceptance_MayHaveQueuedTheExport(string body)
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        }));

        var error = await Assert.ThrowsAnyAsync<HonuaHttpException>(() => client.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = 0,
            Format = LayerExportFormats.Shapefile,
        }));

        Assert.True(error.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task ExportLayerAsync_EnforcesDeclaredContentLengthAndStreamingByteCaps()
    {
        var declaredClient = TestHelpers.CreateClient(_ =>
            Task.FromResult(CreateBytesResponse(new byte[64], "text/csv")));

        await Assert.ThrowsAsync<HonuaAdminOperationException>(() => declaredClient.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = 0,
            Format = LayerExportFormats.Csv,
            MaxDownloadBytes = 32,
        }));

        var chunkedClient = TestHelpers.CreateClient(_ =>
            Task.FromResult(CreateChunkedBytesResponse(new byte[64])));

        await using var streamResult = await chunkedClient.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = 0,
            Format = LayerExportFormats.Csv,
            MaxDownloadBytes = 32,
        });

        await Assert.ThrowsAsync<HonuaAdminOperationException>(() => streamResult.Content!.CopyToAsync(Stream.Null));
    }

    [Theory]
    [InlineData(3, "Disk full")]
    [InlineData(4, null)]
    public async Task ExportLayerAsync_ThrowsOperationExceptionWhenAsyncJobFailsOrCancels(int terminalStatus, string? errorMessage)
    {
        var client = TestHelpers.CreateClient(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/export", StringComparison.Ordinal))
            {
                return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    operationId = "exp-bad",
                    message = "Queued",
                    totalFeatures = 80_000L,
                    statusUrl = "/api/v1/admin/operations/exp-bad",
                }, HttpStatusCode.Accepted));
            }

            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "exp-bad",
                format = "gpkg",
                serviceName = "parcels",
                serviceLayerIndex = 0,
                status = terminalStatus,
                errorMessage,
            }));
        });

        var ex = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = 0,
            Format = LayerExportFormats.GeoPackage,
            PollOptions = FastPoll,
        }));

        if (errorMessage is not null)
        {
            Assert.Contains(errorMessage, ex.Message);
        }
    }

    [Fact]
    public async Task ExportLayerAsync_RejectsCrossOriginStatusUrlAndInvalidDownloadScheme()
    {
        var crossOriginClient = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
        {
            operationId = "exp-1",
            message = "Queued",
            totalFeatures = 60_000L,
            statusUrl = "https://attacker.example/api/v1/admin/operations/exp-1",
        }, HttpStatusCode.Accepted)));

        await Assert.ThrowsAsync<HonuaAdminOperationException>(() => crossOriginClient.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = 0,
            Format = LayerExportFormats.Csv,
            PollOptions = FastPoll,
        }));

        var badSchemeClient = TestHelpers.CreateClient(_ => throw new InvalidOperationException("Should not send"));
        await Assert.ThrowsAsync<HonuaAdminOperationException>(() => badSchemeClient.DownloadExportArtifactAsync(new Uri("file:///etc/passwd")));
    }

    [Fact]
    public async Task GetWaitCancelAndDownloadExportOperations_WorkEndToEnd()
    {
        var client = TestHelpers.CreateClient(RouteExportOperations);

        var status = await client.WaitForExportJobAsync("op 1", FastPoll);
        Assert.Equal(LayerExportJobStatus.Completed, status.Status);

        var cancelled = await client.CancelExportJobAsync("op 1");
        Assert.Equal("op 1", cancelled.OperationId);

        await using var download = await client.DownloadExportArtifactAsync(new Uri("/downloads/op1.csv", UriKind.Relative), maxDownloadBytes: 1024);
        using var reader = new StreamReader(download.Content!, leaveOpen: true);
        Assert.Equal("a,b\n", await reader.ReadToEndAsync());
    }

    private static Task<HttpResponseMessage> RouteExportOperations(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (request.Method == HttpMethod.Get && path == "/api/v1/admin/operations/op%201")
        {
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "op 1",
                format = "csv",
                serviceName = "svc",
                serviceLayerIndex = 0,
                status = "Completed",
                downloadUrl = "/downloads/op1.csv",
            }));
        }

        if (request.Method == HttpMethod.Post && path == "/api/v1/admin/operations/op%201/cancel")
        {
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new { operationId = "op 1", message = "Cancellation requested", type = 6 }));
        }

        if (request.Method == HttpMethod.Get && path == "/downloads/op1.csv")
        {
            return Task.FromResult(CreateTextResponse("a,b\n", "text/csv"));
        }

        throw new InvalidOperationException($"Unexpected: {request.Method} {path}");
    }

    [Fact]
    public async Task ExportLayerAsync_PreservesHttpErrorsAndValidatesInputs()
    {
        var errorClient = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateErrorResponse(HttpStatusCode.BadRequest, "Invalid export format")));
        var apiEx = await Assert.ThrowsAsync<HonuaAdminApiException>(() => errorClient.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = 0,
            Format = "invalid",
        }));
        Assert.Equal(HttpStatusCode.BadRequest, apiEx.StatusCode);
        Assert.NotNull(apiEx.FailureReceipt);

        var unusedClient = TestHelpers.CreateClient(_ => throw new InvalidOperationException("Should not send"));
        await Assert.ThrowsAsync<ArgumentNullException>(() => unusedClient.ExportLayerAsync(null!));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => unusedClient.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = -1,
            Format = LayerExportFormats.Csv,
        }));
        await Assert.ThrowsAsync<ArgumentException>(() => unusedClient.ExportLayerAsync(new LayerExportRequest
        {
            ServiceName = "parcels",
            LayerId = 0,
            Format = LayerExportFormats.Csv,
            BoundingBox = new LayerExportBoundingBox { XMin = 10, YMin = 0, XMax = 5, YMax = 10 },
        }));
    }

    private static HttpResponseMessage CreateStreamExportResponse(Stream content, string mediaType, string fileName)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(content) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = fileName };
        return response;
    }

    private static HttpResponseMessage CreateBytesResponse(byte[] bytes, string mediaType)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return response;
    }

    private static HttpResponseMessage CreateChunkedBytesResponse(byte[] bytes)
        => new(HttpStatusCode.OK) { Content = new UnknownLengthStreamContent(bytes) };

    private static HttpResponseMessage CreateTextResponse(string text, string mediaType)
        => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, mediaType) };

    private sealed class TrackingMemoryStream(byte[] bytes) : MemoryStream(bytes)
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class UnknownLengthStreamContent(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => stream.WriteAsync(bytes, 0, bytes.Length);

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }
}
