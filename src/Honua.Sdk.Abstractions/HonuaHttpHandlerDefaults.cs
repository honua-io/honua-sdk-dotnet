// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions;

/// <summary>Creates primary HTTP handlers that do not follow redirects, so that credentials stay with the configured host.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class HonuaHttpHandlerDefaults
{
    /// <summary>
    /// Creates the default primary HTTP message handler used when a consumer does
    /// not supply a <see cref="IHonuaClientOptions.PrimaryHttpMessageHandlerFactory"/>.
    /// On desktop/server runtimes automatic redirect following is disabled so the
    /// custom <c>X-API-Key</c> header is never forwarded to a redirect target host.
    /// On the browser/WASM runtime the platform default handler is returned
    /// unchanged, because <c>SocketsHttpHandler</c> is not supported there and the
    /// browser already governs cross-origin redirect credential forwarding.
    /// </summary>
    public static System.Net.Http.HttpMessageHandler CreateNoRedirectPrimaryHandler()
    {
        if (System.OperatingSystem.IsBrowser())
        {
            // SocketsHttpHandler is unsupported on WASM; the browser fetch stack
            // handles redirects and cross-origin credential rules itself.
            return new System.Net.Http.HttpClientHandler();
        }

        return new System.Net.Http.SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        };
    }

    /// <summary>Creates the handler of <paramref name="factory"/>, or the default one, and refuses a handler that follows redirects.</summary>
    public static System.Net.Http.HttpMessageHandler CreatePrimaryHandler(Func<System.Net.Http.HttpMessageHandler>? factory)
    {
        if (factory is null)
        {
            return CreateNoRedirectPrimaryHandler();
        }

        var handler = factory();
        if (System.OperatingSystem.IsBrowser() || !FollowsRedirects(handler))
        {
            return handler;
        }

        handler.Dispose();
        throw new HonuaConfigurationException(
            "A handler from PrimaryHttpMessageHandlerFactory must set AllowAutoRedirect to false, so that a redirect cannot take credentials to another host.");
    }

    private static bool FollowsRedirects(System.Net.Http.HttpMessageHandler? handler) => handler switch
    {
        System.Net.Http.SocketsHttpHandler sockets => sockets.AllowAutoRedirect,
        System.Net.Http.HttpClientHandler client => client.AllowAutoRedirect,
        System.Net.Http.DelegatingHandler delegating => FollowsRedirects(delegating.InnerHandler),
        _ => false,
    };
}
