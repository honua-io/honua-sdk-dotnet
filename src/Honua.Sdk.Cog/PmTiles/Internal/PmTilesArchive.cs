// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Internal;

namespace Honua.Sdk.Cog.PmTiles.Internal;

// Every read is checked against the version of the archive its header came from, so bytes of two versions never mix.
internal sealed class PmTilesArchive
{
    internal const string ChangedErrorCode = "asset-changed";
    internal const string InvalidErrorCode = "PMTILES_ARCHIVE_INVALID";

    private readonly PmTilesRangeReader _reader;

    private PmTilesArchive(PmTilesRangeReader reader, PmTilesArchiveStart start)
    {
        _reader = reader;
        Start = start;
    }

    internal PmTilesArchiveStart Start { get; }

    internal PmTilesHeader Header => Start.Header;

    internal bool IsConfirmed { get; private set; } = true;

    private bool IsFromCache { get; init; }

    internal static HonuaCogException Invalid(string message) => new(InvalidErrorCode, message);

    internal static T Interpret<T>(Func<T> read)
        => CogDocumentReader.Interpret(read, InvalidErrorCode, "The PMTiles archive is not readable");

    internal static PmTilesArchive FromCache(PmTilesRangeReader reader, PmTilesArchiveStart start)
        => new(reader, start) { IsFromCache = true, IsConfirmed = false };

    internal static async Task<PmTilesArchive> LoadAsync(
        PmTilesRangeReader reader,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        var version = new PmTilesArchiveVersion(null, null);
        var initialChunk = await reader.ReadAsync(
            new PmTilesRange(0, PmTilesBinaryCodec.InitialHeaderFetchBytes, maxBytes, PmTilesRangeReadMode.AllowShort),
            response => version = PmTilesArchiveVersion.Of(response),
            cancellationToken).ConfigureAwait(false);
        var start = new PmTilesArchiveStart(Interpret(() => PmTilesBinaryCodec.ParseHeader(initialChunk)), initialChunk, version);
        return new PmTilesArchive(reader, start);
    }

    internal Task<byte[]> ReadSectionAsync(PmTilesRange range, CancellationToken cancellationToken)
    {
        range.RequireWithinLimit();
        var end = checked(range.Offset + range.Length);
        return end <= (ulong)Start.InitialChunk.Length
            ? Task.FromResult(Start.InitialChunk[(int)range.Offset..(int)end])
            : ReadTileDataAsync(range, cancellationToken);
    }

    internal async Task<byte[]> ReadTileDataAsync(PmTilesRange range, CancellationToken cancellationToken)
        => range.Length == 0
            ? []
            : await _reader.ReadAsync(range, RequireSameVersion, cancellationToken).ConfigureAwait(false);

    internal async Task ConfirmAsync(CancellationToken cancellationToken)
    {
        if (!IsConfirmed)
        {
            await _reader.InspectHeaderResponseAsync(RequireSameVersion, cancellationToken).ConfigureAwait(false);
        }
    }

    private void RequireSameVersion(HttpResponseMessage response)
    {
        var isPastTheEnd = response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable;
        if (!response.IsSuccessStatusCode && !isPastTheEnd)
        {
            return;
        }

        var version = PmTilesArchiveVersion.Of(response);
        var isOutdatedCache = IsFromCache && (isPastTheEnd || version.Validator != Start.Version.Validator);
        if (isOutdatedCache || version.Contradicts(Start.Version))
        {
            throw new HonuaCogException(
                ChangedErrorCode,
                "The PMTiles archive was replaced while it was being read.");
        }

        IsConfirmed = true;
    }
}
