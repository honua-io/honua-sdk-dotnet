// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;

namespace Honua.Sdk.GeoServices;

internal sealed record GeoServicesErrorPolicy
{
    internal static GeoServicesErrorPolicy Default { get; } = new();

    public long MaxErrorBytes { get; init; } = 4L * 1024 * 1024;
    public Action<HttpResponseMessage, string> EnsureSuccess { get; init; } = GeoServicesHttp.EnsureSuccess;
}

internal static class GeoServicesBinaryResponse
{
    internal static async Task EnsureNoErrorAsync(
        HttpResponseMessage response,
        GeoServicesErrorPolicy policy,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            await EnsureBodyReportsNoErrorAsync(response, policy, cancellationToken).ConfigureAwait(false);
        }

        var jsonObject = await HonuaGeoServicesEnvelopeInspector
            .TryPeekJsonObjectAsync(response, cancellationToken)
            .ConfigureAwait(false);
        if (jsonObject is not null)
        {
            policy.EnsureSuccess(response, jsonObject);
        }
    }

    internal static async Task EnsureNotJsonAsync(
        HttpResponseMessage response,
        GeoServicesErrorPolicy policy,
        CancellationToken cancellationToken)
    {
        await EnsureNoErrorAsync(response, policy, cancellationToken).ConfigureAwait(false);
        if (!HonuaGeoServicesEnvelopeInspector.IsJsonResponse(response))
        {
            return;
        }

        var body = await EnsureBodyReportsNoErrorAsync(response, policy, cancellationToken).ConfigureAwait(false);
        throw CreateUnexpectedResponse(
            response,
            $"Expected binary content, but received '{response.Content.Headers.ContentType?.MediaType}'.",
            body);
    }

    // A file name marks the body as the stored file, even when that file itself contains an error envelope.
    internal static async Task EnsureStoredFileAsync(
        HttpResponseMessage response,
        GeoServicesErrorPolicy policy,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode != HttpStatusCode.OK || !NamesFile(response))
        {
            await EnsureNoErrorAsync(response, policy, cancellationToken).ConfigureAwait(false);
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw CreateUnexpectedResponse(response, "The server did not return the stored file.", body: null);
        }
    }

    internal static async Task<MemoryStream> ReadBytesWithLimitAsync(
        HttpResponseMessage response,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadBytesAsync(response.Content, maxBytes, cancellationToken)
            .ConfigureAwait(false);
        return read.Exceeded
            ? throw GeoServicesHttp.CreateResponseTooLarge(response, maxBytes, read.DeclaredContentLength)
            : read.Buffer!;
    }

    private static async Task<string> EnsureBodyReportsNoErrorAsync(
        HttpResponseMessage response,
        GeoServicesErrorPolicy policy,
        CancellationToken cancellationToken)
    {
        var body = await GeoServicesHttp
            .ReadStringWithLimitAsync(response, policy.MaxErrorBytes, cancellationToken)
            .ConfigureAwait(false);
        policy.EnsureSuccess(response, body);
        return body;
    }

    private static bool NamesFile(HttpResponseMessage response)
        => response.Content.Headers.ContentDisposition is { } disposition
            && !string.IsNullOrWhiteSpace(disposition.FileNameStar ?? disposition.FileName);

    private static HonuaFeatureServerException CreateUnexpectedResponse(
        HttpResponseMessage response,
        string message,
        string? body)
        => new(
            response.StatusCode,
            message,
            body,
            null,
            null,
            HonuaFailureReceiptFactory.FromHttpResponse(response, body))
        {
            RetryAfter = GeoServicesHttp.TryGetRetryAfter(response),
        };
}
