// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Scenes;

internal sealed class HonuaSceneAssetDispatcher(string sceneId, HonuaSceneAssetSessionOptions options)
{
    private static readonly string[] AmbientSensitiveHeaders =
    [
        "Authorization",
        "X-API-Key",
        "X-Honua-Token",
        "Cookie",
        "Proxy-Authorization",
    ];

    public static async Task<BufferedRequestContent?> BufferContentAsync(
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        if (content is null)
        {
            return null;
        }

        var read = await BoundedHttpContentReader
            .TryReadBytesAsync(content, BoundedHttpContentReader.DefaultMaxResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw SceneFailures.Invalid(
                $"Scene request body exceeded the maximum allowed size of {BoundedHttpContentReader.DefaultMaxResponseBytes} bytes.");
        }

        using var buffer = read.Buffer!;
        var payload = buffer.ToArray();
        var headers = content.Headers
            .Select(header => new KeyValuePair<string, string[]>(header.Key, header.Value.ToArray()))
            .ToArray();
        return new BufferedRequestContent(payload, headers);
    }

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
            var target = EvaluateHopTarget(hopRequest, context.Envelope);

            using var wireRequest = BuildWireRequest(new WireRequestPlan(context, hopRequest, target));
            var response = await SendWireRequestAsync(context, new WireRequest(target.CleanTarget, wireRequest), cancellationToken).ConfigureAwait(false);

            if (!IsRedirectStatus(response.StatusCode))
            {
                response.RequestMessage = CreateSanitizedRequestMessage(wireRequest, target.CleanTarget, context.Envelope);
                return new AssetHopOutcome(response, target.IsInScope);
            }

            (currentUri, currentMethod) = AdvanceRedirectHop(response, target.CleanTarget, hopRequest);
        }

        throw SceneFailures.Invalid($"Scene '{sceneId}' exceeded the maximum redirect limit ({options.MaxRedirects}).");
    }

    private EvaluatedHopTarget EvaluateHopTarget(HopEvaluation hop, SceneAccessEnvelopeState envelope)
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
                throw SceneFailures.Rejected(
                    $"HTTP method '{hop.Method.Method}' is not permitted by the scene access envelope for scene '{sceneId}'.");
            }

            return new EvaluatedHopTarget(cleanTarget!, ScopeDecision.Authorized);
        }

        if (!options.AllowUnauthenticatedOutOfScopeRequests)
        {
            var reason = hop.IsRedirect
                ? $"Redirect target for scene '{sceneId}' fell outside authorized asset scopes."
                : $"Target URI for scene '{sceneId}' is outside authorized asset scopes.";
            throw SceneFailures.Rejected(reason);
        }

        return cleanTarget is not null
            ? new EvaluatedHopTarget(cleanTarget, ScopeDecision.UnauthenticatedOutOfScope)
            : throw SceneFailures.Rejected($"Target URI for scene '{sceneId}' is not a valid credential-free HTTP(S) asset URI.");
    }

    private static HttpRequestMessage BuildWireRequest(WireRequestPlan plan)
        => plan.Target.Decision == ScopeDecision.Authorized
            ? BuildAuthorizedWireRequest(plan)
            : BuildUnauthenticatedWireRequest(plan);

    private static HttpRequestMessage BuildAuthorizedWireRequest(WireRequestPlan plan)
    {
        var wireRequest = CreateBaseWireRequest(plan);
        var stripAmbient = plan.Hop.IsRedirect;
        CopyFilteredHeaders(plan.Context.CallerRequest, wireRequest, plan.Context.Envelope, stripAmbient
            ? HeaderFilterMode.StripAllCredentials
            : HeaderFilterMode.StripSceneTransportsOnly);
        AttachCredential(wireRequest, plan.Target.CleanTarget, plan.Context.Envelope);
        return wireRequest;
    }

    private static HttpRequestMessage BuildUnauthenticatedWireRequest(WireRequestPlan plan)
    {
        var wireRequest = CreateBaseWireRequest(plan);
        CopyFilteredHeaders(plan.Context.CallerRequest, wireRequest, plan.Context.Envelope, HeaderFilterMode.StripAllCredentials);
        return wireRequest;
    }

    private static HttpRequestMessage CreateBaseWireRequest(WireRequestPlan plan)
    {
        var dropContent = plan.Hop.IsRedirect &&
            plan.Hop.Method == HttpMethod.Get &&
            plan.Context.CallerRequest.Method != HttpMethod.Get;

        return new HttpRequestMessage(plan.Hop.Method, plan.Target.CleanTarget)
        {
            Version = plan.Context.CallerRequest.Version,
            VersionPolicy = plan.Context.CallerRequest.VersionPolicy,
            Content = dropContent ? null : plan.Context.BufferedContent?.CreateCopy(),
        };
    }

    private static void CopyFilteredHeaders(
        HttpRequestMessage source,
        HttpRequestMessage destination,
        SceneAccessEnvelopeState envelope,
        HeaderFilterMode filterMode)
    {
        foreach (var header in source.Headers)
        {
            var excluded = filterMode == HeaderFilterMode.StripAllCredentials
                ? IsAnySensitiveHeader(header.Key, envelope)
                : IsSceneTransportHeader(header.Key, envelope);

            if (!excluded)
            {
                destination.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }
    }

    private static async Task<HttpResponseMessage> SendWireRequestAsync(
        AssetDispatchContext context,
        WireRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await context.Limits.SendAsync(
                request.CleanTarget, token => context.Invoker.SendAsync(request.Message, token), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw SceneFailures.Scrub(ex, context.Envelope.Token, "Scene asset request failed");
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
            throw SceneFailures.Invalid(
                $"Redirect response ({(int)statusCode}) for scene '{sceneId}' omitted a Location header.");
        }

        if (hop.HopIndex >= options.MaxRedirects)
        {
            throw SceneFailures.Invalid(
                $"Scene '{sceneId}' exceeded the maximum redirect limit ({options.MaxRedirects}).");
        }

        if (!Uri.TryCreate(cleanTarget, location, out var nextTarget))
        {
            throw SceneFailures.Invalid(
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

        CopyFilteredHeaders(wireRequest, sanitized, envelope, HeaderFilterMode.StripSceneTransportsOnly);
        return sanitized;
    }

    private static bool IsSceneTransportHeader(string headerName, SceneAccessEnvelopeState envelope)
        => envelope.AllTransportHeaderNames.Any(h => string.Equals(headerName, h, StringComparison.OrdinalIgnoreCase));

    private static bool IsAnySensitiveHeader(string headerName, SceneAccessEnvelopeState envelope)
        => IsSceneTransportHeader(headerName, envelope) ||
            AmbientSensitiveHeaders.Any(h => string.Equals(headerName, h, StringComparison.OrdinalIgnoreCase));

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

    private enum ScopeDecision
    {
        Authorized,
        UnauthenticatedOutOfScope,
    }

    private enum HeaderFilterMode
    {
        StripSceneTransportsOnly,
        StripAllCredentials,
    }

    private readonly record struct HopEvaluation(Uri TargetUri, HttpMethod Method, int HopIndex)
    {
        public bool IsRedirect => HopIndex > 0;
    }

    private readonly record struct EvaluatedHopTarget(Uri CleanTarget, ScopeDecision Decision)
    {
        public bool IsInScope => Decision == ScopeDecision.Authorized;
    }

    private readonly record struct WireRequest(Uri CleanTarget, HttpRequestMessage Message);

    private readonly record struct WireRequestPlan(
        AssetDispatchContext Context,
        HopEvaluation Hop,
        EvaluatedHopTarget Target);
}

internal sealed class BufferedRequestContent(byte[] payload, KeyValuePair<string, string[]>[] headers)
{
    public HttpContent CreateCopy()
    {
        var copy = new ByteArrayContent(payload);
        foreach (var (name, values) in headers)
        {
            copy.Headers.TryAddWithoutValidation(name, values);
        }

        return copy;
    }
}

internal readonly record struct AssetHopOutcome(HttpResponseMessage Response, bool WasInScope);

internal readonly record struct AssetDispatchContext(
    HttpRequestMessage CallerRequest,
    Uri InitialTarget,
    BufferedRequestContent? BufferedContent,
    SceneAccessEnvelopeState Envelope,
    HttpMessageInvoker Invoker,
    AssetLimits Limits);

// One time limit covers every hop of an asset, and its errors name the described request.
internal readonly record struct AssetLimits(HttpRequestMessage Described, RequestLimits Limits)
{
    public Task<HttpResponseMessage> SendAsync(
        Uri target, Func<CancellationToken, Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
    {
        Described.RequestUri = target;
        return Limits.SendAsync(send, cancellationToken);
    }
}
