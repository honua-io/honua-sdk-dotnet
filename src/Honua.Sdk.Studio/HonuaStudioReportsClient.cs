// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Studio;
using Honua.Sdk.Studio.Exceptions;
using Honua.Sdk.Studio.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Studio;

/// <summary>
/// HTTP client implementation for Console Studio analysis reports.
/// </summary>
public sealed class HonuaStudioReportsClient : IHonuaStudioReportsClient
{
    private const string BasePath = "/api/v1/analysis/reports";
    private readonly HttpClient _http;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaStudioReportsClient"/> class.
    /// </summary>
    /// <param name="httpClient">HTTP client configured with base address and auth handlers.</param>
    public HonuaStudioReportsClient(HttpClient httpClient)
    {
        _http = httpClient;
    }

    /// <inheritdoc />
    public async Task<HonuaAnalysisReport> GetReportAsync(string jobId, CancellationToken cancellationToken = default)
    {
        EnsureId(jobId, nameof(jobId));

        using var response = await _http.GetAsync(
            CreateRequestUri($"{BasePath}/{HonuaPathSegment.Escape(jobId, nameof(jobId))}"),
            cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw CreateApiException(response, body);
        }

        HonuaAnalysisReport? report;
        try
        {
            report = JsonSerializer.Deserialize(body, StudioJsonContext.Default.HonuaAnalysisReport);
        }
        catch (JsonException ex)
        {
            throw new HonuaStudioContractException(
                "Failed to deserialize the analysis report envelope.",
                "GetReport",
                body,
                ex);
        }

        return report
            ?? throw new HonuaStudioContractException(
                "Server returned an empty analysis report envelope.",
                "GetReport",
                body);
    }

    /// <inheritdoc />
    public async Task<HonuaRenderedReport> RenderReportAsync(
        string jobId,
        HonuaReportRenderFormat format,
        CancellationToken cancellationToken = default)
    {
        EnsureId(jobId, nameof(jobId));

        var (formatValue, acceptMediaType) = format switch
        {
            HonuaReportRenderFormat.Markdown => ("md", "text/markdown"),
            HonuaReportRenderFormat.Html => ("html", "text/html"),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported render format.")
        };

        using var message = new HttpRequestMessage(
            HttpMethod.Get,
            CreateRequestUri($"{BasePath}/{HonuaPathSegment.Escape(jobId, nameof(jobId))}/render?format={formatValue}"));
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(acceptMediaType));

        using var response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw CreateApiException(response, body);
        }

        var mediaType = response.Content.Headers.ContentType?.MediaType ?? acceptMediaType;
        return new HonuaRenderedReport
        {
            JobId = jobId,
            Format = format,
            MediaType = mediaType,
            Content = body
        };
    }

    private static HonuaStudioApiException CreateApiException(HttpResponseMessage response, string body)
    {
        var receipt = Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpResponse(response, body);
        if (TryParseProblem(body, out var problem) && problem is not null)
        {
            var message = problem.Detail ?? problem.Title ?? "Studio API request failed.";
            return new HonuaStudioApiException(response.StatusCode, message, body, problem.Title, problem.Detail)
                .WithFailureReceipt(receipt);
        }

        return new HonuaStudioApiException(response.StatusCode, "Studio API request failed.", body)
            .WithFailureReceipt(receipt);
    }

    private static bool TryParseProblem(string body, out StudioProblem? problem)
    {
        try
        {
            problem = JsonSerializer.Deserialize(body, StudioJsonContext.Default.StudioProblem);
            return problem is not null;
        }
        catch (JsonException)
        {
            // Body is not a parseable problem-details document; the caller falls back to a generic message.
            problem = null;
            return false;
        }
    }

    private static Uri CreateRequestUri(string url) => new(url, UriKind.RelativeOrAbsolute);

    private static void EnsureId(string value, string parameterName)
        => _ = HonuaPathSegment.Escape(value, parameterName);
}
