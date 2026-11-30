// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Abstractions.Auth;

/// <summary>HTTP client for reading the native authenticated actor session at <c>GET api/v1/auth/session</c>.</summary>
public sealed class HonuaActorSessionClient : IHonuaActorSessionClient
{
    private const string SessionRoute = "api/v1/auth/session";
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
        try
        {
            using var response = await _httpClient
                .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            return await ProcessResponseAsync(response, cancellationToken).ConfigureAwait(false);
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
        var readResult = await ReadBodyWithLimitAsync(response.Content, MaxResponseBodyBytes, cancellationToken)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return CreateErrorOutcome(response, readResult.Exceeded ? null : readResult.Body);
        }

        if (readResult.Exceeded)
        {
            return Malformed(
                (int)response.StatusCode,
                $"Actor session response body exceeded the maximum allowed size of {MaxResponseBodyBytes} bytes.");
        }

        return ParseSuccessBody(readResult.Body!, (int)response.StatusCode);
    }

    private static async Task<BoundedBodyRead> ReadBodyWithLimitAsync(
        HttpContent content,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is { } declared && declared > maxBytes)
        {
            return BoundedBodyRead.LimitExceeded;
        }

        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var bytes = await ReadStreamWithLimitAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false);
            return bytes is null
                ? BoundedBodyRead.LimitExceeded
                : new BoundedBodyRead(Exceeded: false, DecodeString(bytes, content.Headers.ContentType?.CharSet));
        }
    }

    private static async Task<byte[]?> ReadStreamWithLimitAsync(
        Stream stream,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        using var buffered = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(Math.Min(maxBytes, 8 * 1024));
        try
        {
            while (true)
            {
                var toRead = Math.Min(buffer.Length, (maxBytes - (int)buffered.Length) + 1);
                var read = await stream.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                if (buffered.Length + read > maxBytes)
                {
                    return null;
                }

                await buffered.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return buffered.ToArray();
    }

    private static string DecodeString(byte[] bytes, string? charSet)
    {
        var encoding = ResolveEncoding(charSet);
        var text = encoding.GetString(bytes);
        return text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
    }

    private static Encoding ResolveEncoding(string? charSet)
    {
        if (string.IsNullOrWhiteSpace(charSet))
        {
            return Encoding.UTF8;
        }

        try
        {
            return Encoding.GetEncoding(charSet.Trim('"'));
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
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

        return new HonuaActorSessionOutcome
        {
            Status = HonuaActorSessionStatus.Verified,
            HttpStatus = httpStatus,
            Session = new HonuaAuthenticatedActorSession
            {
                ActorId = actorElement.GetString()!.Trim(),
                PersonalActorId = personalActorId,
            },
        };
    }

    private static HonuaActorSessionOutcome Malformed(int httpStatus, string message) => new()
    {
        Status = HonuaActorSessionStatus.MalformedResponse,
        HttpStatus = httpStatus,
        Message = message,
    };

    private readonly record struct BoundedBodyRead(bool Exceeded, string? Body)
    {
        public static BoundedBodyRead LimitExceeded => new(Exceeded: true, Body: null);
    }
}
