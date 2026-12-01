// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.OgcFeatures.Temporal;

/// <summary>Configuration options for the Honua temporal history HTTP client.</summary>
public sealed class HonuaTemporalClientOptions : HonuaClientOptionsBase, IHonuaAuthenticationOptions
{
    /// <summary>API key for authentication.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Optional API key provider invoked before each request.</summary>
    public Func<CancellationToken, Task<string?>>? ApiKeyProvider { get; set; }

    /// <summary>Bearer token for authentication.</summary>
    public string? BearerToken { get; set; }

    /// <summary>Optional bearer token provider invoked before each request.</summary>
    public Func<CancellationToken, Task<string?>>? BearerTokenProvider { get; set; }

    /// <summary>Optional request-aware access token provider.</summary>
    public IHonuaAccessTokenProvider? AccessTokenProvider { get; set; }

    /// <summary>Default OAuth/OIDC scopes requested by temporal history clients.</summary>
    public IReadOnlyList<string> AuthenticationScopes { get; set; } = [];

    /// <summary>Default OAuth/OIDC audience or resource requested by temporal history clients.</summary>
    public string? AuthenticationAudience { get; set; }

    /// <summary>Optional sanitized authentication diagnostics callback.</summary>
    public HonuaAuthenticationDiagnosticHandler? AuthenticationDiagnostics { get; set; }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua Temporal");

    internal static void ValidateTimeout(TimeSpan timeout)
        => HonuaClientOptionsValidation.ValidateTimeout(timeout, "Honua Temporal");
}
