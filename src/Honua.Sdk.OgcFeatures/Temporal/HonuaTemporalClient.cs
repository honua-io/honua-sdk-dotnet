// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Temporal.Exceptions;
using Honua.Sdk.OgcFeatures.Temporal.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures.Temporal;

/// <summary>HTTP client implementation for the Honua temporal history API (<c>/api/v1/temporal</c>).</summary>
public sealed class HonuaTemporalClient : IHonuaTemporalClient
{
    private const string BasePath = "/api/v1/temporal/services";
    private const string JsonMediaType = "application/json";

    private readonly HttpClient _http;

    /// <summary>Initializes a new instance of the <see cref="HonuaTemporalClient"/> class.</summary>
    public HonuaTemporalClient(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _http = httpClient;
    }

    /// <summary>Discovers whether a layer supports temporal history and which temporal operations are enabled.</summary>
    public Task<TemporalCapabilities> GetCapabilitiesAsync(
        string serviceId,
        int layerId,
        CancellationToken cancellationToken = default)
    {
        var path = $"{BuildLayerPath(serviceId, layerId)}/capabilities";
        return GetJsonAsync(path, TemporalJsonContext.Default.TemporalCapabilities, cancellationToken);
    }

    /// <summary>Reads a layer's collapsed feature states as of a generation or timestamp cursor.</summary>
    public Task<TemporalAsOfResult> QueryAsOfAsync(
        string serviceId,
        int layerId,
        TemporalAsOfRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var query = new StringBuilder();
        if (request?.Generation is { } generation)
        {
            AppendQuery(query, "generation", generation.ToString(CultureInfo.InvariantCulture));
        }

        if (request?.Timestamp is { } timestamp)
        {
            AppendQuery(query, "timestamp", timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        }

        if (request?.Limit is { } limit)
        {
            AppendQuery(query, "limit", limit.ToString(CultureInfo.InvariantCulture));
        }

        var path = AppendQueryString($"{BuildLayerPath(serviceId, layerId)}/as-of", query);
        return GetJsonAsync(path, TemporalJsonContext.Default.TemporalAsOfResult, cancellationToken);
    }

    /// <summary>Computes a classified, pageable diff of feature changes between two checkpoints.</summary>
    public Task<TemporalDiffResult> DiffAsync(
        string serviceId,
        int layerId,
        TemporalDiffRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.From);

        var query = new StringBuilder();
        AppendQuery(query, "from", request.From.ToQueryParameter());
        if (request.To is not null)
        {
            AppendQuery(query, "to", request.To.ToQueryParameter());
        }

        if (request.Limit is { } limit)
        {
            AppendQuery(query, "limit", limit.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(request.Cursor))
        {
            AppendQuery(query, "cursor", request.Cursor.Trim());
        }

        var path = AppendQueryString($"{BuildLayerPath(serviceId, layerId)}/diff", query);
        return GetJsonAsync(path, TemporalJsonContext.Default.TemporalDiffResult, cancellationToken);
    }

    /// <summary>Retrieves a feature's paged revision timeline with optional attribution metadata.</summary>
    public Task<TemporalTimelineResult> GetFeatureTimelineAsync(
        string serviceId,
        int layerId,
        TemporalTimelineRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var query = new StringBuilder();
        if (request.Limit is { } limit)
        {
            AppendQuery(query, "limit", limit.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(request.Cursor))
        {
            AppendQuery(query, "cursor", request.Cursor.Trim());
        }

        var featureSegment = request.FeatureId.ToString(CultureInfo.InvariantCulture);
        var path = AppendQueryString($"{BuildLayerPath(serviceId, layerId)}/features/{featureSegment}/timeline", query);
        return GetJsonAsync(path, TemporalJsonContext.Default.TemporalTimelineResult, cancellationToken);
    }

    /// <summary>Plans a governed rollback to a target checkpoint without modifying layer state.</summary>
    public Task<TemporalRollbackPlan> PlanRollbackAsync(
        string serviceId,
        int layerId,
        TemporalRollbackPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Checkpoint);

        var path = $"{BuildLayerPath(serviceId, layerId)}/rollback/plan";
        var body = new TemporalRollbackPlanRequestBody { Checkpoint = request.Checkpoint.ToRequestBody() };
        var json = JsonSerializer.Serialize(body, TemporalJsonContext.Default.TemporalRollbackPlanRequestBody);
        return PostJsonAsync(path, json, TemporalJsonContext.Default.TemporalRollbackPlan, cancellationToken);
    }

    /// <summary>Executes an approved rollback as a forward corrective job.</summary>
    public Task<TemporalRollbackJob> ExecuteRollbackAsync(
        string serviceId,
        int layerId,
        TemporalRollbackExecuteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Checkpoint);

        var path = $"{BuildLayerPath(serviceId, layerId)}/rollback";
        var body = new TemporalRollbackExecuteRequestBody
        {
            Checkpoint = request.Checkpoint.ToRequestBody(),
            Approved = request.Approved,
            Reason = request.Reason,
        };
        var json = JsonSerializer.Serialize(body, TemporalJsonContext.Default.TemporalRollbackExecuteRequestBody);
        return PostJsonAsync(path, json, TemporalJsonContext.Default.TemporalRollbackJob, cancellationToken);
    }

    private async Task<T> GetJsonAsync<T>(
        string path,
        JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.ParseAdd(JsonMediaType);
        return await SendAndDeserializeAsync(request, typeInfo, cancellationToken).ConfigureAwait(false);
    }

    private async Task<T> PostJsonAsync<T>(
        string path,
        string payload,
        JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(payload, Encoding.UTF8, JsonMediaType),
        };
        request.Headers.Accept.ParseAdd(JsonMediaType);
        return await SendAndDeserializeAsync(request, typeInfo, cancellationToken).ConfigureAwait(false);
    }

    private async Task<T> SendAndDeserializeAsync<T>(
        HttpRequestMessage request,
        JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
    {
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw CreateFailureException(response, body);
        }

        return JsonSerializer.Deserialize(body, typeInfo)
            ?? throw new HonuaTemporalException(
                HttpStatusCode.OK,
                $"Failed to deserialize temporal history response for '{typeof(T).Name}'.",
                body);
    }

    private static HonuaTemporalException CreateFailureException(HttpResponseMessage response, string body)
    {
        var message = HonuaProblemDetailsParser.ResolveMessage(
            body,
            response.ReasonPhrase ?? "Honua temporal history request failed.",
            out var problem);

        return new HonuaTemporalException(response.StatusCode, message, body)
        {
            ProblemType = problem?.Type,
            ProblemTitle = problem?.Title,
            ProblemDetail = problem?.Detail,
        }.WithFailureReceipt(HonuaFailureReceiptFactory.FromHttpResponse(response, body));
    }

    private static string BuildLayerPath(string serviceId, int layerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        ArgumentOutOfRangeException.ThrowIfNegative(layerId);

        var escapedService = HonuaPathSegment.Escape(serviceId, nameof(serviceId));
        var layerSegment = layerId.ToString(CultureInfo.InvariantCulture);
        return $"{BasePath}/{escapedService}/layers/{layerSegment}";
    }

    private static void AppendQuery(StringBuilder query, string name, string value)
    {
        if (query.Length > 0)
        {
            query.Append('&');
        }

        query.Append(Uri.EscapeDataString(name));
        query.Append('=');
        query.Append(Uri.EscapeDataString(value));
    }

    private static string AppendQueryString(string path, StringBuilder query)
        => query.Length == 0 ? path : string.Concat(path, "?", query.ToString());
}
