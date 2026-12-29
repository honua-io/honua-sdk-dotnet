// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices.Portal.Models;

namespace Honua.Sdk.GeoServices.Portal;

internal readonly record struct PortalClientServices(
    IHttpMessageHandlerFactory? HandlerFactory = null,
    PortalTokenStore? TokenStore = null);

internal sealed class PortalTokenStore
{
    private sealed record Snapshot(string? Token, PortalTokenCredential? Credential);

    private Snapshot _snapshot;

    public PortalTokenStore(string? initialToken)
    {
        var normalized = string.IsNullOrWhiteSpace(initialToken) ? null : initialToken;
        _snapshot = new Snapshot(normalized, null);
    }

    public string? CurrentToken => Volatile.Read(ref _snapshot).Token;

    public PortalTokenCredential? CurrentCredential => Volatile.Read(ref _snapshot).Credential;

    public void SetToken(string? token)
    {
        var normalized = string.IsNullOrWhiteSpace(token) ? null : token;
        Volatile.Write(ref _snapshot, new Snapshot(normalized, null));
    }

    public void SetCredential(PortalTokenCredential credential)
    {
        Volatile.Write(ref _snapshot, new Snapshot(credential.Token, credential));
    }
}
