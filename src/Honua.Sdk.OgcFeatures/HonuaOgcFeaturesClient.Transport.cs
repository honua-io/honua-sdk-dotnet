// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

public sealed partial class HonuaOgcFeaturesClient
{
    private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
        => (await GetPageAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false)).Body;

    private async Task<(string Body, Uri EffectiveUri)> GetPageAsync(Uri requestUri, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(requestUri, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
        return (body, response.RequestMessage?.RequestUri ?? requestUri);
    }

    private async Task<OgcFeature> SendReplacementAsync(string url, OgcFeature feature, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, CreateRequestUri(url))
        {
            Content = CreateGeoJsonContent(feature)
        };
        var body = await SendForBodyAsync(request, cancellationToken).ConfigureAwait(false);

        return string.IsNullOrWhiteSpace(body) ? feature : ReadEditedFeature(request, body);
    }

    private static OgcFeature WithId(OgcFeature feature, string? id) => new()
    {
        Type = feature.Type,
        Id = id is null ? null : JsonSerializer.SerializeToElement(id, OgcFeaturesJsonContext.Default.String),
        Geometry = feature.Geometry,
        Properties = feature.Properties,
        Links = feature.Links,
    };

    private async Task<OgcFeature> SendMergePatchAsync(ItemPatch patch, CancellationToken cancellationToken)
    {
        using var request = CreateMergePatchRequest(ItemPath(patch.CollectionId, patch.FeatureId) + "?f=json", patch.Patch);
        if (patch.IfMatch is { } version)
        {
            request.Headers.IfMatch.Add(version);
        }

        var body = await SendForBodyAsync(request, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(body))
        {
            return new OgcFeature
            {
                Id = JsonSerializer.SerializeToElement(patch.FeatureId, OgcFeaturesJsonContext.Default.String)
            };
        }

        return ReadEditedFeature(request, body);
    }

    private HttpRequestMessage CreateMergePatchRequest(string url, JsonElement patch) =>
        new(HttpMethod.Patch, CreateRequestUri(url)) { Content = CreateMergePatchContent(patch) };

    private async Task<string> SendForBodyAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
        return body;
    }

    private static OgcFeature ReadEditedFeature(HttpRequestMessage request, string body)
        => HonuaResponseReader.Default.AnswerTo(request).Read(body, OgcFeaturesJsonContext.Default.OgcFeature, "edited feature");

    private static StringContent CreateGeoJsonContent(OgcFeature feature)
    {
        var json = JsonSerializer.Serialize(feature, OgcFeaturesJsonContext.Default.OgcFeature);
        return new StringContent(json, Encoding.UTF8, "application/geo+json");
    }

    private static StringContent CreateMergePatchContent(JsonElement patch)
    {
        var json = JsonSerializer.Serialize(patch, OgcFeaturesJsonContext.Default.JsonElement);
        return new StringContent(json, Encoding.UTF8, "application/merge-patch+json");
    }

    internal static void EnsureSuccess(HttpResponseMessage response, string body)
        => HttpProblemResponse.EnsureSuccess(response, body, "OGC Features request failed");

    private Uri ResolveNextLink(Uri currentUri, string nextUrl)
    {
        if (!Uri.TryCreate(currentUri, nextUrl, out var nextUri) ||
            !NextLinkOriginValidator.IsSameOrigin(nextUri.AbsoluteUri, _http.BaseAddress))
        {
            throw HonuaResponseReader.Default.Invalid(NextLinkOriginValidator.CrossOriginMessage(nextUrl));
        }

        return nextUri;
    }

    private Uri CreateRequestUri(string url)
    {
        var uri = new Uri(url, UriKind.RelativeOrAbsolute);
        if (uri.IsAbsoluteUri || _http.BaseAddress is null || url is ['/', ..])
        {
            return uri;
        }

        var baseAddress = _http.BaseAddress;
        var baseUri = baseAddress.AbsolutePath is not [.., '/']
            ? new Uri(baseAddress.GetLeftPart(UriPartial.Path) + "/", UriKind.Absolute)
            : baseAddress;
        return new Uri(baseUri, uri);
    }
}
