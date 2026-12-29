// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Tiles.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures.Tiles;

/// <summary>
/// HTTP client for the Honua OGC API Tiles surface (<c>/ogc/tiles</c>).
/// </summary>
public sealed class HonuaOgcTilesClient : IHonuaOgcTilesClient
{
    private const string BasePath = "/ogc/tiles";
    private const string VectorMediaType = "application/vnd.mapbox-vector-tile";
    private const string PngMediaType = "image/png";

    private readonly HttpClient _http;
    private readonly long _maxTileBytes;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaOgcTilesClient"/> class.
    /// </summary>
    public HonuaOgcTilesClient(HttpClient httpClient)
        : this(httpClient, Options.Create(new HonuaOgcFeaturesClientOptions()))
    {
    }

    /// <summary>Initializes the client with the size limits in <paramref name="options"/>.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaOgcTilesClient(HttpClient httpClient, IOptions<HonuaOgcFeaturesClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        HonuaOgcFeaturesClientOptions.ValidateSizeLimits(options.Value);
        _http = httpClient;
        _maxTileBytes = options.Value.MaxTileBytes;
    }

    /// <inheritdoc />
    public async Task<OgcTileSetsList> ListCollectionTilesetsAsync(
        string collectionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/tiles");
        request.Headers.Accept.ParseAdd("application/json");

        var (body, _) = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcTilesJsonContext.Default.OgcTileSetsList, "tileset list");
    }

    /// <inheritdoc />
    public async Task<OgcTile> GetTileAsync(
        string collectionId,
        string tileMatrixSetId,
        int tileMatrix,
        int tileRow,
        int tileCol,
        OgcTileFormat format = OgcTileFormat.Vector,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tileMatrixSetId);

        var path = FormattableString.Invariant(
            $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/tiles/{HonuaPathSegment.Escape(tileMatrixSetId, nameof(tileMatrixSetId))}/{tileMatrix}/{tileRow}/{tileCol}");
        if (format == OgcTileFormat.Png)
        {
            path += "?f=png";
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.ParseAdd(format == OgcTileFormat.Png ? PngMediaType : VectorMediaType);

        using var response = await _http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return new OgcTile
            {
                IsEmpty = true,
                MediaType = response.Content.Headers.ContentType?.MediaType,
                Content = ReadOnlyMemory<byte>.Empty,
            };
        }

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (!response.IsSuccessStatusCode || BinaryMediaType.IsMessage(mediaType))
        {
            var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
            throw response.IsSuccessStatusCode
                ? HonuaResponseReader.Default.Invalid(BinaryMediaType.Explain(mediaType, body), body)
                : HttpProblemResponse.CreateException(response, body, "OGC API Tiles request failed");
        }

        return new OgcTile
        {
            IsEmpty = false,
            MediaType = mediaType,
            Content = await BoundedHttpContentReader.ReadSuccessBytesAsync(response, _maxTileBytes, cancellationToken).ConfigureAwait(false),
        };
    }

    private async Task<(string Body, string? MediaType)> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await _http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw HttpProblemResponse.CreateException(response, body, "OGC API Tiles request failed");
        }

        return (body, response.Content.Headers.ContentType?.MediaType);
    }
}
