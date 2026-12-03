// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Apache.Arrow;
using Apache.Arrow.Ipc;
using Apache.Arrow.Types;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Exceptions;
using Xunit;

namespace Honua.Sdk.Arrow.Tests;

public sealed class HonuaArrowEdgeCaseTests
{
    [Fact]
    public async Task ReadArrowBatchesAsync_EmptyStream_YieldsZeroBatches()
    {
        using var empty = new MemoryStream();
        var batches = await HonuaArrowStreamReader.ReadAllArrowBatchesAsync(empty);
        Assert.Empty(batches);
    }

    [Fact]
    public async Task ReadArrowBatchesAsync_SeekableIpcFile_DecodesDirectly()
    {
        var schema = new Schema.Builder()
            .Field(new Field("id", Int64Type.Default, nullable: false))
            .Build();
        using var output = new MemoryStream();
        using (var writer = new ArrowFileWriter(output, schema, leaveOpen: true))
        {
            var idBuilder = new Int64Array.Builder();
            idBuilder.Append(99L);
            using var batch = new RecordBatch(schema, [idBuilder.Build()], 1);
            await writer.WriteRecordBatchAsync(batch);
            await writer.WriteEndAsync();
        }

        output.Position = 0;
        var batches = await HonuaArrowStreamReader.ReadAllArrowBatchesAsync(output);
        var only = Assert.Single(batches);
        using (only)
        {
            Assert.Equal(99L, Assert.IsType<Int64Array>(only.Column("id")).GetValue(0));
        }
    }

    [Fact]
    public async Task ReadArrowBatchesAsync_CorruptPayload_Throws()
    {
        var garbage = Encoding.UTF8.GetBytes("not-an-arrow-stream-payload");
        using var ms = new MemoryStream(garbage);
        await Assert.ThrowsAnyAsync<Exception>(() => HonuaArrowStreamReader.ReadAllArrowBatchesAsync(ms));
    }

    [Fact]
    public async Task ReadArrowBatchesAsync_CancellationTokenCanceled_ThrowsOperationCanceled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var ms = new MemoryStream([1, 2, 3, 4]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            HonuaArrowStreamReader.ReadAllArrowBatchesAsync(ms, cancellationToken: cts.Token));
    }

    [Fact]
    public async Task OgcArrowEndpoint_HttpError_ThrowsHonuaOgcFeaturesException()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"title":"Bad Request","detail":"Invalid filter"}""", Encoding.UTF8, "application/problem+json"),
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaOgcFeaturesClient(http);

        var ex = await Assert.ThrowsAsync<HonuaOgcFeaturesException>(async () =>
        {
            await foreach (var batch in client.GetItemsArrowBatchesAsync("parcels"))
            {
                batch.Dispose();
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
    }

    [Fact]
    public async Task GeoServicesArrowEndpoint_HttpError_ThrowsHonuaFeatureServerException()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("""{"error":{"code":404,"message":"Layer not found"}}""", Encoding.UTF8, "application/json"),
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaFeatureServerClient(http);

        await Assert.ThrowsAsync<HonuaFeatureServerException>(async () =>
        {
            await foreach (var batch in client.QueryArrowBatchesAsync(new FeatureServerArrowQuery
            {
                ServiceId = "parcels",
                LayerId = 99,
            }))
            {
                batch.Dispose();
            }
        });
    }

    [Fact]
    public async Task NullArguments_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => HonuaArrowStreamReader.ReadArrowBatchesAsync(null!));

        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var ogcClient = new HonuaOgcFeaturesClient(http);
        var fsClient = new HonuaFeatureServerClient(http);

        await Assert.ThrowsAnyAsync<ArgumentException>(async () =>
        {
            await foreach (var batch in ogcClient.GetItemsArrowBatchesAsync(null!))
            {
                batch.Dispose();
            }
        });

        await Assert.ThrowsAsync<ArgumentNullException>(async () =>
        {
            await foreach (var batch in fsClient.QueryArrowBatchesAsync(null!))
            {
                batch.Dispose();
            }
        });
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
