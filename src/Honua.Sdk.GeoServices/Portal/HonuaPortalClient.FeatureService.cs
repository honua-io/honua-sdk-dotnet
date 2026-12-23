// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Internal.Http;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.GeoServices.Portal.Models;

namespace Honua.Sdk.GeoServices.Portal;

public sealed partial class HonuaPortalClient
{
    private static readonly Lazy<HttpMessageInvoker> SharedFeatureServerInvoker = new(CreateSharedInvoker);

    private static HonuaPortalException RejectedServiceUrl(string message)
        => new(message, HonuaHttpFailure.FromClient(HonuaFailureKind.Validation, "invalid_service_url"));

    /// <summary>Parses a Feature Service entry URL into its normalized GeoServices FeatureServer target.</summary>
    public PortalFeatureServiceResolution ResolveFeatureService(PortalSharingItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.Url))
        {
            throw RejectedServiceUrl(
                $"Sharing entry '{item.Id}' does not advertise a service URL.");
        }

        if (!PortalFeatureServiceResolution.TryParseString(item.Url, Address.RootAddress, out var resolution))
        {
            throw RejectedServiceUrl(
                $"Sharing entry '{item.Id}' URL does not target a GeoServices FeatureServer endpoint.");
        }

        return resolution;
    }

    /// <summary>Opens a resolved Feature Service entry as an authenticated <see cref="PortalFeatureServiceHandle"/> carrying the Portal token.</summary>
    public PortalFeatureServiceHandle OpenFeatureService(
        PortalSharingItem item,
        PortalFeatureServiceOpenOptions? options = null)
    {
        var resolution = ResolveFeatureService(item);
        var maxResponseBytes = ValidateOpenOptions(resolution, options);
        var effectiveToken = !string.IsNullOrWhiteSpace(options?.Token) ? options.Token : CurrentToken;

        var featureHttpClient = BuildFeatureServerHttpClient(resolution, effectiveToken, options);
        try
        {
            var featureServerClient = new HonuaFeatureServerClient(
                featureHttpClient,
                resolution.ServiceRoot.ToClientOptions(maxResponseBytes));
            return new PortalFeatureServiceHandle(
                item,
                resolution,
                options?.LayerId ?? resolution.LayerId,
                featureServerClient,
                featureHttpClient);
        }
        catch
        {
            featureHttpClient.Dispose();
            throw;
        }
    }

    /// <summary>Fetches an entry by identifier and opens its Feature Service URL as an authenticated <see cref="PortalFeatureServiceHandle"/> carrying the Portal token.</summary>
    public async Task<PortalFeatureServiceHandle> OpenFeatureServiceAsync(
        string itemId,
        PortalFeatureServiceOpenOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var item = await GetItemAsync(itemId, options?.Token, cancellationToken).ConfigureAwait(false);
        return OpenFeatureService(item, options);
    }

    private long ValidateOpenOptions(
        PortalFeatureServiceResolution resolution,
        PortalFeatureServiceOpenOptions? options)
    {
        if (options?.LayerId is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.LayerId, "LayerId must be non-negative.");
        }

        var maxResponseBytes = options?.MaxResponseBytes ?? _options.MaxResponseBytes;
        if (maxResponseBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), maxResponseBytes, "MaxResponseBytes must be greater than zero.");
        }

        if (!NextLinkOriginValidator.IsSameOrigin(resolution.ServiceUrl.AbsoluteUri, Address.RootAddress))
        {
            throw RejectedServiceUrl(
                $"Refusing to open cross-origin FeatureServer URL '{resolution.ServiceUrl.Authority}' from Portal '{Address.RootAddress.Authority}'.");
        }

        return maxResponseBytes;
    }

    private HttpClient BuildFeatureServerHttpClient(
        PortalFeatureServiceResolution resolution,
        string? effectiveToken,
        PortalFeatureServiceOpenOptions? options)
    {
        if (!string.IsNullOrWhiteSpace(effectiveToken) || HonuaAuthenticationSupport.HasCredentialSource(_options))
        {
            EnsureSecureTransport(resolution.ServiceUrl);
        }

        HttpMessageHandler? primaryHandler = null;
        HttpMessageHandler? pipelineHandler = null;
        try
        {
            // Ownership transfers to the returned HttpClient (disposeHandler: true) and is released by PortalFeatureServiceHandle.Dispose; finally cleans up on exception.
#pragma warning disable CA2000
            primaryHandler = CreateFeatureServerPrimaryHandler(options);
            pipelineHandler = WrapFeatureServerHandler(resolution, effectiveToken, primaryHandler);
            primaryHandler = null;
#pragma warning restore CA2000

            var usesDiResilience = options?.PrimaryHttpMessageHandlerFactory is null && _handlerFactory is not null;
#pragma warning disable CA2000
            if (!usesDiResilience)
            {
                pipelineHandler = new HonuaRequestGuardHandler(_options) { InnerHandler = pipelineHandler };
            }
#pragma warning restore CA2000

            var client = new HttpClient(pipelineHandler, disposeHandler: true)
            {
                BaseAddress = resolution.ServiceRoot.RootAddress,
                Timeout = Timeout.InfiniteTimeSpan,
            };
            pipelineHandler = null;
            return client;
        }
        finally
        {
            pipelineHandler?.Dispose();
            primaryHandler?.Dispose();
        }
    }

    private HttpMessageHandler CreateFeatureServerPrimaryHandler(PortalFeatureServiceOpenOptions? options)
    {
        if (options?.PrimaryHttpMessageHandlerFactory is { } overrideFactory)
        {
            return CreateValidatedFeatureServerPrimaryHandler(overrideFactory);
        }

        if (_handlerFactory is not null)
        {
            return _handlerFactory.CreateHandler(ServiceCollectionExtensions.PortalFeatureServerPrimaryHttpClientName);
        }

        if (_options.PrimaryHttpMessageHandlerFactory is { } configuredFactory)
        {
            return CreateValidatedFeatureServerPrimaryHandler(configuredFactory);
        }

        return new SharedInvokerHandler(SharedFeatureServerInvoker.Value);
    }

    internal static HttpMessageHandler CreateValidatedFeatureServerPrimaryHandler(Func<HttpMessageHandler>? factory)
    {
        if (factory is null)
        {
            return HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler();
        }

        var handler = factory();
        try
        {
            ValidateNoAutoRedirect(handler);
            return handler;
        }
        catch
        {
            handler.Dispose();
            throw;
        }
    }

    private static void ValidateNoAutoRedirect(HttpMessageHandler handler)
    {
        if (OperatingSystem.IsBrowser())
        {
            return;
        }

        HttpMessageHandler? current = handler;
        while (current is not null)
        {
            if (current is SocketsHttpHandler { AllowAutoRedirect: true } or HttpClientHandler { AllowAutoRedirect: true })
            {
                throw new InvalidOperationException(
                    "Portal FeatureServer primary HTTP message handlers must disable AllowAutoRedirect so Portal credentials cannot be forwarded across redirects.");
            }

            current = current is DelegatingHandler delegating ? delegating.InnerHandler : null;
        }
    }

    private static HttpMessageInvoker CreateSharedInvoker()
    {
        // Ownership transfers to the process-lifetime HttpMessageInvoker (disposeHandler: true).
#pragma warning disable CA2000
        var handler = HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler();
        return new HttpMessageInvoker(handler, disposeHandler: true);
#pragma warning restore CA2000
    }

    private sealed class SharedInvokerHandler(HttpMessageInvoker invoker) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => invoker.SendAsync(request, cancellationToken);
    }

    private HttpMessageHandler WrapFeatureServerHandler(
        PortalFeatureServiceResolution resolution,
        string? effectiveToken,
        HttpMessageHandler primaryHandler)
    {
        if (!string.IsNullOrWhiteSpace(effectiveToken))
        {
            return new GeoServicesSourceCredentialHandler(
                new GeoServicesSourceCredential
                {
                    Mode = GeoServicesCredentialMode.Bearer,
                    BearerToken = effectiveToken,
                    SourceBaseAddress = resolution.ServiceRoot.RootAddress,
                },
                primaryHandler);
        }

        return HonuaAuthenticationSupport.HasCredentialSource(_options)
            ? new HonuaPortalAuthHandler(_options, resolution.ServiceRoot.RootAddress, primaryHandler)
            : primaryHandler;
    }
}
