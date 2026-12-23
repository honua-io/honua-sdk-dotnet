// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Internal.Http;
using Honua.Sdk.Spec.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Spec;

/// <summary>
/// HTTP client implementation for the Honua spec workspace REST API.
/// </summary>
public sealed class HonuaSpecClient : IHonuaSpecClient
{
    private const string SpecPrefix = "/v1/spec";
    private const string ApplyTokenHeader = "X-Spec-Apply-Token";
    private const string ContentHashHeader = "X-Spec-Content-Hash";

    private readonly HttpClient _http;
    private readonly HonuaSpecClientOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaSpecClient"/> class.
    /// </summary>
    public HonuaSpecClient(HttpClient httpClient)
        : this(httpClient, Options.Create(new HonuaSpecClientOptions()))
    {
    }

    /// <summary>Initializes the client with the size limits in <paramref name="options"/>.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaSpecClient(HttpClient httpClient, IOptions<HonuaSpecClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _http = httpClient;
        _options = options.Value;
        HonuaSpecClientOptions.ValidateSizeLimits(_options);
    }

    /// <inheritdoc />
    public async Task<SpecValidateResponse> ValidateAsync(SpecValidateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var message = CreateJsonRequest($"{SpecPrefix}/validate", request, SpecJsonContext.Default.SpecValidateRequest);
        message.MarkRead();
        return await SendAsync(message, SpecJsonContext.Default.SpecValidateResponse, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<SpecPlanResponse> PlanAsync(SpecDocumentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var message = CreateJsonRequest($"{SpecPrefix}/plan", request, SpecJsonContext.Default.SpecDocumentRequest);
        message.MarkRead();
        return await SendAsync(message, SpecJsonContext.Default.SpecPlanResponse, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<SpecApplyStream> ApplyAsync(SpecDocumentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var message = CreateJsonRequest($"{SpecPrefix}/apply", request, SpecJsonContext.Default.SpecDocumentRequest);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        var response = await _http.SendOrFailAsync(message, cancellationToken).ConfigureAwait(false);
        var disposeResponse = true;
        try
        {
            var applyToken = TryGetHeader(response, ApplyTokenHeader);
            await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
            var events = ReadApplyEventsAsync(response, cancellationToken);
            disposeResponse = false;
            return new SpecApplyStream(applyToken, events, response);
        }
        finally
        {
            if (disposeResponse)
            {
                response.Dispose();
            }
        }
    }

    /// <inheritdoc />
    public async Task<SpecCancelResponse> CancelAsync(string applyToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(applyToken))
        {
            throw new ArgumentException("Apply token is required.", nameof(applyToken));
        }

        using var message = CreateJsonRequest($"{SpecPrefix}/cancel", new SpecCancelRequest { ApplyToken = applyToken }, SpecJsonContext.Default.SpecCancelRequest);
        return await SendAsync(message, SpecJsonContext.Default.SpecCancelResponse, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HonuaSpecArtifact> GetArtifactAsync(string hash, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(hash))
        {
            throw new ArgumentException("Content hash is required.", nameof(hash));
        }

        using var message = new HttpRequestMessage(
            HttpMethod.Get, CreateRequestUri($"{SpecPrefix}/artifact/{HonuaPathSegment.Escape(hash, nameof(hash))}"));
        using var response = await _http.SendOrFailAsync(message, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var bytes = await BoundedHttpContentReader
            .ReadSuccessBytesAsync(response, _options.MaxArtifactBytes, cancellationToken).ConfigureAwait(false);
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        var contentHash = TryGetHeader(response, ContentHashHeader) ?? hash;

        return new HonuaSpecArtifact
        {
            ContentHash = contentHash,
            ContentType = contentType,
            Content = bytes
        };
    }

    private static HttpRequestMessage CreateJsonRequest<TRequest>(string url, TRequest body, JsonTypeInfo<TRequest> typeInfo) =>
        new(HttpMethod.Post, CreateRequestUri(url)) { Content = JsonContent.Create(body, typeInfo) };

    private async Task<TResponse> SendAsync<TResponse>(
        HttpRequestMessage message,
        JsonTypeInfo<TResponse> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
        return Json.AnswerTo(message).Read(body, responseTypeInfo, "spec response");
    }

    private static HonuaResponseReader Json { get; } =
        new(static (message, failure) => new HonuaSpecException(message, failure));

    private async IAsyncEnumerable<SpecApplyEvent> ReadApplyEventsAsync(
        HttpResponseMessage response,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var text = new StreamReader(stream, Encoding.UTF8);
            var reader = new BoundedLineReader(text, () => EventTooLong(response));
            var data = new StringBuilder();
            var finished = false;

            while (await reader.ReadLineAsync(_options.MaxEventLength, cancellationToken).ConfigureAwait(false) is { } line)
            {
                if (line.Length == 0)
                {
                    if (data.Length > 0)
                    {
                        var json = data.ToString();
                        data.Clear();
                        var applied = ReadApplyEvent(json, response);
                        finished |= IsFinal(applied);
                        yield return applied;
                    }

                    continue;
                }

                if (line.StartsWith("data:", StringComparison.Ordinal))
                {
                    var separator = data.Length > 0 ? "\n" : string.Empty;
                    var payload = line.AsMemory("data:".Length).TrimStart();
                    if ((long)data.Length + separator.Length + payload.Length > _options.MaxEventLength)
                    {
                        throw EventTooLong(response);
                    }

                    data.Append(separator).Append(payload);
                }
            }

            if (data.Length > 0)
            {
                var applied = ReadApplyEvent(data.ToString(), response);
                finished |= IsFinal(applied);
                yield return applied;
            }

            if (!finished)
            {
                throw Json.AnswerTo(response.RequestMessage).Invalid(
                    "The spec apply stream ended before its final event. The apply may still be running on the server.");
            }
        }
        finally
        {
            response.Dispose();
        }
    }

    private HonuaSpecException EventTooLong(HttpResponseMessage response) => new(
        $"A spec apply event is longer than {_options.MaxEventLength} characters. The client option {nameof(HonuaSpecClientOptions.MaxEventLength)} sets this limit. The apply may still be running on the server.",
        HonuaHttpFailure.ResponseTooLarge(response));

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
    }

    private static void EnsureSuccess(HttpResponseMessage response, string body)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        SpecProblem? problem = null;
        try
        {
            problem = JsonSerializer.Deserialize(body, SpecJsonContext.Default.SpecProblem);
        }
        catch (JsonException)
        {
            // Non-JSON error body.
        }

        throw new HonuaSpecException(
            HttpProblemResponse.Explain(response, body, "Spec request failed."),
            HonuaHttpFailure.FromResponse(response, body))
        {
            Problem = problem,
        };
    }

    private static bool IsFinal(SpecApplyEvent applied) =>
        applied.Kind is SpecApplyEventKind.ApplyCompleted or SpecApplyEventKind.ApplyCancelled;

    private static SpecApplyEvent ReadApplyEvent(string json, HttpResponseMessage response)
        => Json.AnswerTo(response.RequestMessage).Read(json, SpecJsonContext.Default.SpecApplyEvent, "spec apply event");

    private static string? TryGetHeader(HttpResponseMessage response, string name)
    {
        return response.Headers.TryGetValues(name, out var values)
            ? values.FirstOrDefault()
            : null;
    }

    private static Uri CreateRequestUri(string url) => new(url, UriKind.RelativeOrAbsolute);
}
