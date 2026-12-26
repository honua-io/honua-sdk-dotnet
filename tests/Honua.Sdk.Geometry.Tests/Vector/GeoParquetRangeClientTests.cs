// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.Testing;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class GeoParquetRangeClientTests
{
    private static readonly Uri SignedUri = new("https://assets.example.com/data/parcels.parquet?sig=abc123&exp=9999999999");

    [Fact]
    public async Task OpenAndQuery_UsesRangeRequestsPreservesSignedQueryAndProjectsColumns()
    {
        var bytes = CorpusFile.Get("none.parquet").ReadBytes();
        var handler = new RangeStubHandler(bytes, "\"v1\"");
        using var http = new HttpClient(handler);

        var session = await GeoParquetRangeSession.OpenAsync(SignedUri, http);
        Assert.Equal(bytes.Length, session.TotalFileBytes);
        Assert.Equal(2, session.RequestsSent);
        Assert.True(session.BytesFetched < bytes.Length);
        Assert.All(handler.RequestUris, uri => Assert.Equal(SignedUri.Query, uri.Query));

        var primaryGeom = session.Metadata.Geo!.PrimaryColumn;
        var firstAttr = session.Metadata.Columns.First(c => c.Name != primaryGeom).Name;
        var result = await session.QueryAsync(columns: [firstAttr]);

        Assert.Equal(session.Metadata.RowCount, result.Features.Count);
        Assert.True(session.BytesFetched < bytes.Length);
        Assert.All(handler.RequestUris, uri => Assert.Equal(SignedUri.Query, uri.Query));
    }

    [Fact]
    public async Task Query_WhenRemoteFileReplaced_ThrowsInvalidOperationException()
    {
        var bytes = CorpusFile.Get("none.parquet").ReadBytes();
        var handler = new RangeStubHandler(bytes, "\"v1\"");
        using var http = new HttpClient(handler);

        var session = await GeoParquetRangeSession.OpenAsync(SignedUri, http);
        handler.CurrentETag = "\"v2\"";

        await Assert.ThrowsAsync<InvalidOperationException>(() => session.QueryAsync());
    }

    [Fact]
    public async Task Query_WhenServerChangesTotalLength_ThrowsInvalidOperationException()
    {
        var bytes = CorpusFile.Get("none.parquet").ReadBytes();
        var handler = new RangeStubHandler(bytes, "\"v1\"");
        using var http = new HttpClient(handler);

        var session = await GeoParquetRangeSession.OpenAsync(SignedUri, http);
        handler.ReportedTotalLength = bytes.Length + 10;

        await Assert.ThrowsAsync<InvalidOperationException>(() => session.QueryAsync());
    }

    private sealed class RangeStubHandler(byte[] data, string initialETag) : HttpMessageHandler
    {
        public string CurrentETag { get; set; } = initialETag;
        public long ReportedTotalLength { get; set; } = data.Length;
        public List<Uri> RequestUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUris.Add(request.RequestUri!);
            if (request.Headers.IfMatch.Any(tag => tag.ToString() != CurrentETag))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PreconditionFailed));
            }

            var item = request.Headers.Range!.Ranges.Single();
            var start = item.From.HasValue ? item.From.Value : data.Length - item.To!.Value;
            var end = item.From.HasValue ? item.To!.Value : data.Length - 1;
            var slice = data[(int)start..((int)end + 1)];
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent)
            {
                Content = new ByteArrayContent(slice),
            };
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(start, end, ReportedTotalLength);
            response.Headers.ETag = EntityTagHeaderValue.Parse(CurrentETag);
            return Task.FromResult(response);
        }
    }
}
