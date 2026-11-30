// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices.Portal.Models;

namespace Honua.Sdk.GeoServices.Portal;

internal readonly record struct PortalClientServices(
    IHttpMessageHandlerFactory? HandlerFactory = null,
    PortalTokenStore? TokenStore = null);

internal sealed class PortalTokenStore
{
    private string? _currentToken;
    private PortalTokenCredential? _currentCredential;

    public PortalTokenStore(string? initialToken)
    {
        if (!string.IsNullOrWhiteSpace(initialToken))
        {
            _currentToken = initialToken;
        }
    }

    public string? CurrentToken => Volatile.Read(ref _currentToken);

    public PortalTokenCredential? CurrentCredential => Volatile.Read(ref _currentCredential);

    public void SetToken(string? token)
    {
        var normalized = string.IsNullOrWhiteSpace(token) ? null : token;
        Volatile.Write(ref _currentToken, normalized);
        Volatile.Write(ref _currentCredential, null);
    }

    public void SetCredential(PortalTokenCredential credential)
    {
        Volatile.Write(ref _currentCredential, credential);
        Volatile.Write(ref _currentToken, credential.Token);
    }
}
