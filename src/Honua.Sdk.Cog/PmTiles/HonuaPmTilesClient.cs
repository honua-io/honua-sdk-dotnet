// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Internal;
using Honua.Sdk.Cog.PmTiles.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Cog.PmTiles;

/// <summary>Pure .NET, AOT-safe HTTP Range client for PMTiles v3 archives.</summary>
public sealed class HonuaPmTilesClient : IHonuaPmTilesClient
{
    private const string InvalidArchiveCode = "PMTILES_ARCHIVE_INVALID";

    private readonly HttpClient _httpClient;
    private readonly HonuaPmTilesClientOptions _options;
    private readonly ConcurrentDictionary<string, CachedArchiveHeader> _headerCache = new(StringComparer.Ordinal);

    /// <summary>Initializes a new <see cref="HonuaPmTilesClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaPmTilesClient(HttpClient httpClient, IOptions<HonuaPmTilesClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaPmTilesClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaPmTilesClient(HttpClient httpClient, HonuaPmTilesClientOptions? options = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? new HonuaPmTilesClientOptions();
        HonuaPmTilesClientOptions.Validate(_options);
    }

    /// <summary>Reads and parses the 127-byte PMTiles v3 header from a direct archive URL.</summary>
    public async Task<PmTilesHeader> GetHeaderAsync(Uri archiveUrl, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archiveUrl);
        var cached = await GetOrLoadHeaderAsync(archiveUrl, cancellationToken).ConfigureAwait(false);
        return cached.Header;
    }

    /// <summary>Reads and parses the 127-byte PMTiles v3 header for a Honua managed PMTiles artifact.</summary>
    public Task<PmTilesHeader> GetHeaderAsync(string artifactId, CancellationToken cancellationToken = default)
        => GetHeaderAsync(ResolveArtifactUri(artifactId), cancellationToken);

    private static HonuaCogException InvalidArchive(string message)
        => new(InvalidArchiveCode, message);

    private static T Interpret<T>(Func<T> read)
        => CogDocumentReader.Interpret(read, InvalidArchiveCode, "The PMTiles archive is not readable");

    /// <summary>Reads and parses the JSON metadata section from a direct PMTiles archive URL.</summary>
    public async Task<JsonElement> GetMetadataAsync(Uri archiveUrl, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archiveUrl);
        var cached = await GetOrLoadHeaderAsync(archiveUrl, cancellationToken).ConfigureAwait(false);
        var header = cached.Header;
        if (header.JsonMetadataLength == 0)
        {
            using var emptyDoc = JsonDocument.Parse("{}");
            return emptyDoc.RootElement.Clone();
        }

        var raw = await ReadSliceAsync(
            archiveUrl,
            cached.InitialChunk,
            new RangeReadSpec(header.JsonMetadataOffset, header.JsonMetadataLength, _options.MaxDirectoryBytes),
            cancellationToken).ConfigureAwait(false);

        var decompressed = Interpret(() => PmTilesBinaryCodec.DecompressPayload(raw, header.InternalCompression, _options.MaxDirectoryBytes));
        return Interpret(() =>
        {
            using var document = JsonDocument.Parse(decompressed);
            return document.RootElement.Clone();
        });
    }

    /// <summary>Reads and parses the JSON metadata section for a Honua managed PMTiles artifact.</summary>
    public Task<JsonElement> GetMetadataAsync(string artifactId, CancellationToken cancellationToken = default)
        => GetMetadataAsync(ResolveArtifactUri(artifactId), cancellationToken);

    /// <summary>Reads a single tile by Z/X/Y coordinates from a direct PMTiles archive URL, returning <c>null</c> if absent.</summary>
    public async Task<PmTilesTileResponse?> GetTileAsync(
        Uri archiveUrl,
        PmTilesTileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archiveUrl);
        ArgumentNullException.ThrowIfNull(request);

        var tileId = PmTilesBinaryCodec.XyzToTileId(request.Z, request.X, request.Y);
        var cached = await GetOrLoadHeaderAsync(archiveUrl, cancellationToken).ConfigureAwait(false);
        var header = cached.Header;
        if (request.Z < header.MinZoom || request.Z > header.MaxZoom)
        {
            return null;
        }

        var entry = await ResolveDirectoryEntryAsync(archiveUrl, cached, tileId, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return null;
        }

        var raw = await ReadRangeAsync(
            archiveUrl,
            new RangeReadSpec(checked(header.TileDataOffset + entry.Value.Offset), entry.Value.Length, _options.MaxTileBytes),
            cancellationToken).ConfigureAwait(false);

        return BuildTileResponse(header, request, raw);
    }

    /// <summary>Reads a single tile by Z/X/Y coordinates from a Honua managed PMTiles artifact, returning <c>null</c> if absent.</summary>
    public Task<PmTilesTileResponse?> GetTileAsync(
        string artifactId,
        PmTilesTileRequest request,
        CancellationToken cancellationToken = default)
        => GetTileAsync(ResolveArtifactUri(artifactId), request, cancellationToken);

    private PmTilesTileResponse BuildTileResponse(PmTilesHeader header, PmTilesTileRequest request, byte[] raw)
    {
        var shouldDecompress = request.Decompress
            && header.TileCompression is PmTilesCompression.Gzip or PmTilesCompression.Brotli;
        var payload = shouldDecompress
            ? Interpret(() => PmTilesBinaryCodec.DecompressPayload(raw, header.TileCompression, _options.MaxTileBytes))
            : raw;

        return new PmTilesTileResponse
        {
            Data = payload,
            TileType = header.TileType,
            Compression = header.TileCompression,
            IsDecompressed = shouldDecompress,
            ContentType = PmTilesBinaryCodec.MapContentType(header.TileType),
            Z = request.Z,
            X = request.X,
            Y = request.Y,
        };
    }

    private async Task<PmTilesDirectoryEntry?> ResolveDirectoryEntryAsync(
        Uri archiveUrl,
        CachedArchiveHeader cached,
        ulong tileId,
        CancellationToken cancellationToken)
    {
        var header = cached.Header;
        var directoryOffset = header.RootDirectoryOffset;
        var directoryLength = header.RootDirectoryLength;

        for (var depth = 0; depth <= _options.MaxLeafDirectoryDepth; depth++)
        {
            var rawDirectory = await ReadSliceAsync(
                archiveUrl,
                cached.InitialChunk,
                new RangeReadSpec(directoryOffset, directoryLength, _options.MaxDirectoryBytes),
                cancellationToken).ConfigureAwait(false);

            var entries = Interpret(() => PmTilesBinaryCodec.DeserializeDirectory(rawDirectory, header.InternalCompression, _options.MaxDirectoryBytes));
            var match = PmTilesBinaryCodec.FindEntry(entries, tileId);
            if (match is null || match.Value.RunLength > 0)
            {
                return match;
            }

            directoryOffset = checked(header.LeafDirectoryOffset + match.Value.Offset);
            directoryLength = match.Value.Length;
        }

        throw InvalidArchive($"PMTiles leaf directory traversal exceeded maximum depth of {_options.MaxLeafDirectoryDepth}.");
    }

    private async Task<CachedArchiveHeader> GetOrLoadHeaderAsync(Uri archiveUrl, CancellationToken cancellationToken)
    {
        var key = archiveUrl.IsAbsoluteUri ? archiveUrl.AbsoluteUri : archiveUrl.OriginalString;
        if (_headerCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var initialChunk = await ReadRangeAsync(
            archiveUrl,
            new RangeReadSpec(0, PmTilesBinaryCodec.InitialHeaderFetchBytes, _options.MaxDirectoryBytes, RangeReadMode.AllowShort),
            cancellationToken).ConfigureAwait(false);

        var header = Interpret(() => PmTilesBinaryCodec.ParseHeader(initialChunk));
        var entry = new CachedArchiveHeader(header, initialChunk);
        _headerCache[key] = entry;
        return entry;
    }

    private Task<byte[]> ReadSliceAsync(
        Uri archiveUrl,
        byte[] initialChunk,
        RangeReadSpec spec,
        CancellationToken cancellationToken)
    {
        if (spec.Length > (ulong)spec.MaxBytes)
        {
            throw InvalidArchive($"PMTiles section of {spec.Length} bytes exceeds maximum allowed size of {spec.MaxBytes} bytes.");
        }

        var end = checked(spec.Offset + spec.Length);
        if (end <= (ulong)initialChunk.Length)
        {
            var slice = new byte[(int)spec.Length];
            Buffer.BlockCopy(initialChunk, (int)spec.Offset, slice, 0, (int)spec.Length);
            return Task.FromResult(slice);
        }

        return ReadRangeAsync(archiveUrl, spec, cancellationToken);
    }

    private async Task<byte[]> ReadRangeAsync(
        Uri archiveUrl,
        RangeReadSpec spec,
        CancellationToken cancellationToken)
    {
        if (spec.Length == 0)
        {
            return [];
        }

        if (spec.Length > (ulong)spec.MaxBytes)
        {
            throw InvalidArchive($"PMTiles range of {spec.Length} bytes exceeds maximum allowed size of {spec.MaxBytes} bytes.");
        }

        var start = checked((long)spec.Offset);
        var end = checked((long)(spec.Offset + spec.Length - 1));

        using var request = new HttpRequestMessage(HttpMethod.Get, archiveUrl);
        request.Headers.Range = new RangeHeaderValue(start, end);

        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw await CogErrorParser.CreateHttpExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await ExtractRangeBytesAsync(response, spec, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]> ExtractRangeBytesAsync(
        HttpResponseMessage response,
        RangeReadSpec spec,
        CancellationToken cancellationToken)
    {
        var expectedLength = (int)spec.Length;
        var allowShortRead = spec.Mode == RangeReadMode.AllowShort;
        var readLimit = response.StatusCode == HttpStatusCode.PartialContent
            ? Math.Max(expectedLength, spec.MaxBytes)
            : spec.MaxBytes;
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
                throw InvalidArchive($"PMTiles range read returned {buffer.Length} bytes, expected {expectedLength}.");
            }

            return buffer.Length == expectedLength || allowShortRead ? buffer : buffer[..expectedLength];
        }

        if (spec.Offset > (ulong)buffer.Length)
        {
            throw InvalidArchive($"PMTiles full response ({buffer.Length} bytes) does not contain offset {spec.Offset}.");
        }

        var available = buffer.Length - (int)spec.Offset;
        var sliceLength = allowShortRead ? Math.Min(available, expectedLength) : expectedLength;
        if (available < sliceLength)
        {
            throw InvalidArchive($"PMTiles response truncated at offset {spec.Offset}; expected {sliceLength} bytes, got {available}.");
        }

        var slice = new byte[sliceLength];
        Buffer.BlockCopy(buffer, (int)spec.Offset, slice, 0, sliceLength);
        return slice;
    }

    private Uri ResolveArtifactUri(string artifactId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactId);
        if (artifactId.Contains('\\', StringComparison.Ordinal))
        {
            throw new ArgumentException("PMTiles artifactId must not contain backslashes.", nameof(artifactId));
        }

        var trimmed = artifactId.Trim().TrimStart('/');
        var segments = trimmed.Split('/');
        foreach (var segment in segments)
        {
            if (string.IsNullOrEmpty(segment) || segment is "." or "..")
            {
                throw new ArgumentException("PMTiles artifactId must not contain empty or path-traversal segments.", nameof(artifactId));
            }
        }

        var prefix = _options.PmTilesApiPath.TrimEnd('/');
        var encoded = string.Join('/', segments.Select(Uri.EscapeDataString));
        return new Uri($"{prefix}/{encoded}", UriKind.Relative);
    }

    private enum RangeReadMode
    {
        Exact,
        AllowShort,
    }

    private readonly record struct RangeReadSpec(
        ulong Offset,
        ulong Length,
        int MaxBytes,
        RangeReadMode Mode = RangeReadMode.Exact);

    private sealed record CachedArchiveHeader(PmTilesHeader Header, byte[] InitialChunk);
}
