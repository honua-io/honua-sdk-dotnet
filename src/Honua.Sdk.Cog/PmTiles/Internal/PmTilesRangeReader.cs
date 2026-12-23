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
            throw PmTilesArchive.Invalid($"PMTiles range of {Length} bytes exceeds maximum allowed size of {MaxBytes} bytes.");
        }

        if (Offset > long.MaxValue - Length)
        {
            throw PmTilesArchive.Invalid($"PMTiles range at offset {Offset} lies outside any archive.");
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
        using var response = await SendAsync(range.Offset, range.Length, cancellationToken).ConfigureAwait(false);
        await RequireSuccessAsync(response, inspectResponse, cancellationToken).ConfigureAwait(false);
        return await ExtractRangeBytesAsync(response, range, cancellationToken).ConfigureAwait(false);
    }

    // Leaves the body unread, because a server that ignores ranges sends the whole archive.
    internal async Task InspectHeaderResponseAsync(Action<HttpResponseMessage> inspectResponse, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(0, PmTilesBinaryCodec.HeaderSize, cancellationToken).ConfigureAwait(false);
        await RequireSuccessAsync(response, inspectResponse, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(ulong offset, ulong length, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, archiveUrl);
        request.Headers.Range = new RangeHeaderValue(checked((long)offset), checked((long)(offset + length - 1)));
        return await httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task RequireSuccessAsync(
        HttpResponseMessage response,
        Action<HttpResponseMessage> inspectResponse,
        CancellationToken cancellationToken)
    {
        inspectResponse(response);
        if (!response.IsSuccessStatusCode)
        {
            throw await CogErrorParser.CreateHttpExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }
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
                $"PMTiles response exceeded maximum allowed size of {readLimit} bytes.");
        }

        var buffer = read.Bytes!;
        if (response.StatusCode == HttpStatusCode.PartialContent)
        {
            if (!allowShortRead && buffer.Length < expectedLength)
            {
                throw PmTilesArchive.Invalid($"PMTiles range read returned {buffer.Length} bytes, expected {expectedLength}.");
            }

            return buffer.Length == expectedLength || allowShortRead ? buffer : buffer[..expectedLength];
        }

        if (range.Offset > (ulong)buffer.Length)
        {
            throw PmTilesArchive.Invalid($"PMTiles full response ({buffer.Length} bytes) does not contain offset {range.Offset}.");
        }

        var available = buffer.Length - (int)range.Offset;
        var sliceLength = allowShortRead ? Math.Min(available, expectedLength) : expectedLength;
        if (available < sliceLength)
        {
            throw PmTilesArchive.Invalid($"PMTiles response truncated at offset {range.Offset}; expected {sliceLength} bytes, got {available}.");
        }

        var slice = new byte[sliceLength];
        Buffer.BlockCopy(buffer, (int)range.Offset, slice, 0, sliceLength);
        return slice;
    }
}
