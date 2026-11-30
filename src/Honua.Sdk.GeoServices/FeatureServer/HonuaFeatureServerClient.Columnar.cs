// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    private static readonly HashSet<string> ParquetMediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/vnd.apache.parquet",
        "application/x-parquet",
        "application/parquet",
        "application/geoparquet"
    };

    private static readonly HashSet<string> ArrowMediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/vnd.apache.arrow.stream",
        "application/vnd.apache.arrow.file",
        "application/x-arrow",
        "application/arrow",
        "application/geoarrow"
    };

    /// <summary>Executes a query and returns a validated raw stream for columnar formats such as Arrow or Parquet; the returned stream owns response disposal.</summary>
    public async Task<Stream> QueryStreamAsync(
        string serviceId,
        int layerId,
        FeatureServerQueryParams query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);
        var response = await QueryRawAsync(serviceId, layerId, query, cancellationToken).ConfigureAwait(false);
        return await OpenValidatedStreamAsync(response, query.Format, cancellationToken).ConfigureAwait(false);
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Response ownership transfers to ResponseOwningStream on success and is disposed on failure.")]
    internal static async Task<Stream> OpenValidatedStreamAsync(
        HttpResponseMessage response,
        FeatureServerFormat? format,
        CancellationToken cancellationToken)
    {
        try
        {
            await EnsureValidColumnarResponseAsync(response, format, cancellationToken).ConfigureAwait(false);
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return new ResponseOwningStream(stream, response);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private async Task<HttpResponseMessage> SendRawQueryWithAcceptAsync(
        string serviceId,
        int layerId,
        FeatureServerQueryParams query,
        CancellationToken cancellationToken)
    {
        var accept = GetColumnarAcceptHeader(query.Format);
        var parameters = BuildQueryParams(query);
        if (accept is null)
        {
            return await SendQueryAsync(serviceId, layerId, parameters, cancellationToken).ConfigureAwait(false);
        }

        using var request = CreateRawQueryRequest(serviceId, layerId, parameters);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    private HttpRequestMessage CreateRawQueryRequest(
        string serviceId,
        int layerId,
        List<(string Key, string? Value)> parameters)
    {
        var basePath = $"{ServicePath(serviceId)}/{layerId}/query";
        var url = basePath + BuildQueryString(parameters);
        if (url.Length <= PostFallbackThreshold)
        {
            return new HttpRequestMessage(HttpMethod.Get, CreateRequestUri(url));
        }

        var formFields = parameters
            .Where(pair => pair.Value is not null)
            .Select(pair => new KeyValuePair<string, string>(pair.Key, pair.Value!));
        return new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(basePath))
        {
            Content = new FormUrlEncodedContent(formFields)
        };
    }

    private static async Task EnsureValidColumnarResponseAsync(
        HttpResponseMessage response,
        FeatureServerFormat? format,
        CancellationToken cancellationToken)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (!response.IsSuccessStatusCode || (IsColumnarFormat(format) && IsJsonMediaType(mediaType)))
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            GeoServicesHttp.EnsureSuccess(response, body);
        }

        if (format is FeatureServerFormat requested && !MatchesColumnarMediaType(requested, mediaType))
        {
            var snippet = await ReadErrorSnippetAsync(response, cancellationToken).ConfigureAwait(false);
            var expected = requested == FeatureServerFormat.Parquet ? "a Parquet" : "an Apache Arrow";
            throw new HonuaFeatureServerException(
                response.StatusCode,
                $"Expected {expected} Content-Type for FeatureServer format '{requested}', but received '{mediaType ?? "(none)"}'.",
                snippet);
        }
    }

    private static string? GetColumnarAcceptHeader(FeatureServerFormat? format) => format switch
    {
        FeatureServerFormat.Parquet => "application/vnd.apache.parquet",
        FeatureServerFormat.Arrow => "application/vnd.apache.arrow.stream",
        _ => null
    };

    private static bool IsColumnarFormat(FeatureServerFormat? format)
        => format is FeatureServerFormat.Parquet or FeatureServerFormat.Arrow;

    private static bool MatchesColumnarMediaType(FeatureServerFormat format, string? mediaType) => format switch
    {
        FeatureServerFormat.Parquet => mediaType is not null && ParquetMediaTypes.Contains(mediaType),
        FeatureServerFormat.Arrow => mediaType is not null && ArrowMediaTypes.Contains(mediaType),
        _ => true
    };

    private static async Task<string?> ReadErrorSnippetAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        const int maxChars = 4096;
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: false);
        var buffer = new char[maxChars];
        var read = await reader.ReadAsync(buffer.AsMemory(0, maxChars), cancellationToken).ConfigureAwait(false);
        return read > 0 ? new string(buffer, 0, read) : null;
    }
}
