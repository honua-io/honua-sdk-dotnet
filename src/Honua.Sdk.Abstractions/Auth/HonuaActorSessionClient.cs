// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions.Auth;

/// <summary>HTTP client for reading the native authenticated actor session at <c>GET api/v1/auth/session</c>.</summary>
public sealed class HonuaActorSessionClient : IHonuaActorSessionClient
{
    private const string SessionRoute = "api/v1/auth/session";
    private const string DotNetRoleClaimUri = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";
    private static readonly string[] RoleClaimPropertyNames = ["roles", "role", "groups", DotNetRoleClaimUri];
    private static readonly char[] StringRoleDelimiters = [',', ' ', '\t', '\r', '\n'];
    private static readonly char[] ArrayRoleDelimiters = [','];
    internal const int MaxResponseBodyBytes = 64 * 1024;
    private readonly HttpClient _httpClient;

    /// <summary>Initializes a new <see cref="HonuaActorSessionClient"/> using a configured Honua <see cref="HttpClient"/>.</summary>
    public HonuaActorSessionClient(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    /// <summary>Resolves <c>api/v1/auth/session</c> against a deployment base URI while preserving any path prefix.</summary>
    public static Uri ResolveSessionUri(Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        if (!baseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException("Base address must be an absolute URI.", nameof(baseAddress));
        }

        var builder = new UriBuilder(baseAddress)
        {
            Query = string.Empty,
            Fragment = string.Empty,
        };
        if (builder.Path.Length == 0 || builder.Path[^1] != '/')
        {
            builder.Path += "/";
        }

        return new Uri(builder.Uri, SessionRoute);
    }

    /// <summary>Reads the authenticated actor session from <c>GET api/v1/auth/session</c> or throws on failure.</summary>
    public async Task<HonuaAuthenticatedActorSession> GetSessionAsync(
        HonuaActorSessionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var outcome = await TryGetSessionAsync(request, cancellationToken).ConfigureAwait(false);
        return outcome.IsVerified
            ? outcome.Session!
            : throw new HonuaActorSessionApiException(outcome);
    }

    /// <summary>Attempts to read the authenticated actor session and classifies unavailable or malformed responses.</summary>
    public async Task<HonuaActorSessionOutcome> TryGetSessionAsync(
        HonuaActorSessionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var endpoint = ResolveAndValidateEndpoint(request);
        using var message = BuildRequest(endpoint, request);
        using var timeoutCts = BoundedHttpContentReader.CreateReadTimeoutSource(_httpClient.Timeout, cancellationToken);
        var effectiveToken = timeoutCts?.Token ?? cancellationToken;
        try
        {
            using var response = await _httpClient
                .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, effectiveToken)
                .ConfigureAwait(false);
            return await ProcessResponseAsync(response, effectiveToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HonuaTransportException or HttpRequestException or IOException or OperationCanceledException)
        {
            var httpStatus = ex switch
            {
                HonuaTransportException transportEx => transportEx.HttpStatus,
                HttpRequestException httpEx => (int?)httpEx.StatusCode,
                _ => null,
            };
            return new HonuaActorSessionOutcome
            {
                Status = HonuaActorSessionStatus.Unavailable,
                HttpStatus = httpStatus,
                Message = "The authenticated actor session endpoint could not be reached.",
                FailureReceipt = ex is HonuaTransportException transport ? transport.FailureReceipt : null,
            };
        }
    }

    private Uri ResolveAndValidateEndpoint(HonuaActorSessionRequest? request)
    {
        var baseAddress = _httpClient.BaseAddress
            ?? throw new InvalidOperationException("HttpClient.BaseAddress must be configured for actor session requests.");
        var endpoint = ResolveSessionUri(baseAddress);
        var hasExplicitToken = !string.IsNullOrWhiteSpace(request?.AccessToken);
        var hasDefaultAuth = _httpClient.DefaultRequestHeaders.Authorization is not null
            || _httpClient.DefaultRequestHeaders.Contains("X-API-Key");

        if ((hasExplicitToken || hasDefaultAuth) &&
            HonuaAuthenticationSupport.RequiresHttpsForAuthentication(endpoint))
        {
            throw new InvalidOperationException(HonuaAuthenticationSupport.InsecureTransportRejectedMessage);
        }

        return endpoint;
    }

    private static HttpRequestMessage BuildRequest(Uri endpoint, HonuaActorSessionRequest? request)
    {
        var message = new HttpRequestMessage(HttpMethod.Get, endpoint);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(request?.AccessToken))
        {
            var scheme = string.IsNullOrWhiteSpace(request.TokenScheme) ? "Bearer" : request.TokenScheme.Trim();
            message.Headers.Authorization = new AuthenticationHeaderValue(scheme, request.AccessToken.Trim());
        }

        return message;
    }

    private static async Task<HonuaActorSessionOutcome> ProcessResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var readResult = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, MaxResponseBodyBytes, cancellationToken)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return CreateErrorOutcome(response, readResult.Exceeded ? null : readResult.Text);
        }

        if (readResult.Exceeded)
        {
            return Malformed(
                (int)response.StatusCode,
                $"Actor session response body exceeded the maximum allowed size of {MaxResponseBodyBytes} bytes.");
        }

        return ParseSuccessBody(readResult.Text!, (int)response.StatusCode);
    }

    private static HonuaActorSessionOutcome CreateErrorOutcome(HttpResponseMessage response, string? body)
    {
        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body);
        var status = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => HonuaActorSessionStatus.Unauthorized,
            HttpStatusCode.Forbidden => HonuaActorSessionStatus.Forbidden,
            _ => HonuaActorSessionStatus.Unavailable,
        };

        return new HonuaActorSessionOutcome
        {
            Status = status,
            HttpStatus = (int)response.StatusCode,
            Message = $"Actor session request failed with HTTP {(int)response.StatusCode}.",
            FailureReceipt = receipt,
        };
    }

    private static HonuaActorSessionOutcome ParseSuccessBody(string body, int httpStatus)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return Malformed(httpStatus, "Actor session response body was empty.");
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return ValidatePayloadElement(document.RootElement, httpStatus);
        }
        catch (JsonException)
        {
            return Malformed(httpStatus, "Actor session response was not valid JSON.");
        }
    }

    private static HonuaActorSessionOutcome ValidatePayloadElement(JsonElement root, int httpStatus)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Malformed(httpStatus, "Actor session response must be a JSON object.");
        }

        if (!root.TryGetProperty("actorId", out var actorElement) ||
            actorElement.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(actorElement.GetString()))
        {
            return Malformed(httpStatus, "Actor session response is missing a valid string 'actorId'.");
        }

        string? personalActorId = null;
        if (root.TryGetProperty("personalActorId", out var personalElement) &&
            personalElement.ValueKind != JsonValueKind.Null)
        {
            if (personalElement.ValueKind != JsonValueKind.String)
            {
                return Malformed(httpStatus, "Actor session response contains a non-string 'personalActorId'.");
            }

            var candidate = personalElement.GetString();
            personalActorId = string.IsNullOrWhiteSpace(candidate) ? null : candidate.Trim();
        }

        var roles = ExtractRoles(root);

        return new HonuaActorSessionOutcome
        {
            Status = HonuaActorSessionStatus.Verified,
            HttpStatus = httpStatus,
            Session = new HonuaAuthenticatedActorSession
            {
                ActorId = actorElement.GetString()!.Trim(),
                PersonalActorId = personalActorId,
                Roles = roles,
            },
        };
    }

    private static string[] ExtractRoles(JsonElement root)
    {
        var collector = new RoleCollector();
        CollectRolesFromObject(root, collector);

        if (root.TryGetProperty("claims", out var nestedClaims) && nestedClaims.ValueKind == JsonValueKind.Object)
        {
            CollectRolesFromObject(nestedClaims, collector);
        }

        return collector.ToArray();
    }

    private static void CollectRolesFromObject(JsonElement obj, RoleCollector collector)
    {
        foreach (var propertyName in RoleClaimPropertyNames)
        {
            if (obj.TryGetProperty(propertyName, out var claim))
            {
                CollectRoleClaimValue(claim, collector);
            }
        }

        if (obj.TryGetProperty("realm_access", out var realmAccess)
            && realmAccess.ValueKind == JsonValueKind.Object
            && realmAccess.TryGetProperty("roles", out var realmRoles))
        {
            CollectRoleClaimValue(realmRoles, collector);
        }
    }

    private static void CollectRoleClaimValue(JsonElement claim, RoleCollector collector)
    {
        if (claim.ValueKind == JsonValueKind.String)
        {
            collector.AddSplit(claim.GetString(), StringRoleDelimiters);
            return;
        }

        if (claim.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in claim.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                collector.AddSplit(item.GetString(), ArrayRoleDelimiters);
            }
        }
    }

    private sealed class RoleCollector
    {
        private readonly List<string> _ordered = [];
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

        public void AddSplit(string? raw, char[] delimiters)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            foreach (var part in raw.Split(delimiters, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (_seen.Add(part))
                {
                    _ordered.Add(part);
                }
            }
        }

        public string[] ToArray() => _ordered.Count == 0 ? [] : _ordered.ToArray();
    }

    private static HonuaActorSessionOutcome Malformed(int httpStatus, string message) => new()
    {
        Status = HonuaActorSessionStatus.MalformedResponse,
        HttpStatus = httpStatus,
        Message = message,
    };
}
