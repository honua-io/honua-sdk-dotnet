// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin;
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.ConsoleShare;
using Honua.Sdk.Cog;
using Honua.Sdk.Coverages;
using Honua.Sdk.GeoServices;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.Processes;
using Honua.Sdk.Scenes;
using Honua.Sdk.Spec;
using Honua.Sdk.Studio;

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
    {
        ApplyCommon(target, source, source.GrpcBaseAddress ?? source.BaseAddress);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaAdminClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaOgcFeaturesClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaWfsClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaProcessesClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaGeoServicesClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaPortalClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaSceneClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaSpecClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaStacClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaOgcRecordsClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaStudioClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaConsoleShareClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaCogClientOptions target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
        target.ApiKey = source.ApiKey;
        target.ApiKeyProvider = source.ApiKeyProvider;
        target.BearerToken = source.BearerToken;
        target.BearerTokenProvider = source.BearerTokenProvider;
        target.AccessTokenProvider = source.AccessTokenProvider;
        target.AuthenticationScopes = source.AuthenticationScopes;
        target.AuthenticationAudience = source.AuthenticationAudience;
        target.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
    }

    internal static void Apply(HonuaCoverageClientOptionsBase target, HonuaSdkOptions source)
    {
        ApplyCommon(target, source);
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
