// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Apache.Arrow;
using Apache.Arrow.Ipc;
using Apache.Arrow.Types;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;
using Xunit;

namespace Honua.Sdk.Arrow.Tests;

public sealed partial class FeatureServerArrowPagingTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(10)]
    public async Task QueryArrowBatchesAsync_ReadsEveryPage(int rowCount)
    {
        using var layer = new ArrowLayer(rowCount, pageSize: 4);

        Assert.Equal(Ids(0, rowCount), await ReadIdsAsync(layer));
    }

    [Fact]
    public async Task QueryArrowBatchesAsync_KeepsTheRequestedOffsetAndPageSize()
    {
        using var layer = new ArrowLayer(rowCount: 10, pageSize: 4);

        var ids = await ReadIdsAsync(layer, new FeatureServerQueryParams { ResultOffset = 3, ResultRecordCount = 2 });

        Assert.Equal(Ids(3, 7), ids);
        Assert.Equal([3, 5, 7, 9, 10], layer.Offsets);
    }

    [Fact]
    public async Task QueryArrowBatchesAsync_MaxPages_StopsThere()
    {
        using var layer = new ArrowLayer(rowCount: 10, pageSize: 4);

        Assert.Equal(Ids(0, 8), await ReadIdsAsync(layer, new FeatureServerQueryParams { MaxPages = 2 }));
        Assert.Equal([0, 4], layer.Offsets);
    }

    [Fact]
    public async Task Batches_CanBeReadTwice()
    {
        using var layer = new ArrowLayer(rowCount: 10, pageSize: 4);
        using var http = new HttpClient(layer, disposeHandler: false) { BaseAddress = new Uri("https://example.test") };
        IAsyncEnumerable<RecordBatch>[] results =
        [
            new HonuaFeatureServerClient(http).QueryArrowBatchesAsync("parcels", 0),
            new HonuaOgcFeaturesClient(http).GetItemsArrowBatchesAsync("parcels", new OgcItemsParams { Offset = 0 }),
        ];

        foreach (var batches in results)
        {
            Assert.Equal((10, 10), (await CountRowsAsync(batches), await CountRowsAsync(batches)));
        }
    }

    private static async Task<int> CountRowsAsync(IAsyncEnumerable<RecordBatch> batches)
    {
        var rowCount = 0;
        await foreach (var batch in batches)
        {
            using (batch)
            {
                rowCount += batch.Length;
            }
        }

        return rowCount;
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("*", null)]
    [InlineData("*", true)]
    [InlineData("category", true)]
    public async Task QueryArrowBatchesAsync_SourceIgnoresTheOffset_Throws(string? outFields, bool? distinct)
    {
        using var layer = new ArrowLayer(rowCount: 10, pageSize: 4) { IgnoresOffset = true };

        await Assert.ThrowsAsync<HonuaHttpException>(
            () => ReadIdsAsync(layer, new FeatureServerQueryParams { OutFields = outFields, ReturnDistinctValues = distinct, MaxPages = 5 }));
        Assert.Equal(2, layer.Offsets.Count);
    }

    [Fact]
    public async Task QueryArrowBatchesAsync_EqualPagesOfChosenFields_AreKept()
    {
        using var layer = new ArrowLayer(rowCount: 8, pageSize: 4) { HasEqualRows = true };

        var ids = await ReadIdsAsync(layer, new FeatureServerQueryParams { OutFields = "category" });

        Assert.Equal(8, ids.Count);
    }

    [Fact]
    public async Task QueryArrowBatchesAsync_PagesThatDifferOnlyInTheirDictionary_AreKept()
    {
        using var layer = new ArrowLayer(rowCount: 8, pageSize: 4) { EncodesIdsAsDictionary = true };
        using var http = new HttpClient(layer, disposeHandler: false) { BaseAddress = new Uri("https://example.test") };
        var rowCount = 0;

        await foreach (var batch in new HonuaFeatureServerClient(http).QueryArrowBatchesAsync("parcels", 0))
        {
            using (batch)
            {
                rowCount += batch.Length;
            }
        }

        Assert.Equal(8, rowCount);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, 0)]
    [InlineData(10, 3)]
    public async Task GetItemsArrowBatchesAsync_ReadsEveryPage(int rowCount, int offset)
    {
        using var layer = new ArrowLayer(rowCount, pageSize: 4);

        Assert.Equal(Ids(offset, rowCount - offset), await ReadItemIdsAsync(layer, new OgcItemsParams { Offset = offset }));
    }

    [Fact]
    public async Task GetItemsArrowBatchesAsync_MaxPages_StopsThere()
    {
        using var layer = new ArrowLayer(rowCount: 10, pageSize: 4);

        Assert.Equal(Ids(0, 8), await ReadItemIdsAsync(layer, new OgcItemsParams { Offset = 0, MaxPages = 2 }));
    }

    [Fact]
    public async Task GetItemsArrowBatchesAsync_SourceIgnoresTheOffset_Throws()
    {
        using var layer = new ArrowLayer(rowCount: 10, pageSize: 4) { IgnoresOffset = true };

        await Assert.ThrowsAsync<HonuaHttpException>(() => ReadItemIdsAsync(layer, new OgcItemsParams { Offset = 0, MaxPages = 5 }));
        Assert.Equal(2, layer.Offsets.Count);
    }

    private static async Task<List<long>> ReadItemIdsAsync(ArrowLayer layer, OgcItemsParams query)
    {
        using var http = new HttpClient(layer, disposeHandler: false) { BaseAddress = new Uri("https://example.test") };
        var ids = new List<long>();
        await foreach (var batch in new HonuaOgcFeaturesClient(http).GetItemsArrowBatchesAsync("parcels", query))
        {
            using (batch)
            {
                ids.AddRange(((Int64Array)batch.Column(0)).Values.ToArray());
            }
        }

        return ids;
    }

    private static IEnumerable<long> Ids(int first, int count) => Enumerable.Range(first, count).Select(id => (long)id);

    private static async Task<List<long>> ReadIdsAsync(ArrowLayer layer, FeatureServerQueryParams? query = null)
    {
        using var http = new HttpClient(layer, disposeHandler: false) { BaseAddress = new Uri("https://example.test") };
        var request = new FeatureServerArrowQuery { ServiceId = "parcels", LayerId = 0, Query = query };
        var ids = new List<long>();
        await foreach (var batch in new HonuaFeatureServerClient(http).QueryArrowBatchesAsync(request))
        {
            using (batch)
            {
                ids.AddRange(((Int64Array)batch.Column(0)).Values.ToArray());
            }
        }

        return ids;
    }

    /// <summary>Serves rows numbered from zero, one page for each request.</summary>
    private sealed partial class ArrowLayer(int rowCount, int pageSize) : HttpMessageHandler
    {
        public List<int> Offsets { get; } = [];

        public bool IgnoresOffset { get; init; }

        public bool HasEqualRows { get; init; }

        public bool EncodesIdsAsDictionary { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var query = request.RequestUri!.Query;
            var offset = Read(OffsetPattern(), query)
                ?? throw new InvalidOperationException("A result larger than one page needs an offset.");
            Offsets.Add(offset);
            var first = IgnoresOffset ? 0 : offset;
            var count = Math.Clamp(rowCount - first, 0, Math.Min(pageSize, Read(CountPattern(), query) ?? pageSize));
            var ids = HasEqualRows ? Enumerable.Repeat(1L, count) : Ids(first, count);
            var payload = EncodesIdsAsDictionary ? await WriteDictionaryAsync(ids.ToArray()) : await WriteAsync(ids.ToArray());
            var content = new ByteArrayContent(payload);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.apache.arrow.stream");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }

        private static async Task<byte[]> WriteAsync(long[] ids)
        {
            var schema = new Schema.Builder().Field(new Field("objectid", Int64Type.Default, nullable: false)).Build();
            using var output = new MemoryStream();
            using (var writer = new ArrowStreamWriter(output, schema, leaveOpen: true))
            {
                await writer.WriteStartAsync();
                foreach (var rows in ids.Chunk(3))
                {
                    using var batch = new RecordBatch(schema, [new Int64Array.Builder().AppendRange(rows).Build()], rows.Length);
                    await writer.WriteRecordBatchAsync(batch);
                }

                await writer.WriteEndAsync();
            }

            return output.ToArray();
        }

        private static async Task<byte[]> WriteDictionaryAsync(long[] ids)
        {
            var type = new DictionaryType(Int32Type.Default, Int64Type.Default, ordered: false);
            var schema = new Schema.Builder().Field(new Field("objectid", type, nullable: false)).Build();
            var indices = new Int32Array.Builder().AppendRange(Enumerable.Range(0, ids.Length)).Build();
            using var batch = new RecordBatch(
                schema, [new DictionaryArray(type, indices, new Int64Array.Builder().AppendRange(ids).Build())], ids.Length);
            using var output = new MemoryStream();
            using (var writer = new ArrowStreamWriter(output, schema, leaveOpen: true))
            {
                await writer.WriteRecordBatchAsync(batch);
                await writer.WriteEndAsync();
            }

            return output.ToArray();
        }

        private static int? Read(Regex pattern, string query)
            => pattern.Match(query) is { Success: true } match ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;

        [GeneratedRegex(@"(?:resultO|[?&]o)ffset=(\d+)")]
        private static partial Regex OffsetPattern();

        [GeneratedRegex(@"resultRecordCount=(\d+)")]
        private static partial Regex CountPattern();
    }
}
