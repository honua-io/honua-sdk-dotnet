// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using System.Net;
using System.Text.Json;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    private Uri CreateRequestUri(string relativeUrl)
    {
        var root = _rootAddress ?? _http.BaseAddress;
        if (root is null)
        {
            return new Uri("/" + relativeUrl, UriKind.Relative);
        }

        var rootText = root.GetLeftPart(UriPartial.Path);
        var normalizedRoot = rootText.AsSpan().EndsWith("/", StringComparison.Ordinal)
            ? rootText
            : rootText + "/";
        return new Uri(new Uri(normalizedRoot, UriKind.Absolute), relativeUrl);
    }

    private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        // ResponseHeadersRead: HttpClient must not buffer the body before the bounded read below.
        using var response = await _http.GetAsync(
            CreateRequestUri(url), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var body = await GeoServicesHttp.ReadStringWithLimitAsync(response, _maxResponseBytes, cancellationToken).ConfigureAwait(false);
        GeoServicesHttp.EnsureSuccess(response, body);
        return body;
    }

    private Task<string> ExecuteQueryAsync(
        string serviceId, int layerId, List<(string Key, string? Value)> parameters, CancellationToken cancellationToken)
        => ExecuteQueryAsync($"{ServicePath(serviceId)}/{layerId}/query", parameters, cancellationToken);

    private async Task<string> ExecuteQueryAsync(
        string basePath, List<(string Key, string? Value)> parameters, CancellationToken cancellationToken)
    {
        var url = basePath + BuildQueryString(parameters);

        if (url.Length > PostFallbackThreshold)
        {
            return await PostQueryAsync(basePath, parameters, cancellationToken).ConfigureAwait(false);
        }

        return await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendQueryAsync(
        string serviceId, int layerId, List<(string Key, string? Value)> parameters, CancellationToken cancellationToken)
    {
        var basePath = $"{ServicePath(serviceId)}/{layerId}/query";
        var url = basePath + BuildQueryString(parameters);

        if (url.Length > PostFallbackThreshold)
        {
            var content = new FormUrlEncodedContent(
                parameters.Where(p => p.Value is not null).Select(p => new KeyValuePair<string, string>(p.Key, p.Value!)));
            using var request = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(basePath)) { Content = content };
            request.MarkRead();
            return await _http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }

        return await _http.GetAsync(
            CreateRequestUri(url), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> PostFormAsync(
        string path, List<(string Key, string? Value)> parameters, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(path));
        return await SendFormAsync(request, parameters, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> PostQueryAsync(
        string path, List<(string Key, string? Value)> parameters, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(path));
        request.MarkRead();
        return await SendFormAsync(request, parameters, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> SendFormAsync(
        HttpRequestMessage request, List<(string Key, string? Value)> parameters, CancellationToken cancellationToken)
    {
        request.Content = new FormUrlEncodedContent(
            parameters.Where(p => p.Value is not null).Select(p => new KeyValuePair<string, string>(p.Key, p.Value!)));
        using var response = await _http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var body = await GeoServicesHttp.ReadStringWithLimitAsync(response, _maxResponseBytes, cancellationToken).ConfigureAwait(false);
        GeoServicesHttp.EnsureSuccess(response, body);
        return body;
    }

    private static bool IsJsonMediaType(string? mediaType)
        => mediaType is not null && mediaType.Contains("json", StringComparison.OrdinalIgnoreCase);

    private static FeatureServerQueryResponse DeserializeQueryResponse(string body)
    {
        return GeoServicesHttp.Json.Read(body, FeatureServerJsonContext.Default.FeatureServerQueryResponse, "query response");
    }

    private static FeatureServerEditResponse DeserializeEditResponse(string body)
    {
        return GeoServicesHttp.WriteJson.Read(body, FeatureServerJsonContext.Default.FeatureServerEditResponse, "edit response");
    }

    private static string BuildQueryString(List<(string Key, string? Value)> parameters)
    {
        var parts = new List<string>();
        foreach (var (key, value) in parameters)
        {
            if (!string.IsNullOrEmpty(value))
            {
                parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
            }
        }

        return parts.Count > 0 ? $"?{string.Join("&", parts)}" : string.Empty;
    }
}
