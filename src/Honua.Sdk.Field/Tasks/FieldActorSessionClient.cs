// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Auth;

namespace Honua.Sdk.Field.Tasks;

/// <summary>Field-facing adapter over <see cref="IHonuaActorSessionClient"/> for resolving verified individual sessions.</summary>
public sealed class FieldActorSessionClient
{
    private readonly IHonuaActorSessionClient _sessionClient;

    /// <summary>Initializes a new <see cref="FieldActorSessionClient"/> over a shared actor session client.</summary>
    public FieldActorSessionClient(IHonuaActorSessionClient sessionClient)
    {
        _sessionClient = sessionClient ?? throw new ArgumentNullException(nameof(sessionClient));
    }

    /// <summary>Initializes a new <see cref="FieldActorSessionClient"/> over a caller-configured Honua <see cref="HttpClient"/>.</summary>
    public FieldActorSessionClient(HttpClient httpClient)
        : this(new HonuaActorSessionClient(httpClient))
    {
    }

    /// <summary>Resolves the authenticated actor session for a bearer token, returning null when unavailable or malformed.</summary>
    public async Task<HonuaAuthenticatedActorSession?> ResolveAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        var outcome = await _sessionClient
            .TryGetSessionAsync(new HonuaActorSessionRequest { AccessToken = accessToken }, cancellationToken)
            .ConfigureAwait(false);
        return outcome.IsVerified ? outcome.Session : null;
    }

    /// <summary>Reads the full classified actor session outcome so callers can safely withhold individual features.</summary>
    public Task<HonuaActorSessionOutcome> GetOutcomeAsync(
        HonuaActorSessionRequest? request = null,
        CancellationToken cancellationToken = default)
        => _sessionClient.TryGetSessionAsync(request, cancellationToken);
}
