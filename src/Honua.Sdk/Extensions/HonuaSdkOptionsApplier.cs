// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Grpc;

namespace Honua.Sdk.Extensions;

internal static class HonuaSdkOptionsApplier
{
    internal static void ApplyCommon(
        HonuaClientOptionsBase target,
        HonuaSdkOptions source,
        Uri? baseAddressOverride = null)
    {
        target.BaseAddress = baseAddressOverride ?? source.BaseAddress;
        target.PrimaryHttpMessageHandlerFactory = source.PrimaryHttpMessageHandlerFactory;
        target.EnableRetry = source.EnableRetry;
        target.MaxRetryAttempts = source.MaxRetryAttempts;
        target.Timeout = source.Timeout;
    }

    internal static void Apply(HonuaGrpcClientOptions target, HonuaSdkOptions source)
        => ApplyAuthenticated(target, source, source.GrpcBaseAddress ?? source.BaseAddress);

    internal static void Apply<TOptions>(TOptions target, HonuaSdkOptions source)
        where TOptions : HonuaClientOptionsBase, IHonuaMutableAuthenticationOptions
        => ApplyAuthenticated(target, source);

    internal static void ApplyAuthenticated<TOptions>(
        TOptions target,
        HonuaSdkOptions source,
        Uri? baseAddressOverride = null)
        where TOptions : HonuaClientOptionsBase, IHonuaMutableAuthenticationOptions
    {
        ApplyCommon(target, source, baseAddressOverride);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }
}
