// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Console.Share;
using Honua.Sdk.ConsoleShare.Internal;
using Honua.Sdk.ConsoleShare.Models;

namespace Honua.Sdk.ConsoleShare;

/// <summary>HTTP client for who can reach Console content: access tier, public links and embeds.</summary>
public sealed class HonuaConsoleShareClient : IHonuaConsoleShareClient
{
    private const string ContentPath = "/api/v1/console/content";

    private readonly ConsoleShareHttpTransport _transport;

    /// <summary>Initializes a new instance of the <see cref="HonuaConsoleShareClient"/> class.</summary>
    public HonuaConsoleShareClient(HttpClient httpClient)
    {
        _transport = new ConsoleShareHttpTransport(httpClient, "Console Share API request failed.");
    }

    /// <inheritdoc />
    public async Task<HonuaShareDetail> GetShareAsync(string itemId, CancellationToken cancellationToken = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, SharePath(itemId));
        return await SendAsync(
            message, ConsoleShareJsonContext.Default.ApiResponseEnvelopeHonuaShareDetail, "GetShare", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HonuaShareDetail> UpdateAccessAsync(string itemId, HonuaShareAccessUpdate update, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        RequireKnown(update.AccessTier, nameof(update));

        using var message = new HttpRequestMessage(HttpMethod.Put, SharePath(itemId, "/access"))
        {
            Content = ConsoleShareHttpTransport.JsonContent(update, ConsoleShareJsonContext.Default.HonuaShareAccessUpdate)
        };
        return await SendAsync(
            message, ConsoleShareJsonContext.Default.ApiResponseEnvelopeHonuaShareDetail, "UpdateAccess", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HonuaShareDependencyClosure> GetDependencyClosureAsync(string itemId, HonuaConsoleShareAccessTier targetTier, CancellationToken cancellationToken = default)
    {
        RequireKnown(targetTier, nameof(targetTier));

        var tierName = JsonSerializer.SerializeToElement(targetTier, ConsoleShareJsonContext.Default.HonuaConsoleShareAccessTier).GetString();
        using var message = new HttpRequestMessage(HttpMethod.Get, SharePath(itemId, $"/dependencies?targetTier={tierName}"));
        return await SendAsync(
            message, ConsoleShareJsonContext.Default.ApiResponseEnvelopeHonuaShareDependencyClosure, "GetDependencyClosure", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<HonuaPublicLink>> ListPublicLinksAsync(string itemId, CancellationToken cancellationToken = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, SharePath(itemId, "/link"));
        var list = await SendAsync(
            message, ConsoleShareJsonContext.Default.ApiResponseEnvelopeHonuaPublicLinkList, "ListPublicLinks", cancellationToken).ConfigureAwait(false);
        return list.Links;
    }

    /// <summary>Creates a public link, whose token is only in this reply.</summary>
    public async Task<HonuaPublicLink> CreatePublicLinkAsync(string itemId, HonuaPublicLinkRequest? request = null, CancellationToken cancellationToken = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, SharePath(itemId, "/link"))
        {
            Content = ConsoleShareHttpTransport.JsonContent(
                request ?? new HonuaPublicLinkRequest(), ConsoleShareJsonContext.Default.HonuaPublicLinkRequest)
        };
        return await SendAsync(
            message, ConsoleShareJsonContext.Default.ApiResponseEnvelopeHonuaPublicLink, "CreatePublicLink", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RevokePublicLinkAsync(string itemId, string tokenId, CancellationToken cancellationToken = default)
    {
        using var message = new HttpRequestMessage(
            HttpMethod.Delete, SharePath(itemId, $"/link/{HonuaPathSegment.Escape(tokenId, nameof(tokenId))}"));
        await _transport.SendForNoContentAsync(message, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HonuaShareDetail> UpdateEmbedAsync(string itemId, HonuaEmbedUpdate update, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (update is { Enabled: true, Audience: null })
        {
            throw new ArgumentException("Name an audience to enable embedding.", nameof(update));
        }

        if (update.Audience is { } audience)
        {
            RequireKnown(audience, nameof(update));
        }

        using var message = new HttpRequestMessage(HttpMethod.Put, SharePath(itemId, "/embed"))
        {
            Content = ConsoleShareHttpTransport.JsonContent(update, ConsoleShareJsonContext.Default.HonuaEmbedUpdate)
        };
        return await SendAsync(
            message, ConsoleShareJsonContext.Default.ApiResponseEnvelopeHonuaShareDetail, "UpdateEmbed", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HonuaEmbedToken> CreateEmbedTokenAsync(string itemId, HonuaEmbedTokenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireKnown(request.Audience, nameof(request));

        using var message = new HttpRequestMessage(HttpMethod.Post, SharePath(itemId, "/embed"))
        {
            Content = ConsoleShareHttpTransport.JsonContent(request, ConsoleShareJsonContext.Default.HonuaEmbedTokenRequest)
        };
        return await SendAsync(
            message, ConsoleShareJsonContext.Default.ApiResponseEnvelopeHonuaEmbedToken, "CreateEmbedToken", cancellationToken).ConfigureAwait(false);
    }

    private Task<T> SendAsync<T>(
        HttpRequestMessage message,
        JsonTypeInfo<ApiResponseEnvelope<T>> typeInfo,
        string operation,
        CancellationToken cancellationToken)
        where T : class
        => _transport.SendForEnvelopeAsync(
            new ConsoleShareJsonRequest<ApiResponseEnvelope<T>> { Message = message, TypeInfo = typeInfo, Operation = operation },
            cancellationToken);

    private static Uri SharePath(string itemId, string suffix = "")
        => new($"{ContentPath}/{HonuaPathSegment.Escape(itemId, nameof(itemId))}/share{suffix}", UriKind.Relative);

    private static void RequireKnown<TEnum>(TEnum value, string parameterName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value) || EqualityComparer<TEnum>.Default.Equals(value, default))
        {
            throw new ArgumentException($"Name a known {typeof(TEnum).Name} value.", parameterName);
        }
    }
}
