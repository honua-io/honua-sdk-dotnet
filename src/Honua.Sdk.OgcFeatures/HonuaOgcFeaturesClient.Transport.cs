// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Exceptions;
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
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);

        return string.IsNullOrWhiteSpace(body) ? feature : DeserializeFeature(body);
    }

    private static OgcFeature WithId(OgcFeature feature, string? id) => new()
    {
        Type = feature.Type,
        Id = id is null ? null : JsonSerializer.SerializeToElement(id, OgcFeaturesJsonContext.Default.String),
        Geometry = feature.Geometry,
        Properties = feature.Properties,
        Links = feature.Links,
    };

    private async Task<OgcFeature> SendMergePatchAsync(
        string url, string featureId, JsonElement patch, CancellationToken cancellationToken)
    {
        var body = await SendMergePatchBodyAsync(url, patch, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(body))
        {
            return new OgcFeature
            {
                Id = JsonSerializer.SerializeToElement(featureId, OgcFeaturesJsonContext.Default.String)
            };
        }

        return DeserializeFeature(body);
    }

    private async Task<string> SendMergePatchBodyAsync(string url, JsonElement patch, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, CreateRequestUri(url))
        {
            Content = CreateMergePatchContent(patch)
        };
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
        return body;
    }

    private static OgcFeature DeserializeFeature(string body)
    {
        try
        {
            return JsonSerializer.Deserialize(body, OgcFeaturesJsonContext.Default.OgcFeature)
                ?? throw new HonuaOgcFeaturesException(HttpStatusCode.OK, "Failed to deserialize the edited feature.", body);
        }
        catch (JsonException ex)
        {
            throw new HonuaOgcFeaturesException(
                HttpStatusCode.OK,
                "Failed to deserialize the edited feature.",
                body,
                ex);
        }
    }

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

    internal static void EnsureSuccess(HttpResponseMessage response, string body, string fallbackMessage = "OGC Features request failed")
    {
        if (!response.IsSuccessStatusCode)
        {
            var failure = HttpProblemResponse.Describe(response, body, HttpProblemResponse.ReasonOr(response, fallbackMessage));
            throw new HonuaOgcFeaturesException(
                failure.StatusCode, failure.Message, failure.Body, failure.Problem?.Type, failure.Problem?.Title, failure.Problem?.Detail)
                .WithFailureReceipt(failure.Receipt);
        }
    }

    private Uri ResolveNextLink(Uri currentUri, string nextUrl)
    {
        if (!Uri.TryCreate(currentUri, nextUrl, out var nextUri) ||
            !NextLinkOriginValidator.IsSameOrigin(nextUri.AbsoluteUri, _http.BaseAddress))
        {
            throw new HonuaOgcFeaturesException(
                HttpStatusCode.BadGateway,
                NextLinkOriginValidator.CrossOriginMessage(nextUrl),
                nextUrl);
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
