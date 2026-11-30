// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Scenes.Exceptions;

namespace Honua.Sdk.Scenes;

internal sealed class HonuaSceneAssetDispatcher(string sceneId, HonuaSceneAssetSessionOptions options)
{
    private static readonly string[] RedirectSensitiveHeaders =
    [
        "Authorization",
        "X-API-Key",
        "X-Honua-Token",
        "Cookie",
        "Proxy-Authorization",
    ];

    public async Task<AssetHopOutcome> ExecuteWithRedirectsAsync(
        AssetDispatchContext context,
        Action ensureNotDisposed,
        CancellationToken cancellationToken)
    {
        var currentUri = context.InitialTarget;
        var currentMethod = context.CallerRequest.Method;

        for (var hop = 0; hop <= options.MaxRedirects; hop++)
        {
            ensureNotDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            var hopRequest = new HopEvaluation(currentUri, currentMethod, hop);
            var (cleanTarget, isInScope) = EvaluateHopTarget(hopRequest, context.Envelope);

            using var wireRequest = BuildWireRequest(context.CallerRequest, hopRequest, cleanTarget, context.Envelope, isInScope);
            var response = await SendWireRequestAsync(context.Invoker, wireRequest, context.Envelope.Token, cancellationToken)
                .ConfigureAwait(false);

            if (!IsRedirectStatus(response.StatusCode))
            {
                response.RequestMessage = CreateSanitizedRequestMessage(wireRequest, cleanTarget, context.Envelope);
                return new AssetHopOutcome(response, isInScope);
            }

            (currentUri, currentMethod) = AdvanceRedirectHop(response, cleanTarget, hopRequest);
        }

        throw new HonuaSceneException($"Scene '{sceneId}' exceeded the maximum redirect limit ({options.MaxRedirects}).");
    }

    private (Uri CleanTarget, bool IsInScope) EvaluateHopTarget(
        HopEvaluation hop,
        SceneAccessEnvelopeState envelope)
    {
        var isCanonical = HonuaSceneUriSecurity.TryCanonicalizeTargetUri(hop.TargetUri, out var canonical) && canonical is not null;
        var cleanTarget = isCanonical
            ? HonuaSceneUriSecurity.StripQueryParameters(canonical!, envelope.AllTransportQueryNames)
            : null;
        var isInScope = cleanTarget is not null && envelope.MatchesScope(cleanTarget);

        if (isInScope)
        {
            if (!envelope.IsMethodAllowed(hop.Method.Method))
            {
                throw new HonuaSceneException(
                    $"HTTP method '{hop.Method.Method}' is not permitted by the scene access envelope for scene '{sceneId}'.");
            }

            return (cleanTarget!, true);
        }

        if (!options.AllowUnauthenticatedOutOfScopeRequests)
        {
            var reason = hop.IsRedirect
                ? $"Redirect target for scene '{sceneId}' fell outside authorized asset scopes."
                : $"Target URI for scene '{sceneId}' is outside authorized asset scopes.";
            throw new HonuaSceneException(reason);
        }

        return cleanTarget is not null
            ? (cleanTarget, false)
            : throw new HonuaSceneException($"Target URI for scene '{sceneId}' is not a valid credential-free HTTP(S) asset URI.");
    }

    private static HttpRequestMessage BuildWireRequest(
        HttpRequestMessage callerRequest,
        HopEvaluation hop,
        Uri cleanTarget,
        SceneAccessEnvelopeState envelope,
        bool isInScope)
    {
        var dropContent = hop.IsRedirect && hop.Method == HttpMethod.Get && callerRequest.Method != HttpMethod.Get;
        var wireRequest = new HttpRequestMessage(hop.Method, cleanTarget)
        {
            Version = callerRequest.Version,
            VersionPolicy = callerRequest.VersionPolicy,
            Content = dropContent ? null : callerRequest.Content,
        };

        foreach (var header in callerRequest.Headers)
        {
            if (!IsCredentialHeader(header.Key, envelope, hop.IsRedirect))
            {
                wireRequest.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        if (isInScope)
        {
            AttachCredential(wireRequest, cleanTarget, envelope);
        }

        return wireRequest;
    }

    private static async Task<HttpResponseMessage> SendWireRequestAsync(
        HttpMessageInvoker invoker,
        HttpRequestMessage wireRequest,
        string activeToken,
        CancellationToken cancellationToken)
    {
        try
        {
            return await invoker.SendAsync(wireRequest, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not HonuaSceneException)
        {
            var scrubbed = HonuaSceneUriSecurity.ScrubSecret(ex.Message, activeToken);
            throw new HonuaSceneException($"Scene asset request failed: {scrubbed}");
        }
    }

    private (Uri NextTarget, HttpMethod NextMethod) AdvanceRedirectHop(
        HttpResponseMessage response,
        Uri cleanTarget,
        HopEvaluation hop)
    {
        var location = response.Headers.Location;
        var statusCode = response.StatusCode;
        response.Dispose();

        if (location is null)
        {
            throw new HonuaSceneException(
                statusCode,
                $"Redirect response ({(int)statusCode}) for scene '{sceneId}' omitted a Location header.");
        }

        if (hop.HopIndex >= options.MaxRedirects)
        {
            throw new HonuaSceneException(
                statusCode,
                $"Scene '{sceneId}' exceeded the maximum redirect limit ({options.MaxRedirects}).");
        }

        if (!Uri.TryCreate(cleanTarget, location, out var nextTarget))
        {
            throw new HonuaSceneException(
                statusCode,
                $"Redirect response ({(int)statusCode}) for scene '{sceneId}' contained an invalid Location header.");
        }

        return (nextTarget, GetRedirectMethod(statusCode, hop.Method));
    }

    private static void AttachCredential(
        HttpRequestMessage wireRequest,
        Uri cleanTargetUri,
        SceneAccessEnvelopeState envelope)
    {
        var substituted = envelope.SelectedTransport.ValueTemplate.Replace(
            "{token}",
            envelope.Token,
            StringComparison.Ordinal);

        if (envelope.SelectedTransport.Kind == HonuaSceneCredentialTransportKind.Header)
        {
            wireRequest.Headers.Remove(envelope.SelectedTransport.Name);
            wireRequest.Headers.TryAddWithoutValidation(envelope.SelectedTransport.Name, substituted);
            return;
        }

        wireRequest.RequestUri = HonuaSceneUriSecurity.AppendQueryParameter(
            cleanTargetUri,
            envelope.SelectedTransport.Name,
            substituted);
    }

    private static HttpRequestMessage CreateSanitizedRequestMessage(
        HttpRequestMessage wireRequest,
        Uri cleanTargetUri,
        SceneAccessEnvelopeState envelope)
    {
        var sanitized = new HttpRequestMessage(wireRequest.Method, cleanTargetUri)
        {
            Version = wireRequest.Version,
            VersionPolicy = wireRequest.VersionPolicy,
        };

        foreach (var header in wireRequest.Headers)
        {
            if (!IsCredentialHeader(header.Key, envelope, stripAmbientAuthHeaders: false))
            {
                sanitized.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return sanitized;
    }

    private static bool IsCredentialHeader(
        string headerName,
        SceneAccessEnvelopeState envelope,
        bool stripAmbientAuthHeaders)
    {
        if (envelope.AllTransportHeaderNames.Any(h => string.Equals(headerName, h, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return stripAmbientAuthHeaders &&
            RedirectSensitiveHeaders.Any(h => string.Equals(headerName, h, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsRedirectStatus(HttpStatusCode statusCode)
        => statusCode is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private static HttpMethod GetRedirectMethod(HttpStatusCode statusCode, HttpMethod currentMethod)
    {
        if (statusCode == HttpStatusCode.SeeOther)
        {
            return HttpMethod.Get;
        }

        return (statusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found) &&
            currentMethod != HttpMethod.Get &&
            currentMethod != HttpMethod.Head
            ? HttpMethod.Get
            : currentMethod;
    }

    private readonly record struct HopEvaluation(Uri TargetUri, HttpMethod Method, int HopIndex)
    {
        public bool IsRedirect => HopIndex > 0;
    }
}

internal readonly record struct AssetHopOutcome(HttpResponseMessage Response, bool WasInScope);

internal readonly record struct AssetDispatchContext(
    HttpRequestMessage CallerRequest,
    Uri InitialTarget,
    SceneAccessEnvelopeState Envelope,
    HttpMessageInvoker Invoker);
