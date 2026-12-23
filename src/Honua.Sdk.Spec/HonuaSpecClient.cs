// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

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

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaSpecClient"/> class.
    /// </summary>
    public HonuaSpecClient(HttpClient httpClient)
    {
        _http = httpClient;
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

        var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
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

        using var response = await _http.GetAsync(
            CreateRequestUri($"{SpecPrefix}/artifact/{HonuaPathSegment.Escape(hash, nameof(hash))}"),
            cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            // Error bodies are problem-details JSON; only read them as a string
            // on failure so the success path streams binary bytes directly.
            var errorBody = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
            EnsureSuccess(response, errorBody);
        }

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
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

    private static async IAsyncEnumerable<SpecApplyEvent> ReadApplyEventsAsync(
        HttpResponseMessage response,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var data = new StringBuilder();
            var finished = false;

            while (true)
            {
                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null)
                {
                    break;
                }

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
                    if (data.Length > 0)
                    {
                        data.Append('\n');
                    }

                    data.Append(line.AsSpan("data:".Length).TrimStart());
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
            problem?.Detail ?? problem?.Title ?? HttpProblemResponse.ReasonOr(response, "Spec request failed."),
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
