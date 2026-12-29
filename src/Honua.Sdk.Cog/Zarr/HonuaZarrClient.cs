// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Internal;
using Honua.Sdk.Cog.Zarr.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Cog.Zarr;

/// <summary>Pure .NET, AOT-safe HTTP client for Zarr v2 and v3 stores.</summary>
public sealed class HonuaZarrClient : IHonuaZarrClient
{
    private readonly HttpClient _httpClient;
    private readonly HonuaZarrClientOptions _options;

    /// <summary>Initializes a new <see cref="HonuaZarrClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaZarrClient(HttpClient httpClient, IOptions<HonuaZarrClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaZarrClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaZarrClient(HttpClient httpClient, HonuaZarrClientOptions? options = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? new HonuaZarrClientOptions();
        HonuaZarrClientOptions.Validate(_options);
    }

    /// <summary>Reads Zarr v3 (<c>zarr.json</c>) or Zarr v2 (<c>.zarray</c>/<c>.zgroup</c>) metadata from an absolute store URL.</summary>
    public async Task<ZarrArrayMetadata> GetMetadataAsync(
        Uri storeUrl,
        string? arrayPath = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(storeUrl);
        return await ReadMetadataCoreAsync(storeUrl, arrayPath, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads Zarr v3 or v2 metadata relative to the configured client base address.</summary>
    public Task<ZarrArrayMetadata> GetMetadataAsync(
        string? arrayPath = null,
        CancellationToken cancellationToken = default)
        => ReadMetadataCoreAsync(RequireBaseAddress(), arrayPath, cancellationToken);

    /// <summary>Reads Zarr v3 inline attributes or Zarr v2 <c>.zattrs</c> JSON from an absolute store URL.</summary>
    public async Task<JsonElement> GetAttributesAsync(
        Uri storeUrl,
        string? arrayPath = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(storeUrl);
        return await ReadAttributesCoreAsync(storeUrl, arrayPath, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads Zarr attributes JSON relative to the configured client base address.</summary>
    public Task<JsonElement> GetAttributesAsync(
        string? arrayPath = null,
        CancellationToken cancellationToken = default)
        => ReadAttributesCoreAsync(RequireBaseAddress(), arrayPath, cancellationToken);

    /// <summary>Reads a single chunk from an absolute Zarr store URL, returning <c>null</c> when the chunk does not exist.</summary>
    public async Task<ZarrChunkResponse?> ReadChunkAsync(
        Uri storeUrl,
        ZarrChunkRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(storeUrl);
        ArgumentNullException.ThrowIfNull(request);
        return await ReadChunkCoreAsync(storeUrl, request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads a single chunk relative to the configured client base address, returning <c>null</c> when absent.</summary>
    public Task<ZarrChunkResponse?> ReadChunkAsync(
        ZarrChunkRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ReadChunkCoreAsync(RequireBaseAddress(), request, cancellationToken);
    }

    private async Task<ZarrArrayMetadata> ReadMetadataCoreAsync(
        Uri storeUrl,
        string? arrayPath,
        CancellationToken cancellationToken)
    {
        var found = await FindDocumentAsync(storeUrl, arrayPath, ["zarr.json", ".zarray", ".zgroup"], cancellationToken).ConfigureAwait(false);
        return found switch
        {
            ("zarr.json", var json) => Interpret(() => ZarrMetadataParser.ParseV3(json)),
            (".zarray", var json) => Interpret(() => ZarrMetadataParser.ParseV2Array(json)),
            (".zgroup", var json) => Interpret(() => ZarrMetadataParser.ParseV2Group(json)),
            _ => throw new HonuaCogException(
                "ZARR_METADATA_NOT_FOUND",
                "Zarr metadata was not found (checked zarr.json, .zarray, and .zgroup)."),
        };
    }

    // Object storage may answer 403 for a missing key, so the other names decide whether the store is readable.
    private async Task<(string Name, JsonElement Json)?> FindDocumentAsync(
        Uri storeUrl, string? arrayPath, string[] names, CancellationToken cancellationToken)
    {
        HonuaException? refusal = null;
        foreach (var name in names)
        {
            using var response = await _httpClient
                .GetOrFailAsync(BuildItemUri(storeUrl, arrayPath, name), cancellationToken)
                .ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return (name, await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false));
            }

            if (!IsMissing(response))
            {
                var failure = await CogErrorParser.CreateHttpExceptionAsync(response, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode != HttpStatusCode.Forbidden)
                {
                    throw failure;
                }

                refusal ??= failure;
            }
        }

        return refusal is null ? null : throw refusal;
    }

    private bool IsMissing(HttpResponseMessage response)
        => response.StatusCode == HttpStatusCode.NotFound ||
           (response.StatusCode == HttpStatusCode.Forbidden && _options.TreatForbiddenAsMissing);

    private async Task<JsonElement> ReadAttributesCoreAsync(
        Uri storeUrl,
        string? arrayPath,
        CancellationToken cancellationToken)
    {
        var found = await FindDocumentAsync(storeUrl, arrayPath, [".zattrs", "zarr.json"], cancellationToken).ConfigureAwait(false);
        if (found is (".zattrs", var v2Attributes))
        {
            return v2Attributes;
        }

        if (found is var (_, v3) && v3.TryGetProperty("attributes", out var attributes))
        {
            return attributes.Clone();
        }

        using var empty = JsonDocument.Parse("{}");
        return empty.RootElement.Clone();
    }

    private async Task<ZarrChunkResponse?> ReadChunkCoreAsync(
        Uri storeUrl,
        ZarrChunkRequest request,
        CancellationToken cancellationToken)
    {
        var metadata = request.Metadata
            ?? await ReadMetadataCoreAsync(storeUrl, request.ArrayPath, cancellationToken).ConfigureAwait(false);
        var chunkKey = ZarrMetadataParser.FormatChunkKey(metadata, request.ChunkCoordinates);
        var chunkUri = BuildItemUri(storeUrl, request.ArrayPath, chunkKey);

        using var response = await _httpClient
            .GetOrFailAsync(chunkUri, cancellationToken)
            .ConfigureAwait(false);
        if (IsMissing(response))
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            throw await CogErrorParser.CreateHttpExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var read = await BoundedHttpStreamReader
            .TryReadBytesAsync(response.Content, _options.MaxChunkBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaCogException(
                "ZARR_CHUNK_TOO_LARGE",
                $"Zarr chunk '{chunkKey}' exceeded maximum allowed size of {_options.MaxChunkBytes} bytes.");
        }

        var rawBytes = read.Bytes!;
        var result = request.Decompress
            ? Interpret(() => ZarrChunkDecoder.Decode(rawBytes, metadata, _options.MaxChunkBytes))
            : (Payload: rawBytes, Decoded: false);

        return new ZarrChunkResponse
        {
            Data = result.Payload,
            ChunkKey = chunkKey,
            ChunkCoordinates = [.. request.ChunkCoordinates],
            ContentType = response.Content.Headers.ContentType?.MediaType,
            IsDecompressed = result.Decoded,
        };
    }

    private static T Interpret<T>(Func<T> read)
        => CogDocumentReader.Interpret(read, "ZARR_DATA_INVALID", "The Zarr store holds data that is not readable");

    private async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var read = await BoundedHttpStreamReader
            .TryReadBytesAsync(response.Content, _options.MaxMetadataBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaCogException(
                "ZARR_METADATA_TOO_LARGE",
                $"Zarr metadata document exceeded maximum allowed size of {_options.MaxMetadataBytes} bytes.");
        }

        return Interpret(() =>
        {
            using var document = JsonDocument.Parse(read.Bytes!);
            return document.RootElement.Clone();
        });
    }

    private Uri RequireBaseAddress()
        => _httpClient.BaseAddress
            ?? _options.BaseAddress
            ?? throw new InvalidOperationException("A Zarr store URL or configured HttpClient BaseAddress is required.");

    private static Uri BuildItemUri(Uri storeUrl, string? arrayPath, string itemName)
    {
        var subPath = NormalizeArrayPath(arrayPath);
        var key = itemName.TrimStart('/');
        if (storeUrl.IsAbsoluteUri)
        {
            var builder = new UriBuilder(storeUrl);
            builder.Path = $"{builder.Path.TrimEnd('/')}{subPath}/{key}";
            return builder.Uri;
        }

        var raw = storeUrl.OriginalString;
        var queryIndex = raw.IndexOf('?', StringComparison.Ordinal);
        var basePath = (queryIndex >= 0 ? raw[..queryIndex] : raw).TrimEnd('/');
        var query = queryIndex >= 0 ? raw[queryIndex..] : string.Empty;
        return new Uri($"{basePath}{subPath}/{key}{query}", UriKind.Relative);
    }

    private static string NormalizeArrayPath(string? arrayPath)
    {
        if (string.IsNullOrWhiteSpace(arrayPath))
        {
            return string.Empty;
        }

        if (arrayPath.Contains('\\', StringComparison.Ordinal))
        {
            throw new ArgumentException("Zarr arrayPath must not contain backslashes.", nameof(arrayPath));
        }

        var segments = arrayPath.Trim().Trim('/').Split('/');
        foreach (var segment in segments)
        {
            if (string.IsNullOrEmpty(segment) || segment is "." or "..")
            {
                throw new ArgumentException("Zarr arrayPath must not contain empty or path-traversal segments.", nameof(arrayPath));
            }
        }

        return "/" + string.Join('/', segments.Select(Uri.EscapeDataString));
    }
}
