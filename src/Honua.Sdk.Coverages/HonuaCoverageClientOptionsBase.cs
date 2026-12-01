// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Coverages;

/// <summary>Shared authentication and transport options for coverage clients.</summary>
public abstract class HonuaCoverageClientOptionsBase : HonuaClientOptionsBase, IHonuaAuthenticationOptions, IHonuaMutableAuthenticationOptions
{
    /// <summary>API key for authentication.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Optional API key provider invoked before each request.</summary>
    public Func<CancellationToken, Task<string?>>? ApiKeyProvider { get; set; }

    /// <summary>Bearer token for authentication.</summary>
    public string? BearerToken { get; set; }

    /// <summary>Optional bearer token provider invoked before each request.</summary>
    public Func<CancellationToken, Task<string?>>? BearerTokenProvider { get; set; }

    /// <summary>Optional request-aware access token provider that takes precedence over bearer token settings.</summary>
    public IHonuaAccessTokenProvider? AccessTokenProvider { get; set; }

    /// <summary>Default OAuth or OIDC scopes requested by the coverage client.</summary>
    public IReadOnlyList<string> AuthenticationScopes { get; set; } = Array.Empty<string>();

    /// <summary>Default OAuth or OIDC audience or resource requested by the coverage client.</summary>
    public string? AuthenticationAudience { get; set; }

    /// <summary>Optional sanitized authentication diagnostics callback.</summary>
    public HonuaAuthenticationDiagnosticHandler? AuthenticationDiagnostics { get; set; }
}
