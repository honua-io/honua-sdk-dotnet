// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.GeoServices.Portal;

internal sealed class HonuaPortalAuthHandler : DelegatingHandler, IRequestSignInHandler
{
    internal static readonly HttpRequestOptionsKey<bool> SkipDefaultAuthOption = new("Honua.Portal.SkipDefaultAuth");

    private readonly HonuaPortalClientOptions _options;
    private readonly Uri _boundOrigin;

    public HonuaPortalAuthHandler(HonuaPortalClientOptions options, Uri boundOrigin)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(boundOrigin);

        _options = options;
        _boundOrigin = boundOrigin;
    }

    public HonuaPortalAuthHandler(HonuaPortalClientOptions options, Uri boundOrigin, HttpMessageHandler innerHandler)
        : this(options, boundOrigin)
    {
        InnerHandler = innerHandler ?? throw new ArgumentNullException(nameof(innerHandler));
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var skipDefaultAuth = request.Options.TryGetValue(SkipDefaultAuthOption, out var skip) && skip;
        if (!skipDefaultAuth &&
            request.Headers.Authorization is null &&
            HonuaAuthenticationSupport.HasCredentialSource(_options) &&
            IsSameOrigin(request.RequestUri, _boundOrigin))
        {
            var effectiveUri = ResolveEffectiveUri(request.RequestUri, _boundOrigin);
            if (HonuaAuthenticationSupport.RequiresHttpsForAuthentication(effectiveUri))
            {
                var context = HonuaAuthenticationSupport.CreateHttpRequest(request, _options, "portal");
                await HonuaAuthenticationSupport.EmitInsecureTransportRejectedDiagnosticAsync(
                    _options,
                    context,
                    cancellationToken).ConfigureAwait(false);
                throw new InvalidOperationException(HonuaAuthenticationSupport.InsecureTransportRejectedMessage);
            }

            await request.SignInAsync(() => HonuaAuthenticationSupport.ApplyHttpCredentialsAsync(
                request,
                _options,
                "portal",
                cancellationToken), cancellationToken).ConfigureAwait(false);
        }

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsSameOrigin(Uri? requestUri, Uri boundOrigin)
    {
        if (requestUri is null)
        {
            return true;
        }

        return requestUri.IsAbsoluteUri
            ? NextLinkOriginValidator.IsSameOrigin(requestUri.AbsoluteUri, boundOrigin)
            : NextLinkOriginValidator.IsSameOrigin(requestUri.OriginalString, boundOrigin);
    }

    private static Uri? ResolveEffectiveUri(Uri? requestUri, Uri boundOrigin)
    {
        if (requestUri is not null && !requestUri.IsAbsoluteUri && Uri.TryCreate(boundOrigin, requestUri, out var resolved))
        {
            return resolved;
        }

        return requestUri ?? boundOrigin;
    }
}
