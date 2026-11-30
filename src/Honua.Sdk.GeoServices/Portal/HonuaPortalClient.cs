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

    private readonly HonuaPortalClientOptions _options;
    private readonly PortalHttpTransport _transport;
    private readonly IHttpMessageHandlerFactory? _handlerFactory;
    private string? _currentToken;
    private PortalTokenCredential? _currentCredential;

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalClient"/> class using <paramref name="httpClient"/> and its base address.</summary>
    public HonuaPortalClient(HttpClient httpClient)
        : this(httpClient, new HonuaPortalClientOptions(), handlerFactory: null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalClient"/> class with dependency-injected options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaPortalClient(HttpClient httpClient, IOptions<HonuaPortalClientOptions> options)
        : this(httpClient, GetOptionsValue(options), handlerFactory: null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalClient"/> class with explicit options.</summary>
    public HonuaPortalClient(HttpClient httpClient, HonuaPortalClientOptions options)
        : this(httpClient, options, handlerFactory: null)
    {
    }

    internal HonuaPortalClient(
        HttpClient httpClient,
        HonuaPortalClientOptions options,
        IHttpMessageHandlerFactory? handlerFactory)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _handlerFactory = handlerFactory;

        Address = _options.ValidateAndResolveAddress(httpClient.BaseAddress);
        _transport = new PortalHttpTransport(httpClient, _options);
        if (!string.IsNullOrWhiteSpace(_options.Token))
        {
            _currentToken = _options.Token;
        }
    }

    /// <summary>Normalized Honua root and <c>/sharing/rest</c> addresses for this client.</summary>
    public PortalAddress Address { get; }

    /// <summary>Currently held Portal token, or <see langword="null"/> when unauthenticated.</summary>
    public string? CurrentToken => Volatile.Read(ref _currentToken);

    /// <summary>Most recent credential returned by <see cref="GenerateTokenAsync"/>, or <see langword="null"/>.</summary>
    public PortalTokenCredential? CurrentCredential => Volatile.Read(ref _currentCredential);

    /// <summary>Sets or clears the Portal token attached to subsequent authenticated requests.</summary>
    public void SetToken(string? token)
    {
        var normalized = string.IsNullOrWhiteSpace(token) ? null : token;
        Volatile.Write(ref _currentToken, normalized);
        Volatile.Write(ref _currentCredential, null);
    }

    /// <summary>Exchanges username and password at <c>POST /sharing/rest/generateToken</c>, stores the issued token, and returns the credential with <see cref="PortalTokenCredential.Expires"/> in Unix milliseconds.</summary>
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

        var body = await _transport.SendAndReadBodyAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        var credential = PortalHttpTransport.ParseTokenCredential(body);
        Volatile.Write(ref _currentCredential, credential);
        Volatile.Write(ref _currentToken, credential.Token);
        return credential;
    }

    /// <summary>Fetches Portal discovery and authentication metadata from <c>GET /sharing/rest/info</c>.</summary>
    public async Task<PortalInfo> GetInfoAsync(CancellationToken cancellationToken = default)
    {
        var requestUri = new Uri(Address.SharingRestAddress, "info?f=json");
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, requestUri);
        httpRequest.Options.Set(HonuaPortalAuthHandler.SkipDefaultAuthOption, true);

        var body = await _transport.SendAndReadBodyAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        return PortalHttpTransport.DeserializeOrThrow(
            body,
            PortalJsonContext.Default.PortalInfo,
            "Failed to deserialize Portal info response.");
    }

    /// <summary>Fetches Portal identity and caller details from <c>GET /sharing/rest/portals/self</c>.</summary>
    public async Task<PortalSelf> GetPortalSelfAsync(string? token = null, CancellationToken cancellationToken = default)
    {
        var requestUri = new Uri(Address.SharingRestAddress, "portals/self?f=json");
        using var httpRequest = await CreateAuthenticatedGetAsync(requestUri, token, cancellationToken).ConfigureAwait(false);

        var body = await _transport.SendAndReadBodyAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        return PortalHttpTransport.DeserializeOrThrow(
            body,
            PortalJsonContext.Default.PortalSelf,
            "Failed to deserialize Portal self response.");
    }

    /// <summary>Fetches a single page of sharing entries from <c>GET /sharing/rest/search</c>.</summary>
    public async Task<PortalSearchResponse> SearchAsync(
        PortalSearchRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var effective = request ?? new PortalSearchRequest();
        ValidateSearchRequest(effective);

        var requestUri = new Uri(Address.SharingRestAddress, $"search?{BuildSearchQuery(effective)}");
        using var httpRequest = await CreateAuthenticatedGetAsync(requestUri, effective.Token, cancellationToken).ConfigureAwait(false);

        var body = await _transport.SendAndReadBodyAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        return PortalHttpTransport.DeserializeOrThrow(
            body,
            PortalJsonContext.Default.PortalSearchResponse,
            "Failed to deserialize Portal search response.");
    }

    /// <summary>Iterates paged <c>GET /sharing/rest/search</c> responses until the server signals <c>nextStart = -1</c>.</summary>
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

    /// <summary>Fetches a single sharing entry by identifier from <c>GET /sharing/rest/content/items/{id}</c>.</summary>
    public async Task<PortalSharingItem> GetItemAsync(
        string itemId,
        string? token = null,
        CancellationToken cancellationToken = default)
    {
        var escapedId = EscapeItemId(itemId);
        var requestUri = new Uri(Address.SharingRestAddress, $"content/items/{escapedId}?f=json");
        using var httpRequest = await CreateAuthenticatedGetAsync(requestUri, token, cancellationToken).ConfigureAwait(false);

        var body = await _transport.SendAndReadBodyAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        return PortalHttpTransport.DeserializeOrThrow(
            body,
            PortalJsonContext.Default.PortalSharingItem,
            "Failed to deserialize Portal sharing entry.");
    }

    /// <summary>Fetches the raw JSON data document from <c>GET /sharing/rest/content/items/{id}/data</c>; the caller owns and must dispose the returned document.</summary>
    public async Task<JsonDocument> GetItemDataAsync(
        string itemId,
        string? token = null,
        CancellationToken cancellationToken = default)
    {
        var escapedId = EscapeItemId(itemId);
        var requestUri = new Uri(Address.SharingRestAddress, $"content/items/{escapedId}/data?f=json");
        using var httpRequest = await CreateAuthenticatedGetAsync(requestUri, token, cancellationToken).ConfigureAwait(false);

        var body = await _transport.SendAndReadBodyAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new HonuaPortalException(HttpStatusCode.OK, "Failed to parse Portal sharing data JSON.", ex);
        }
    }

    private async Task<HttpRequestMessage> CreateAuthenticatedGetAsync(
        Uri requestUri,
        string? tokenOverride,
        CancellationToken cancellationToken)
    {
        var httpRequest = new HttpRequestMessage(HttpMethod.Get, requestUri);
        try
        {
            var effectiveToken = !string.IsNullOrWhiteSpace(tokenOverride) ? tokenOverride : CurrentToken;
            if (!string.IsNullOrWhiteSpace(effectiveToken))
            {
                EnsureSecureTransport(requestUri);
                httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", effectiveToken);
                httpRequest.Options.Set(HonuaPortalAuthHandler.SkipDefaultAuthOption, true);
            }
            else if (HonuaAuthenticationSupport.HasCredentialSource(_options))
            {
                EnsureSecureTransport(requestUri);
                await HonuaAuthenticationSupport.ApplyHttpCredentialsAsync(
                    httpRequest,
                    _options,
                    "portal",
                    cancellationToken).ConfigureAwait(false);
                httpRequest.Options.Set(HonuaPortalAuthHandler.SkipDefaultAuthOption, true);
            }

            return httpRequest;
        }
        catch
        {
            httpRequest.Dispose();
            throw;
        }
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
