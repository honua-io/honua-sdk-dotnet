// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Internal;

namespace Honua.Sdk.Cog.PmTiles.Internal;

internal enum PmTilesRangeReadMode
{
    Exact,
    AllowShort,
}

internal readonly record struct PmTilesRange(
    ulong Offset,
    ulong Length,
    int MaxBytes,
    PmTilesRangeReadMode Mode = PmTilesRangeReadMode.Exact)
{
    internal void RequireWithinLimit()
    {
        if (Length > (ulong)MaxBytes)
        {
            throw new InvalidDataException($"PMTiles range of {Length} bytes exceeds maximum allowed size of {MaxBytes} bytes.");
        }
    }
}

internal sealed class PmTilesRangeReader(HttpClient httpClient, Uri archiveUrl)
{
    internal async Task<byte[]> ReadAsync(
        PmTilesRange range,
        Action<HttpResponseMessage> inspectResponse,
        CancellationToken cancellationToken)
    {
        range.RequireWithinLimit();
        var start = checked((long)range.Offset);
        var end = checked((long)(range.Offset + range.Length - 1));

        using var request = new HttpRequestMessage(HttpMethod.Get, archiveUrl);
        request.Headers.Range = new RangeHeaderValue(start, end);

        using var response = await httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        inspectResponse(response);
        if (!response.IsSuccessStatusCode)
        {
            throw await CogErrorParser.CreateHttpExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await ExtractRangeBytesAsync(response, range, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]> ExtractRangeBytesAsync(
        HttpResponseMessage response,
        PmTilesRange range,
        CancellationToken cancellationToken)
    {
        var expectedLength = (int)range.Length;
        var allowShortRead = range.Mode == PmTilesRangeReadMode.AllowShort;
        var readLimit = response.StatusCode == HttpStatusCode.PartialContent
            ? Math.Max(expectedLength, range.MaxBytes)
            : range.MaxBytes;
        var read = await BoundedHttpStreamReader
            .TryReadBytesAsync(response.Content, readLimit, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaCogException(
                "PMTILES_RANGE_TOO_LARGE",
                $"PMTiles response exceeded maximum allowed size of {readLimit} bytes.",
                new HonuaCogErrorDetails { StatusCode = response.StatusCode });
        }

        var buffer = read.Bytes!;
        if (response.StatusCode == HttpStatusCode.PartialContent)
        {
            if (!allowShortRead && buffer.Length < expectedLength)
            {
                throw new InvalidDataException($"PMTiles range read returned {buffer.Length} bytes, expected {expectedLength}.");
            }

            return buffer.Length == expectedLength || allowShortRead ? buffer : buffer[..expectedLength];
        }

        if (range.Offset > (ulong)buffer.Length)
        {
            throw new InvalidDataException($"PMTiles full response ({buffer.Length} bytes) does not contain offset {range.Offset}.");
        }

        var available = buffer.Length - (int)range.Offset;
        var sliceLength = allowShortRead ? Math.Min(available, expectedLength) : expectedLength;
        if (available < sliceLength)
        {
            throw new InvalidDataException($"PMTiles response truncated at offset {range.Offset}; expected {sliceLength} bytes, got {available}.");
        }

        var slice = new byte[sliceLength];
        Buffer.BlockCopy(buffer, (int)range.Offset, slice, 0, sliceLength);
        return slice;
    }
}
