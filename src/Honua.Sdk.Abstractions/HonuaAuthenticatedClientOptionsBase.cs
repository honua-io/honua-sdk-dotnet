// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Abstractions;

/// <summary>Shared base for authenticated Honua SDK client options classes.</summary>
public abstract class HonuaAuthenticatedClientOptionsBase
    : HonuaClientOptionsBase, IHonuaAuthenticationOptions, IHonuaMutableAuthenticationOptions
{
    /// <summary>Gets or sets the static API key sent in the X-API-Key header.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Gets or sets the per-request API key provider callback.</summary>
    public Func<CancellationToken, Task<string?>>? ApiKeyProvider { get; set; }

    /// <summary>Gets or sets the static bearer token sent in the Authorization header.</summary>
    public string? BearerToken { get; set; }

    /// <summary>Gets or sets the per-request bearer token provider callback.</summary>
    public Func<CancellationToken, Task<string?>>? BearerTokenProvider { get; set; }

    /// <summary>Gets or sets the request-aware access token provider taking precedence over bearer tokens.</summary>
    public IHonuaAccessTokenProvider? AccessTokenProvider { get; set; }

    /// <summary>Gets or sets the default OAuth or OIDC scopes requested by the client.</summary>
    public IReadOnlyList<string> AuthenticationScopes { get; set; } = Array.Empty<string>();

    /// <summary>Gets or sets the default OAuth or OIDC audience or resource requested by the client.</summary>
    public string? AuthenticationAudience { get; set; }

    /// <summary>Gets or sets the sanitized authentication diagnostics callback.</summary>
    public HonuaAuthenticationDiagnosticHandler? AuthenticationDiagnostics { get; set; }
}
