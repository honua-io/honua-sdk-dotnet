// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using Apache.Arrow;
using Apache.Arrow.Ipc;
using Apache.Arrow.Types;
using Honua.Sdk.Arrow;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;
using Xunit;

namespace Honua.Sdk.Arrow.Tests;

public sealed class HonuaArrowStreamTests
{
    [Fact]
    public async Task ReadArrowBatchesAsync_DecodesIpcStream_FromNonSeekableStream()
    {
        var bytes = await BuildArrowIpcStreamBytesAsync();
        using var nonSeekable = new NonSeekableMemoryStream(bytes);

        var batches = await HonuaArrowStreamReader.ReadAllArrowBatchesAsync(nonSeekable);
        Assert.Equal(2, batches.Count);

        using (batches[0])
        using (batches[1])
        {
            Assert.Equal(2, batches[0].Length);
            Assert.Equal(1, batches[1].Length);
            var ids = Assert.IsType<Int64Array>(batches[0].Column("objectid"));
            Assert.Equal(10L, ids.GetValue(0));
            Assert.Equal(20L, ids.GetValue(1));
        }
    }

    [Fact]
    public async Task ReadArrowBatchesAsync_DecodesIpcFile_FromNonSeekableStream()
    {
        var bytes = await BuildArrowIpcFileBytesAsync();
        using var nonSeekable = new NonSeekableMemoryStream(bytes);

        var batches = await HonuaArrowStreamReader.ReadAllArrowBatchesAsync(nonSeekable);
        Assert.Single(batches);

        using (batches[0])
        {
            Assert.Equal(2, batches[0].Length);
            var names = Assert.IsType<StringArray>(batches[0].Column("name"));
            Assert.Equal("Alpha", names.GetString(0));
            Assert.Equal("Beta", names.GetString(1));
        }
    }

    [Fact]
    public async Task ReadArrowBatchesAsync_NonSeekableIpcFileExceedingMaxBytes_ThrowsInvalidDataException()
    {
        var bytes = await BuildArrowIpcFileBytesAsync();
        using var nonSeekable = new NonSeekableMemoryStream(bytes);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            HonuaArrowStreamReader.ReadAllArrowBatchesAsync(nonSeekable, maxBytes: bytes.Length - 1));
    }

    [Fact]
    public async Task ReadArrowBatchesAsync_NonSeekableIpcFileAtExactMaxBytes_Succeeds()
    {
        var bytes = await BuildArrowIpcFileBytesAsync();
        using var nonSeekable = new NonSeekableMemoryStream(bytes);

        var batches = await HonuaArrowStreamReader.ReadAllArrowBatchesAsync(nonSeekable, maxBytes: bytes.Length);
        Assert.Single(batches);
        batches[0].Dispose();
    }

    [Fact]
    public void ReadArrowBatchesAsync_NonPositiveMaxBytes_ThrowsArgumentOutOfRangeException()
    {
        using var stream = new MemoryStream();
        Assert.Throws<ArgumentOutOfRangeException>(() => HonuaArrowStreamReader.ReadArrowBatchesAsync(stream, maxBytes: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => HonuaArrowStreamReader.ReadArrowBatchesAsync(stream, maxBytes: -10));
    }

    [Fact]
    public async Task GetItemsArrowBatchesAsync_StreamsOgcArrowEndpoint()
    {
        var payload = await BuildArrowIpcStreamBytesAsync();
        var emptyPage = await BuildArrowIpcStreamBytesAsync(isEmpty: true);
        Uri? requestedUri = null;

        var handler = new StubHandler(request =>
        {
            requestedUri = request.RequestUri;
            var content = new ByteArrayContent(requestedUri!.Query.Contains("offset=3", StringComparison.Ordinal) ? emptyPage : payload);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.apache.arrow.stream");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaOgcFeaturesClient(http);

        var rowCount = 0;
        await foreach (var batch in client.GetItemsArrowBatchesAsync("parcels", new OgcItemsParams { Limit = 50 }))
        {
            using (batch)
            {
                rowCount += batch.Length;
            }
        }

        Assert.Equal(3, rowCount);
        Assert.NotNull(requestedUri);
        Assert.Contains("f=arrow", requestedUri!.Query, StringComparison.Ordinal);
        Assert.Contains("limit=50", requestedUri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueryArrowBatchesAsync_StreamsGeoServicesArrowEndpoint()
    {
        var payload = await BuildArrowIpcStreamBytesAsync();
        var emptyPage = await BuildArrowIpcStreamBytesAsync(isEmpty: true);
        Uri? requestedUri = null;

        var handler = new StubHandler(request =>
        {
            requestedUri = request.RequestUri;
            var isPastTheLastRow = requestedUri!.Query.Contains("resultOffset=3", StringComparison.Ordinal);
            var content = new ByteArrayContent(isPastTheLastRow ? emptyPage : payload);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.apache.arrow.stream");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaFeatureServerClient(http);

        var rowCount = 0;
        await foreach (var batch in client.QueryArrowBatchesAsync(new FeatureServerArrowQuery
        {
            ServiceId = "parcels",
            LayerId = 0,
            Query = new FeatureServerQueryParams { Where = "status = 'active'" }
        }))
        {
            using (batch)
            {
                rowCount += batch.Length;
            }
        }

        Assert.Equal(3, rowCount);
        Assert.NotNull(requestedUri);
        Assert.Contains("f=arrow", requestedUri!.Query, StringComparison.Ordinal);
    }

    private static Schema CreateSchema()
        => new Schema.Builder()
            .Field(new Field("objectid", Int64Type.Default, nullable: false))
            .Field(new Field("name", StringType.Default, nullable: false))
            .Build();

    private static RecordBatch BuildBatch(Schema schema, long[] ids, string[] names)
    {
        var idBuilder = new Int64Array.Builder();
        foreach (var id in ids)
        {
            idBuilder.Append(id);
        }

        var nameBuilder = new StringArray.Builder();
        foreach (var name in names)
        {
            nameBuilder.Append(name);
        }

        return new RecordBatch(schema, [idBuilder.Build(), nameBuilder.Build()], ids.Length);
    }

    private static async Task<byte[]> BuildArrowIpcStreamBytesAsync(bool isEmpty = false)
    {
        var schema = CreateSchema();
        using var output = new MemoryStream();
        using (var writer = new ArrowStreamWriter(output, schema, leaveOpen: true))
        {
            using var first = BuildBatch(schema, [10L, 20L], ["Alpha", "Beta"]);
            using var second = BuildBatch(schema, [30L], ["Gamma"]);
            await writer.WriteStartAsync();
            if (!isEmpty)
            {
                await writer.WriteRecordBatchAsync(first);
                await writer.WriteRecordBatchAsync(second);
            }

            await writer.WriteEndAsync();
        }

        return output.ToArray();
    }

    private static async Task<byte[]> BuildArrowIpcFileBytesAsync()
    {
        var schema = CreateSchema();
        using var output = new MemoryStream();
        using (var writer = new ArrowFileWriter(output, schema, leaveOpen: true))
        {
            using var batch = BuildBatch(schema, [10L, 20L], ["Alpha", "Beta"]);
            await writer.WriteRecordBatchAsync(batch);
            await writer.WriteEndAsync();
        }

        return output.ToArray();
    }

    private sealed class NonSeekableMemoryStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data, writable: false);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _inner.ReadAsync(buffer, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
