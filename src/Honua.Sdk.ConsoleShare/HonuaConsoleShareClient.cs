// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Console.Share;
using Honua.Sdk.ConsoleShare.Exceptions;
using Honua.Sdk.ConsoleShare.Models;

namespace Honua.Sdk.ConsoleShare;

/// <summary>
/// HTTP client implementation for the Console Share access, public-link, and
/// embed-token lifecycle surface.
/// </summary>
public sealed class HonuaConsoleShareClient : IHonuaConsoleShareClient
{
    private const string BasePath = "/api/v1/console/shares";
    private readonly HttpClient _http;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaConsoleShareClient"/> class.
    /// </summary>
    /// <param name="httpClient">HTTP client configured with base address and auth handlers.</param>
    public HonuaConsoleShareClient(HttpClient httpClient)
    {
        _http = httpClient;
    }

    /// <inheritdoc />
    public async Task<HonuaShareItemDetail> GetShareAsync(string shareId, CancellationToken cancellationToken = default)
    {
        EnsureId(shareId, nameof(shareId));

        using var message = new HttpRequestMessage(HttpMethod.Get, SharePath(shareId));
        return await SendForJsonAsync(
            message,
            ConsoleShareJsonContext.Default.HonuaShareItemDetail,
            "GetShare",
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HonuaShareItemDetail> UpdateAccessAsync(string shareId, HonuaShareAccessUpdate update, CancellationToken cancellationToken = default)
    {
        EnsureId(shareId, nameof(shareId));
        ArgumentNullException.ThrowIfNull(update);

        using var message = new HttpRequestMessage(HttpMethod.Put, SharePath(shareId, "access"))
        {
            Content = JsonContent(update, ConsoleShareJsonContext.Default.HonuaShareAccessUpdate)
        };
        return await SendForJsonAsync(
            message,
            ConsoleShareJsonContext.Default.HonuaShareItemDetail,
            "UpdateAccess",
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HonuaShareDependencyClosure> ValidateDependencyClosureAsync(string shareId, HonuaShareAccessUpdate update, CancellationToken cancellationToken = default)
    {
        EnsureId(shareId, nameof(shareId));
        ArgumentNullException.ThrowIfNull(update);

        using var message = new HttpRequestMessage(HttpMethod.Post, SharePath(shareId, "access/validate"))
        {
            Content = JsonContent(update, ConsoleShareJsonContext.Default.HonuaShareAccessUpdate)
        };
        return await SendForJsonAsync(
            message,
            ConsoleShareJsonContext.Default.HonuaShareDependencyClosure,
            "ValidateDependencyClosure",
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HonuaPublicLink> CreatePublicLinkAsync(string shareId, HonuaPublicLinkRequest request, CancellationToken cancellationToken = default)
    {
        EnsureId(shareId, nameof(shareId));
        ArgumentNullException.ThrowIfNull(request);

        using var message = new HttpRequestMessage(HttpMethod.Put, SharePath(shareId, "public-link"))
        {
            Content = JsonContent(request, ConsoleShareJsonContext.Default.HonuaPublicLinkRequest)
        };
        return await SendForJsonAsync(
            message,
            ConsoleShareJsonContext.Default.HonuaPublicLink,
            "CreatePublicLink",
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RevokePublicLinkAsync(string shareId, CancellationToken cancellationToken = default)
    {
        EnsureId(shareId, nameof(shareId));

        using var message = new HttpRequestMessage(HttpMethod.Delete, SharePath(shareId, "public-link"));
        await SendForNoContentAsync(message, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HonuaEmbedToken> CreateEmbedTokenAsync(string shareId, HonuaEmbedTokenRequest request, CancellationToken cancellationToken = default)
    {
        EnsureId(shareId, nameof(shareId));
        ArgumentNullException.ThrowIfNull(request);

        using var message = new HttpRequestMessage(HttpMethod.Put, SharePath(shareId, "embed-token"))
        {
            Content = JsonContent(request, ConsoleShareJsonContext.Default.HonuaEmbedTokenRequest)
        };
        return await SendForJsonAsync(
            message,
            ConsoleShareJsonContext.Default.HonuaEmbedToken,
            "CreateEmbedToken",
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RevokeEmbedTokenAsync(string shareId, CancellationToken cancellationToken = default)
    {
        EnsureId(shareId, nameof(shareId));

        using var message = new HttpRequestMessage(HttpMethod.Delete, SharePath(shareId, "embed-token"));
        await SendForNoContentAsync(message, cancellationToken).ConfigureAwait(false);
    }

    private Task<T> SendForJsonAsync<T>(
        HttpRequestMessage message,
        JsonTypeInfo<T> typeInfo,
        string operation,
        CancellationToken cancellationToken)
        where T : class
        => new Internal.ConsoleShareHttpTransport(_http, "Console Share API request failed.").SendForJsonAsync(
            new Internal.ConsoleShareJsonRequest<T>
            {
                Message = message,
                TypeInfo = typeInfo,
                Operation = operation,
            },
            cancellationToken);

    private Task SendForNoContentAsync(HttpRequestMessage message, CancellationToken cancellationToken)
        => new Internal.ConsoleShareHttpTransport(_http, "Console Share API request failed.")
            .SendForNoContentAsync(message, cancellationToken);

    private static StringContent JsonContent<T>(T value, JsonTypeInfo<T> typeInfo)
        => Internal.ConsoleShareHttpTransport.JsonContent(value, typeInfo);

    private static Uri SharePath(string shareId, string? suffix = null)
    {
        var path = $"{BasePath}/{HonuaPathSegment.Escape(shareId, nameof(shareId))}";
        if (suffix is not null)
        {
            path = $"{path}/{suffix}";
        }

        return new Uri(path, UriKind.RelativeOrAbsolute);
    }

    private static void EnsureId(string value, string parameterName)
        => _ = HonuaPathSegment.Escape(value, parameterName);
}
