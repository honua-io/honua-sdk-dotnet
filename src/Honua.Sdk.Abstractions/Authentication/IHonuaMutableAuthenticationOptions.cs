// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Authentication;

internal interface IHonuaMutableAuthenticationOptions : IHonuaAuthenticationOptions
{
    new string? ApiKey { get; set; }

    new Func<CancellationToken, Task<string?>>? ApiKeyProvider { get; set; }

    new string? BearerToken { get; set; }

    new Func<CancellationToken, Task<string?>>? BearerTokenProvider { get; set; }

    new IHonuaAccessTokenProvider? AccessTokenProvider { get; set; }

    new IReadOnlyList<string> AuthenticationScopes { get; set; }

    new string? AuthenticationAudience { get; set; }

    new HonuaAuthenticationDiagnosticHandler? AuthenticationDiagnostics { get; set; }
}
