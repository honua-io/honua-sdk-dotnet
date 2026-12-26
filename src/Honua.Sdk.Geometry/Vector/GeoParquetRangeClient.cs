// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Geometry.Vector.Internal;
using NetTopologySuite;
using NetTopologySuite.IO;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>Opens remote GeoParquet files over HTTP Range requests to inspect metadata and fetch only required column chunks.</summary>
public sealed class GeoParquetRangeSession
{
    private const long DefaultMaxRangeBytes = BoundedHttpContentReader.DefaultMaxResponseBytes;
    private const int TrailerLength = 8;

    private readonly Uri _uri;
    private readonly HttpClient _http;
    private readonly ParsedParquetFooter _footer;
    private readonly string? _etag;
    private readonly long _maxRangeBytes;
    private long _bytesFetched;
    private int _requestsSent;

    private GeoParquetRangeSession(SessionInit init)
    {
        _uri = init.Uri;
        _http = init.Http;
        _footer = init.Footer;
        _etag = init.ETag;
        TotalFileBytes = init.TotalFileBytes;
        _maxRangeBytes = init.MaxRangeBytes;
    }

    private readonly record struct SessionInit(
        Uri Uri,
        HttpClient Http,
        ParsedParquetFooter Footer,
        string? ETag,
        long TotalFileBytes,
        long MaxRangeBytes);

    /// <summary>Total byte length reported by the remote server.</summary>
    public long TotalFileBytes { get; }

    /// <summary>Parsed GeoParquet schema and <c>geo</c> metadata from the file footer.</summary>
    public GeoParquetFileMetadata Metadata => _footer.Metadata;

    /// <summary>Cumulative payload bytes fetched via HTTP Range requests on this session.</summary>
    public long BytesFetched => Interlocked.Read(ref _bytesFetched);

    /// <summary>Cumulative HTTP Range requests issued by this session.</summary>
    public int RequestsSent => Volatile.Read(ref _requestsSent);

    /// <summary>Opens a remote GeoParquet file by reading only its 8-byte trailer and Thrift footer.</summary>
    public static async Task<GeoParquetRangeSession> OpenAsync(
        Uri uri,
        HttpClient httpClient,
        long maxRangeBytes = DefaultMaxRangeBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRangeBytes);
        if (!uri.IsAbsoluteUri || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("GeoParquet range URI must be an absolute HTTP or HTTPS URI.", nameof(uri));
        }

        var trailerReply = await FetchSuffixRangeAsync(uri, httpClient, TrailerLength, cancellationToken).ConfigureAwait(false);
        var footerLength = ParquetThriftFooterParser.ReadFooterLengthFromTrailer(trailerReply.Bytes);
        if (footerLength > trailerReply.TotalLength - 12 || footerLength > maxRangeBytes)
        {
            throw new InvalidDataException($"Invalid Parquet footer length: {footerLength}.");
        }

        var footerStart = trailerReply.TotalLength - TrailerLength - footerLength;
        var footerEnd = footerStart + footerLength - 1;
        var footerReply = await FetchRangeAsync(
            new RangeFetch(uri, httpClient, footerStart, footerEnd, trailerReply.ETag, maxRangeBytes),
            trailerReply.TotalLength,
            cancellationToken).ConfigureAwait(false);

        var session = new GeoParquetRangeSession(new SessionInit(
            uri,
            httpClient,
            ParquetThriftFooterParser.ParseFooterPayload(footerReply.Bytes),
            trailerReply.ETag ?? footerReply.ETag,
            trailerReply.TotalLength,
            maxRangeBytes));
        session.RecordFetch(trailerReply.Bytes.Length + footerReply.Bytes.Length, requests: 2);
        return session;
    }

    /// <summary>Reads only the column chunks required by <paramref name="query"/> and optional <paramref name="columns"/> projection, applying filtering/paging.</summary>
    public async Task<VectorPayloadFeatureSet> QueryAsync(
        VectorPayloadQuery? query = null,
        IReadOnlyList<string>? columns = null,
        CancellationToken cancellationToken = default)
    {
        var primaryName = Metadata.Geo?.PrimaryColumn;
        GeoParquetColumnMetadata? primaryMeta = null;
        if (primaryName is not null && Metadata.Geo is { } geo)
        {
            geo.Columns.TryGetValue(primaryName, out primaryMeta);
        }

        var schemaByName = Metadata.Columns.ToDictionary(static c => c.Name, StringComparer.Ordinal);
        var neededColumns = ResolveNeededColumns(query, columns, primaryName, Metadata.Columns);
        var plan = new GeoParquetVectorPayloadReader.RowGroupDecodePlan(
            schemaByName,
            primaryName,
            primaryMeta,
            GeoParquetVectorPayloadReader.FileSridOf(primaryMeta),
            new WKBReader(NtsGeometryServices.Instance),
            (int)Math.Min(_maxRangeBytes, int.MaxValue));

        var features = new List<VectorPayloadFeature>();
        foreach (var rowGroup in _footer.RowGroups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            features.AddRange(await DecodeRowGroupAsync(rowGroup, neededColumns, plan, cancellationToken).ConfigureAwait(false));
        }

        return new VectorPayloadFeatureSet
        {
            Format = VectorPayloadFormat.GeoParquet,
            Features = features,
            NumberMatched = Metadata.RowCount,
            NumberReturned = features.Count,
            Extent = primaryMeta?.BoundingBox,
            Crs = primaryMeta?.Crs,
        }.ApplyQuery(query, new FileColumns(Metadata.Columns.Where(column => column.Name != primaryName).Select(GeoParquetVectorPayloadReader.DescribeColumn)));
    }

    private async Task<List<VectorPayloadFeature>> DecodeRowGroupAsync(
        ParquetRowGroupMeta rowGroup,
        HashSet<string>? neededColumns,
        GeoParquetVectorPayloadReader.RowGroupDecodePlan plan,
        CancellationToken cancellationToken)
    {
        var rowCount = checked((int)rowGroup.NumRows);
        if (rowCount == 0)
        {
            return [];
        }

        var decoded = new Dictionary<string, object?[]>(StringComparer.Ordinal);
        foreach (var chunk in rowGroup.Columns)
        {
            if (neededColumns is not null && !neededColumns.Contains(chunk.ColumnName))
            {
                continue;
            }

            if (chunk.TotalCompressedSize <= 0 || chunk.TotalCompressedSize > _maxRangeBytes)
            {
                throw new InvalidDataException($"Parquet column chunk '{chunk.ColumnName}' size ({chunk.TotalCompressedSize} bytes) exceeds limit of {_maxRangeBytes} bytes.");
            }

            var start = chunk.DictionaryPageOffset.HasValue && chunk.DictionaryPageOffset.Value < chunk.DataPageOffset
                ? chunk.DictionaryPageOffset.Value
                : chunk.DataPageOffset;
            var end = checked(start + chunk.TotalCompressedSize - 1);
            var reply = await FetchRangeAsync(
                new RangeFetch(_uri, _http, start, end, _etag, _maxRangeBytes),
                TotalFileBytes,
                cancellationToken).ConfigureAwait(false);
            RecordFetch(reply.Bytes.Length, requests: 1);

            var rebased = chunk with
            {
                DataPageOffset = chunk.DataPageOffset - start,
                DictionaryPageOffset = chunk.DictionaryPageOffset is { } d ? d - start : null,
            };
            plan.SchemaByName.TryGetValue(chunk.ColumnName, out var schemaCol);
            decoded[chunk.ColumnName] = ParquetPageDecoder.DecodeColumnChunk(
                reply.Bytes,
                new ParquetColumnDecodeContext(rebased, rowCount, schemaCol, plan.MaxPageBytes));
        }

        var rows = new List<VectorPayloadFeature>(rowCount);
        for (var r = 0; r < rowCount; r++)
        {
            rows.Add(GeoParquetVectorPayloadReader.BuildFeatureRow(decoded, r, plan));
        }

        return rows;
    }

    private static HashSet<string>? ResolveNeededColumns(
        VectorPayloadQuery? query,
        IReadOnlyList<string>? columns,
        string? primaryColumn,
        IReadOnlyList<ParquetSchemaColumn> allColumns)
    {
        if (columns is not { Count: > 0 }
            || !string.IsNullOrWhiteSpace(query?.Where)
            || !string.IsNullOrWhiteSpace(query?.OrderBy))
        {
            return null;
        }

        var needed = new HashSet<string>(columns, StringComparer.OrdinalIgnoreCase);
        if (primaryColumn is not null)
        {
            needed.Add(primaryColumn);
        }

        if (!string.IsNullOrWhiteSpace(query?.TimeField))
        {
            needed.Add(query.TimeField);
        }

        return needed.Count >= allColumns.Count ? null : needed;
    }

    private void RecordFetch(long bytes, int requests)
    {
        Interlocked.Add(ref _bytesFetched, bytes);
        Interlocked.Add(ref _requestsSent, requests);
    }

    private static async Task<RangeReply> FetchSuffixRangeAsync(
        Uri uri,
        HttpClient httpClient,
        int suffixBytes,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Range = new RangeHeaderValue(null, suffixBytes);
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        return await ReadRangeResponseAsync(response, suffixBytes, expected: new ExpectedRange(null, null, suffixBytes), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<RangeReply> FetchRangeAsync(
        RangeFetch fetch,
        long expectedTotal,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, fetch.Uri);
        request.Headers.Range = new RangeHeaderValue(fetch.Start, fetch.End);
        if (!string.IsNullOrWhiteSpace(fetch.ETag) && EntityTagHeaderValue.TryParse(fetch.ETag, out var parsedTag) && !parsedTag.IsWeak)
        {
            request.Headers.IfMatch.Add(parsedTag);
        }

        using var response = await fetch.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            throw new InvalidOperationException("The remote GeoParquet file changed while reading (HTTP 412 Precondition Failed).");
        }

        return await ReadRangeResponseAsync(response, fetch.MaxBytes, expected: new ExpectedRange(fetch.Start, fetch.End, expectedTotal), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<RangeReply> ReadRangeResponseAsync(
        HttpResponseMessage response,
        long maxBytes,
        ExpectedRange expected,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode != HttpStatusCode.PartialContent)
        {
            throw new InvalidOperationException($"Remote GeoParquet server returned HTTP {(int)response.StatusCode}; HTTP 206 Partial Content is required for range reads.");
        }

        if (response.Content.Headers.ContentRange?.Length is not { } totalLength)
        {
            throw new InvalidDataException("HTTP 206 response is missing Content-Range total length.");
        }

        if (expected.Start is not null && totalLength != expected.TotalOrSuffix)
        {
            throw new InvalidOperationException($"The remote GeoParquet file size changed from {expected.TotalOrSuffix} to {totalLength} bytes while reading.");
        }

        var bodyStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (bodyStream.ConfigureAwait(false))
        {
            using var copy = await BoundedHttpContentReader.TryCopyToMemoryAsync(bodyStream, maxBytes, cancellationToken).ConfigureAwait(false);
            var bytes = copy?.ToArray() ?? throw new InvalidDataException($"GeoParquet range response exceeded limit of {maxBytes} bytes.");
            ValidateContentRangeBounds(response.Content.Headers.ContentRange!, bytes.Length, totalLength, expected);
            return new RangeReply(bytes, totalLength, response.Headers.ETag?.ToString());
        }
    }

    private static void ValidateContentRangeBounds(
        ContentRangeHeaderValue contentRange,
        int actualLength,
        long totalLength,
        ExpectedRange expected)
    {
        if (contentRange.From is not { } from || contentRange.To is not { } to || from < 0 || to < from || to >= totalLength)
        {
            throw new InvalidDataException("HTTP 206 Content-Range bounds are missing or out of range.");
        }

        var expectedStart = expected.Start ?? Math.Max(0, totalLength - expected.TotalOrSuffix);
        var expectedEnd = expected.End ?? (totalLength - 1);
        if (from != expectedStart || to != expectedEnd || to - from + 1 != actualLength)
        {
            throw new InvalidDataException($"HTTP 206 Content-Range ({from}-{to}, {actualLength} bytes) does not match requested range ({expectedStart}-{expectedEnd}).");
        }
    }

    private readonly record struct ExpectedRange(long? Start, long? End, long TotalOrSuffix);

    private readonly record struct RangeFetch(Uri Uri, HttpClient Client, long Start, long End, string? ETag, long MaxBytes);

    private readonly record struct RangeReply(byte[] Bytes, long TotalLength, string? ETag);
}
