// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Auth;

/// <summary>Client contract for reading the native authenticated workflow actor session.</summary>
public interface IHonuaActorSessionClient
{
    /// <summary>Reads the authenticated actor session from <c>GET api/v1/auth/session</c> or throws on failure.</summary>
    Task<HonuaAuthenticatedActorSession> GetSessionAsync(
        HonuaActorSessionRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Attempts to read the authenticated actor session and classifies unavailable or malformed responses.</summary>
    Task<HonuaActorSessionOutcome> TryGetSessionAsync(
        HonuaActorSessionRequest? request = null,
        CancellationToken cancellationToken = default);
}
