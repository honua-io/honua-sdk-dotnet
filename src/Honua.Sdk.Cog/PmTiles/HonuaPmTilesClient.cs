// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.PmTiles.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Cog.PmTiles;

/// <summary>Pure .NET, AOT-safe HTTP Range client for PMTiles v3 archives.</summary>
public sealed class HonuaPmTilesClient : IHonuaPmTilesClient
{
    private const int MaxReadAttempts = 3;

    private readonly HttpClient _httpClient;
    private readonly HonuaPmTilesClientOptions _options;
    private readonly PmTilesArchiveCache _archiveCache;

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
        _archiveCache = new PmTilesArchiveCache(_options.MaxCachedArchives);
    }

    /// <summary>Reads and parses the 127-byte PMTiles v3 header from a direct archive URL.</summary>
    public Task<PmTilesHeader> GetHeaderAsync(Uri archiveUrl, CancellationToken cancellationToken = default)
        => ReadUnchangedArchiveAsync(archiveUrl, archive => Task.FromResult(archive.Header), cancellationToken);

    /// <summary>Reads and parses the 127-byte PMTiles v3 header for a Honua managed PMTiles artifact.</summary>
    public Task<PmTilesHeader> GetHeaderAsync(string artifactId, CancellationToken cancellationToken = default)
        => GetHeaderAsync(ResolveArtifactUri(artifactId), cancellationToken);

    /// <summary>Reads and parses the JSON metadata section from a direct PMTiles archive URL.</summary>
    public Task<JsonElement> GetMetadataAsync(Uri archiveUrl, CancellationToken cancellationToken = default)
        => ReadUnchangedArchiveAsync(archiveUrl, archive => ReadMetadataAsync(archive, cancellationToken), cancellationToken);

    /// <summary>Reads and parses the JSON metadata section for a Honua managed PMTiles artifact.</summary>
    public Task<JsonElement> GetMetadataAsync(string artifactId, CancellationToken cancellationToken = default)
        => GetMetadataAsync(ResolveArtifactUri(artifactId), cancellationToken);

    /// <summary>Reads a single tile by Z/X/Y coordinates from a direct PMTiles archive URL, returning <c>null</c> if absent.</summary>
    public async Task<PmTilesTileResponse?> GetTileAsync(
        Uri archiveUrl,
        PmTilesTileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await ReadUnchangedArchiveAsync(
            archiveUrl,
            archive => ReadTileAsync(archive, request, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads a single tile by Z/X/Y coordinates from a Honua managed PMTiles artifact, returning <c>null</c> if absent.</summary>
    public Task<PmTilesTileResponse?> GetTileAsync(
        string artifactId,
        PmTilesTileRequest request,
        CancellationToken cancellationToken = default)
        => GetTileAsync(ResolveArtifactUri(artifactId), request, cancellationToken);

    private async Task<JsonElement> ReadMetadataAsync(PmTilesArchive archive, CancellationToken cancellationToken)
    {
        var header = archive.Header;
        if (header.JsonMetadataLength == 0)
        {
            using var emptyDoc = JsonDocument.Parse("{}");
            return emptyDoc.RootElement.Clone();
        }

        var raw = await archive.ReadSectionAsync(
            new PmTilesRange(header.JsonMetadataOffset, header.JsonMetadataLength, _options.MaxDirectoryBytes),
            cancellationToken).ConfigureAwait(false);

        return PmTilesArchive.Interpret(() =>
        {
            var decompressed = PmTilesBinaryCodec.DecompressPayload(raw, header.InternalCompression, _options.MaxDirectoryBytes);
            using var document = JsonDocument.Parse(decompressed);
            return document.RootElement.Clone();
        });
    }

    private async Task<PmTilesTileResponse?> ReadTileAsync(
        PmTilesArchive archive,
        PmTilesTileRequest request,
        CancellationToken cancellationToken)
    {
        var tileId = PmTilesBinaryCodec.XyzToTileId(request.Z, request.X, request.Y);
        var header = archive.Header;
        if (request.Z < header.MinZoom || request.Z > header.MaxZoom)
        {
            return null;
        }

        var entry = await ResolveDirectoryEntryAsync(archive, tileId, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return null;
        }

        var offset = PmTilesArchive.Interpret(() => checked(header.TileDataOffset + entry.Value.Offset));
        var raw = await archive.ReadTileDataAsync(
            new PmTilesRange(offset, entry.Value.Length, _options.MaxTileBytes),
            cancellationToken).ConfigureAwait(false);

        return BuildTileResponse(header, request, raw);
    }

    private PmTilesTileResponse BuildTileResponse(PmTilesHeader header, PmTilesTileRequest request, byte[] raw)
    {
        var shouldDecompress = request.Decompress
            && header.TileCompression is PmTilesCompression.Gzip or PmTilesCompression.Brotli;
        var payload = shouldDecompress
            ? PmTilesArchive.Interpret(() => PmTilesBinaryCodec.DecompressPayload(raw, header.TileCompression, _options.MaxTileBytes))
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
        PmTilesArchive archive,
        ulong tileId,
        CancellationToken cancellationToken)
    {
        var header = archive.Header;
        var directoryOffset = header.RootDirectoryOffset;
        var directoryLength = header.RootDirectoryLength;

        for (var depth = 0; depth <= _options.MaxLeafDirectoryDepth; depth++)
        {
            var rawDirectory = await archive.ReadSectionAsync(
                new PmTilesRange(directoryOffset, directoryLength, _options.MaxDirectoryBytes),
                cancellationToken).ConfigureAwait(false);

            var entries = PmTilesArchive.Interpret(
                () => PmTilesBinaryCodec.DeserializeDirectory(rawDirectory, header.InternalCompression, _options.MaxDirectoryBytes));
            var match = PmTilesBinaryCodec.FindEntry(entries, tileId);
            if (match is null || match.Value.RunLength > 0)
            {
                return match;
            }

            directoryOffset = PmTilesArchive.Interpret(() => checked(header.LeafDirectoryOffset + match.Value.Offset));
            directoryLength = match.Value.Length;
        }

        throw PmTilesArchive.Invalid($"PMTiles leaf directory traversal exceeded maximum depth of {_options.MaxLeafDirectoryDepth}.");
    }

    private async Task<T> ReadUnchangedArchiveAsync<T>(
        Uri archiveUrl,
        Func<PmTilesArchive, Task<T>> read,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(archiveUrl);
        var cacheKey = archiveUrl.IsAbsoluteUri ? archiveUrl.AbsoluteUri : archiveUrl.OriginalString;
        for (var attempt = 1; ; attempt++)
        {
            var archive = await OpenArchiveAsync(archiveUrl, cacheKey, cancellationToken).ConfigureAwait(false);
            try
            {
                return await ReadAndConfirmAsync(archive, read, cancellationToken).ConfigureAwait(false);
            }
            catch (HonuaCogException error) when (error.ErrorCode == PmTilesArchive.ChangedErrorCode)
            {
                _archiveCache.RemoveOutdated(cacheKey, archive.Start);
                if (attempt == MaxReadAttempts)
                {
                    throw;
                }
            }
        }
    }

    private static async Task<T> ReadAndConfirmAsync<T>(
        PmTilesArchive archive,
        Func<PmTilesArchive, Task<T>> read,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await read(archive).ConfigureAwait(false);
            await archive.ConfirmAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (HonuaCogException error) when (error.ErrorCode == PmTilesArchive.InvalidErrorCode && !archive.IsConfirmed)
        {
            await archive.ConfirmAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private async Task<PmTilesArchive> OpenArchiveAsync(Uri archiveUrl, string cacheKey, CancellationToken cancellationToken)
    {
        var reader = new PmTilesRangeReader(_httpClient, archiveUrl);
        if (_archiveCache.Find(cacheKey) is { } cached)
        {
            return PmTilesArchive.FromCache(reader, cached);
        }

        var archive = await PmTilesArchive.LoadAsync(reader, _options.MaxDirectoryBytes, cancellationToken).ConfigureAwait(false);
        if (archive.Start.Version.Validator is not null)
        {
            _archiveCache.Store(cacheKey, archive.Start);
        }

        return archive;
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
}
