// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal static class FeatureStreamAuthResolver
{
    private const string ServiceName = "feature-stream";

    public static async Task<IReadOnlyDictionary<string, string>> ResolveHeadersAsync(
        HonuaFeatureStreamClientOptions options,
        CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!HonuaAuthenticationSupport.HasCredentialSource(options))
        {
            return headers;
        }

        var authContext = new HonuaAuthenticationRequest
        {
            Transport = HonuaAuthenticationTransport.Http,
            ServiceName = ServiceName,
            Method = "GET",
            RequestUri = options.BaseAddress,
            Scopes = HonuaAuthenticationSupport.NormalizeScopes(options.AuthenticationScopes),
            Audience = options.AuthenticationAudience,
        };

        if (HonuaAuthenticationSupport.RequiresHttpsForAuthentication(options.BaseAddress))
        {
            await HonuaAuthenticationSupport
                .EmitInsecureTransportRejectedDiagnosticAsync(options, authContext, cancellationToken)
                .ConfigureAwait(false);
            throw new InvalidOperationException(HonuaAuthenticationSupport.InsecureTransportRejectedMessage);
        }

        return await PopulateCredentialsAsync(options, headers, authContext, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<WebSocket> ConnectClientWebSocketAsync(
        Uri uri,
        IReadOnlyDictionary<string, string> headers,
        CancellationToken cancellationToken)
    {
        var socket = new ClientWebSocket();
        try
        {
            if (!OperatingSystem.IsBrowser())
            {
                foreach (var (name, value) in headers)
                {
                    socket.Options.SetRequestHeader(name, value);
                }
            }

            await socket.ConnectAsync(uri, cancellationToken).ConfigureAwait(false);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task<IReadOnlyDictionary<string, string>> PopulateCredentialsAsync(
        HonuaFeatureStreamClientOptions options,
        Dictionary<string, string> headers,
        HonuaAuthenticationRequest authContext,
        CancellationToken cancellationToken)
    {
        var apiKey = await HonuaAuthenticationSupport.ResolveApiKeyAsync(options, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            headers["X-API-Key"] = apiKey;
        }

        var token = await HonuaAuthenticationSupport
            .ResolveAccessTokenAsync(options, authContext, cancellationToken)
            .ConfigureAwait(false);
        string? authScheme = null;
        if (token is not null && !string.IsNullOrWhiteSpace(token.Token))
        {
            authScheme = string.IsNullOrWhiteSpace(token.TokenType) ? "Bearer" : token.TokenType;
            headers["Authorization"] = $"{authScheme} {token.Token}";
        }

        await HonuaAuthenticationSupport.EmitCredentialAppliedDiagnosticAsync(
            options,
            authContext,
            hasApiKey: headers.ContainsKey("X-API-Key"),
            authorizationScheme: authScheme,
            hasAuthorization: headers.ContainsKey("Authorization"),
            cancellationToken).ConfigureAwait(false);

        return headers;
    }
}
