// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.GeoServices.Portal.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.GeoServices.Portal;

/// <summary>HTTP client implementation for repointing workflows to a Honua <c>/sharing/rest</c> Portal facade.</summary>
public sealed partial class HonuaPortalClient : IHonuaPortalClient
{
    private const int MaxAutoPages = 100;

    private readonly HttpClient _http;
    private readonly HonuaPortalClientOptions _options;
    private string? _currentToken;
    private PortalTokenCredential? _currentCredential;

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalClient"/> class using <paramref name="httpClient"/> and its base address.</summary>
    public HonuaPortalClient(HttpClient httpClient)
        : this(httpClient, new HonuaPortalClientOptions())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalClient"/> class with dependency-injected options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaPortalClient(HttpClient httpClient, IOptions<HonuaPortalClientOptions> options)
        : this(httpClient, GetOptionsValue(options))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalClient"/> class with explicit options.</summary>
    public HonuaPortalClient(HttpClient httpClient, HonuaPortalClientOptions options)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));

        Address = _options.ValidateAndResolveAddress(_http.BaseAddress);
        if (!string.IsNullOrWhiteSpace(_options.Token))
        {
            _currentToken = _options.Token;
        }
    }

    /// <inheritdoc />
    public PortalAddress Address { get; }

    /// <inheritdoc />
    public string? CurrentToken => Volatile.Read(ref _currentToken);

    /// <inheritdoc />
    public PortalTokenCredential? CurrentCredential => Volatile.Read(ref _currentCredential);

    /// <inheritdoc />
    public void SetToken(string? token)
    {
        var normalized = string.IsNullOrWhiteSpace(token) ? null : token;
        Volatile.Write(ref _currentToken, normalized);
        Volatile.Write(ref _currentCredential, null);
    }

    /// <inheritdoc />
    public async Task<PortalTokenCredential> GenerateTokenAsync(
        PortalGenerateTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateTokenRequest(request);
        var tokenUri = new Uri(Address.SharingRestAddress, "generateToken");
        EnsureSecureTransport(tokenUri);

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, tokenUri)
        {
            Content = new FormUrlEncodedContent(BuildTokenFormPairs(request)),
        };
        httpRequest.Options.Set(HonuaPortalAuthHandler.SkipDefaultAuthOption, true);

        var body = await PortalHttpErrorHelper.SendAndReadBodyAsync(
            _http,
            httpRequest,
            _options.MaxResponseBytes,
            cancellationToken).ConfigureAwait(false);

        var credential = PortalHttpErrorHelper.ParseTokenCredential(body);
        Volatile.Write(ref _currentCredential, credential);
        Volatile.Write(ref _currentToken, credential.Token);
        return credential;
    }

    /// <inheritdoc />
    public async Task<PortalInfo> GetInfoAsync(CancellationToken cancellationToken = default)
    {
        var requestUri = new Uri(Address.SharingRestAddress, "info?f=json");
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, requestUri);
        httpRequest.Options.Set(HonuaPortalAuthHandler.SkipDefaultAuthOption, true);

        var body = await PortalHttpErrorHelper.SendAndReadBodyAsync(
            _http,
            httpRequest,
            _options.MaxResponseBytes,
            cancellationToken).ConfigureAwait(false);
        return PortalHttpErrorHelper.DeserializeOrThrow(
            body,
            PortalJsonContext.Default.PortalInfo,
            "Failed to deserialize Portal info response.");
    }

    /// <inheritdoc />
    public async Task<PortalSelf> GetPortalSelfAsync(string? token = null, CancellationToken cancellationToken = default)
    {
        var requestUri = new Uri(Address.SharingRestAddress, "portals/self?f=json");
        using var httpRequest = CreateAuthenticatedGet(requestUri, token);

        var body = await PortalHttpErrorHelper.SendAndReadBodyAsync(
            _http,
            httpRequest,
            _options.MaxResponseBytes,
            cancellationToken).ConfigureAwait(false);
        return PortalHttpErrorHelper.DeserializeOrThrow(
            body,
            PortalJsonContext.Default.PortalSelf,
            "Failed to deserialize Portal self response.");
    }

    /// <inheritdoc />
    public async Task<PortalSearchResponse> SearchAsync(
        PortalSearchRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var effective = request ?? new PortalSearchRequest();
        ValidateSearchRequest(effective);

        var requestUri = new Uri(Address.SharingRestAddress, $"search?{BuildSearchQuery(effective)}");
        using var httpRequest = CreateAuthenticatedGet(requestUri, effective.Token);

        var body = await PortalHttpErrorHelper.SendAndReadBodyAsync(
            _http,
            httpRequest,
            _options.MaxResponseBytes,
            cancellationToken).ConfigureAwait(false);
        return PortalHttpErrorHelper.DeserializeOrThrow(
            body,
            PortalJsonContext.Default.PortalSearchResponse,
            "Failed to deserialize Portal search response.");
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<PortalSearchResponse> SearchPagesAsync(
        PortalSearchRequest? request = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var baseRequest = request ?? new PortalSearchRequest();
        ValidateSearchRequest(baseRequest);

        var currentStart = baseRequest.Start;
        var pageCount = 0;

        while (pageCount < MaxAutoPages)
        {
            var page = await SearchAsync(baseRequest with { Start = currentStart }, cancellationToken).ConfigureAwait(false);
            pageCount++;
            yield return page;

            if (!page.HasMore)
            {
                yield break;
            }

            if (page.NextStart <= currentStart)
            {
                throw new InvalidOperationException(
                    $"Portal search returned a non-advancing nextStart ({page.NextStart}) for start {currentStart}.");
            }

            currentStart = page.NextStart;
        }

        throw new InvalidOperationException(
            $"Auto-pagination safety limit reached ({MaxAutoPages} pages). Use manual paging with SearchAsync for larger result sets.");
    }

    /// <inheritdoc />
    public async Task<PortalSharingItem> GetItemAsync(
        string itemId,
        string? token = null,
        CancellationToken cancellationToken = default)
    {
        var escapedId = EscapeItemId(itemId);
        var requestUri = new Uri(Address.SharingRestAddress, $"content/items/{escapedId}?f=json");
        using var httpRequest = CreateAuthenticatedGet(requestUri, token);

        var body = await PortalHttpErrorHelper.SendAndReadBodyAsync(
            _http,
            httpRequest,
            _options.MaxResponseBytes,
            cancellationToken).ConfigureAwait(false);
        return PortalHttpErrorHelper.DeserializeOrThrow(
            body,
            PortalJsonContext.Default.PortalSharingItem,
            "Failed to deserialize Portal sharing entry.");
    }

    /// <inheritdoc />
    public async Task<JsonDocument> GetItemDataAsync(
        string itemId,
        string? token = null,
        CancellationToken cancellationToken = default)
    {
        var escapedId = EscapeItemId(itemId);
        var requestUri = new Uri(Address.SharingRestAddress, $"content/items/{escapedId}/data?f=json");
        using var httpRequest = CreateAuthenticatedGet(requestUri, token);

        var body = await PortalHttpErrorHelper.SendAndReadBodyAsync(
            _http,
            httpRequest,
            _options.MaxResponseBytes,
            cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new HonuaPortalException(HttpStatusCode.OK, "Failed to parse Portal sharing data JSON.", body, ex);
        }
    }

    private HttpRequestMessage CreateAuthenticatedGet(Uri requestUri, string? tokenOverride)
    {
        var httpRequest = new HttpRequestMessage(HttpMethod.Get, requestUri);
        var effectiveToken = !string.IsNullOrWhiteSpace(tokenOverride) ? tokenOverride : CurrentToken;
        if (!string.IsNullOrWhiteSpace(effectiveToken))
        {
            EnsureSecureTransport(requestUri);
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", effectiveToken);
            httpRequest.Options.Set(HonuaPortalAuthHandler.SkipDefaultAuthOption, true);
        }

        return httpRequest;
    }

    private List<KeyValuePair<string, string>> BuildTokenFormPairs(PortalGenerateTokenRequest request)
    {
        var effectiveClient = string.IsNullOrWhiteSpace(request.Client)
            ? (string.IsNullOrWhiteSpace(request.Referer) ? "requestip" : "referer")
            : request.Client.Trim();

        var referer = !string.IsNullOrWhiteSpace(request.Referer)
            ? request.Referer.Trim()
            : string.Equals(effectiveClient, "referer", StringComparison.OrdinalIgnoreCase)
                ? Address.SharingRestAddress.GetLeftPart(UriPartial.Authority)
                : null;

        var formPairs = new List<KeyValuePair<string, string>>
        {
            new("username", request.Username),
            new("password", request.Password),
            new("client", effectiveClient),
            new("f", "json"),
        };
        if (referer is not null)
        {
            formPairs.Add(new("referer", referer));
        }

        if (request.ExpirationMinutes is { } expirationMinutes)
        {
            formPairs.Add(new("expiration", expirationMinutes.ToString(CultureInfo.InvariantCulture)));
        }

        return formPairs;
    }

    private static void ValidateTokenRequest(PortalGenerateTokenRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Username))
        {
            throw new ArgumentException("Username is required.", nameof(request));
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            throw new ArgumentException("Password is required.", nameof(request));
        }

        if (request.ExpirationMinutes is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                request.ExpirationMinutes,
                "ExpirationMinutes must be greater than zero.");
        }
    }

    private static void ValidateSearchRequest(PortalSearchRequest request)
    {
        if (request.Start < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(request), request.Start, "Start must be greater than or equal to 1.");
        }

        if (request.Num < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(request), request.Num, "Num must be greater than or equal to 1.");
        }
    }

    private static string BuildSearchQuery(PortalSearchRequest request)
    {
        var sb = new StringBuilder();
        sb.Append("f=json&start=");
        sb.Append(request.Start.ToString(CultureInfo.InvariantCulture));
        sb.Append("&num=");
        sb.Append(request.Num.ToString(CultureInfo.InvariantCulture));

        if (!string.IsNullOrWhiteSpace(request.Query))
        {
            sb.Append("&q=");
            sb.Append(Uri.EscapeDataString(request.Query));
        }

        if (!string.IsNullOrWhiteSpace(request.SortField))
        {
            sb.Append("&sortField=");
            sb.Append(Uri.EscapeDataString(request.SortField));
        }

        if (!string.IsNullOrWhiteSpace(request.SortOrder))
        {
            sb.Append("&sortOrder=");
            sb.Append(Uri.EscapeDataString(request.SortOrder));
        }

        return sb.ToString();
    }

    private static string EscapeItemId(string itemId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        if (itemId is "." or ".." ||
            itemId.Contains('/', StringComparison.Ordinal) ||
            itemId.Contains('\\', StringComparison.Ordinal) ||
            PortalAddress.ContainsControlCharacter(itemId))
        {
            throw new ArgumentException(
                "Item identifier must be a single path segment without slashes, traversal, or control characters.",
                nameof(itemId));
        }

        return HonuaPathSegment.Escape(itemId, nameof(itemId));
    }

    private static void EnsureSecureTransport(Uri requestUri)
    {
        if (HonuaAuthenticationSupport.RequiresHttpsForAuthentication(requestUri))
        {
            throw new InvalidOperationException(HonuaAuthenticationSupport.InsecureTransportRejectedMessage);
        }
    }

    private static HonuaPortalClientOptions GetOptionsValue(IOptions<HonuaPortalClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Value;
    }
}
