// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Internal;
using Honua.Sdk.Coverages.Wcs.Models;
using Honua.Sdk.Coverages.Wcs.Parsing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Coverages.Wcs;

/// <summary>HTTP client for the Honua OGC WCS 2.0.1 KVP surface and <see cref="IHonuaRasterDataClient"/>.</summary>
public sealed partial class HonuaWcsClient : IHonuaWcsClient, IHonuaRasterDataClient
{
    private const string ServiceIdPlaceholder = "{serviceId}";
    private const string UnsupportedStatisticsReason =
        "OGC WCS 2.0 does not expose a server-side raster coverage statistics operation.";

    private static readonly RasterDataCapabilities CapabilitiesValue = new()
    {
        SupportsMetadata = true,
        SupportsBandMetadata = true,
        SupportsCoverageStatistics = false,
        SupportsHistograms = false,
        SupportsMosaicRules = false,
        SupportsTimeSlices = true,
        SupportsNoDataMasks = true,
        SupportsWindowReads = true,
        NativeSurface = "OGC WCS 2.0.1",
    };

    private readonly HttpClient _http;
    private readonly HonuaWcsClientOptions _options;

    /// <summary>Initializes a new instance of <see cref="HonuaWcsClient"/> using DI options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaWcsClient(HttpClient httpClient, IOptions<HonuaWcsClientOptions> options)
        : this(httpClient, GetOptionsValue(options))
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaWcsClient"/> with explicit options.</summary>
    public HonuaWcsClient(HttpClient httpClient, HonuaWcsClientOptions options)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <summary>Stable provider name for diagnostics and adapter selection.</summary>
    public string ProviderName => "honua.wcs";

    /// <summary>Provider capabilities for raster data operations.</summary>
    public RasterDataCapabilities RasterCapabilities => CapabilitiesValue;

    /// <summary>Executes a WCS 2.0 <c>GetCapabilities</c> request.</summary>
    public async Task<WcsCapabilities> GetCapabilitiesAsync(
        string? serviceId = null,
        WcsCapabilitiesRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var parameters = new List<(string Key, string? Value)>
        {
            ("SERVICE", "WCS"),
            ("VERSION", WcsQueryBuilder.WcsVersion),
            ("REQUEST", "GetCapabilities"),
        };

        if (request?.AcceptVersions is { Count: > 0 } acceptVersions)
        {
            parameters.Add(("ACCEPTVERSIONS", WcsQueryBuilder.JoinNonEmpty(acceptVersions)));
        }

        if (request?.AcceptFormats is { Count: > 0 } acceptFormats)
        {
            parameters.Add(("ACCEPTFORMATS", WcsQueryBuilder.JoinNonEmpty(acceptFormats)));
        }

        if (request?.Sections is { Count: > 0 } sections)
        {
            parameters.Add(("SECTIONS", WcsQueryBuilder.JoinNonEmpty(sections)));
        }

        var url = ResolveEndpointPath(serviceId) + CoverageQueryHelpers.BuildQueryString(parameters);
        var body = await GetXmlStringAsync(url, cancellationToken).ConfigureAwait(false);
        return WcsXmlParser.ParseCapabilities(body);
    }

    /// <summary>Executes a WCS 2.0 <c>DescribeCoverage</c> request for a single coverage.</summary>
    public async Task<WcsCoverageDescription> DescribeCoverageAsync(
        string coverageId,
        string? serviceId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(coverageId))
        {
            throw new ArgumentException("Coverage id is required.", nameof(coverageId));
        }

        var descriptions = await DescribeCoverageAsync([coverageId], serviceId, cancellationToken).ConfigureAwait(false);
        if (descriptions.Count == 0)
        {
            throw new HonuaWcsException(
                HttpStatusCode.NotFound,
                $"WCS DescribeCoverage returned no description for coverage '{coverageId}'.");
        }

        return descriptions[0];
    }

    /// <summary>Executes a WCS 2.0 <c>DescribeCoverage</c> request for one or more coverages.</summary>
    public async Task<IReadOnlyList<WcsCoverageDescription>> DescribeCoverageAsync(
        IReadOnlyList<string> coverageIds,
        string? serviceId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(coverageIds);
        var ids = coverageIds
            .Where(static id => !string.IsNullOrWhiteSpace(id))
            .Select(static id => id.Trim())
            .ToArray();
        if (ids.Length == 0)
        {
            throw new ArgumentException("At least one non-empty coverage id is required.", nameof(coverageIds));
        }

        var parameters = new List<(string Key, string? Value)>
        {
            ("SERVICE", "WCS"),
            ("VERSION", WcsQueryBuilder.WcsVersion),
            ("REQUEST", "DescribeCoverage"),
            ("COVERAGEID", string.Join(',', ids)),
        };

        var url = ResolveEndpointPath(serviceId) + CoverageQueryHelpers.BuildQueryString(parameters);
        var body = await GetXmlStringAsync(url, cancellationToken).ConfigureAwait(false);
        return WcsXmlParser.ParseCoverageDescriptions(body);
    }

    /// <summary>Executes a WCS 2.0 <c>GetCoverage</c> request returning a streaming coverage response.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "HTTP response lifetime is transferred to the ResponseOwningStream owned by the returned WcsCoverageResponse.")]
    public async Task<WcsCoverageResponse> GetCoverageAsync(
        WcsGetCoverageRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.CoverageId))
        {
            throw new ArgumentException("CoverageId is required.", nameof(request));
        }

        var url = ResolveEndpointPath(request.ServiceId) + WcsQueryBuilder.BuildGetCoverageQuery(request);
        var response = await _http.GetAsync(
            CreateRequestUri(url),
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        var contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
        var requestedXml = request.Format.Contains("xml", StringComparison.OrdinalIgnoreCase);
        var unexpectedXml = !requestedXml && contentType.Contains("xml", StringComparison.OrdinalIgnoreCase);

        if (!response.IsSuccessStatusCode || unexpectedXml)
        {
            using (response)
            {
                var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
                ThrowForFailure(response, body, unexpectedXml ? request.Format : null);
            }
        }

        try
        {
            var rawStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var ownedStream = new ResponseOwningStream(rawStream, response);
            return new WcsCoverageResponse(
                ownedStream,
                response.Content.Headers.ContentType?.MediaType,
                response.Content.Headers.ContentLength);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private string ResolveEndpointPath(string? serviceId)
    {
        var template = string.IsNullOrWhiteSpace(_options.EndpointPathTemplate)
            ? "/ogc/wcs/{serviceId}"
            : _options.EndpointPathTemplate.Trim();

        var path = template.AsSpan().StartsWith("/", StringComparison.Ordinal) ? template : "/" + template;
        if (!path.Contains(ServiceIdPlaceholder, StringComparison.Ordinal))
        {
            return path;
        }

        var resolvedServiceId = string.IsNullOrWhiteSpace(serviceId)
            ? _options.DefaultServiceId
            : serviceId;
        if (string.IsNullOrWhiteSpace(resolvedServiceId))
        {
            throw new ArgumentException(
                "A WCS service id is required when EndpointPathTemplate contains '{serviceId}'. Pass serviceId or set HonuaWcsClientOptions.DefaultServiceId.",
                nameof(serviceId));
        }

        var escaped = HonuaPathSegment.Escape(resolvedServiceId.Trim(), nameof(serviceId));
        return path.Replace(ServiceIdPlaceholder, escaped, StringComparison.Ordinal);
    }

    private async Task<string> GetXmlStringAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);

        if (CoverageErrorHelper.IsBudgetExceeded(response.StatusCode, body))
        {
            throw CoverageErrorHelper.CreateBudgetException(response, body);
        }

        var report = WcsXmlParser.TryParseExceptionReport(body);
        if (report is not null)
        {
            throw CreateWcsException(response, report, body);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HonuaWcsException(
                response.StatusCode,
                $"WCS request failed with status {(int)response.StatusCode}.",
                new HonuaWcsErrorDetails
                {
                    ResponseBody = body,
                    FailureReceipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body),
                });
        }

        return body;
    }

    private static void ThrowForFailure(HttpResponseMessage response, string body, string? expectedFormat)
    {
        if (CoverageErrorHelper.IsBudgetExceeded(response.StatusCode, body))
        {
            throw CoverageErrorHelper.CreateBudgetException(response, body);
        }

        var report = WcsXmlParser.TryParseExceptionReport(body);
        if (report is not null)
        {
            throw CreateWcsException(response, report, body);
        }

        HonuaFailureReceipt receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body);
        if (expectedFormat is not null)
        {
            var actual = response.Content.Headers.ContentType?.MediaType ?? "unknown";
            throw new HonuaWcsException(
                response.StatusCode,
                $"Expected coverage format '{expectedFormat}' but received '{actual}'.",
                new HonuaWcsErrorDetails { ResponseBody = body, FailureReceipt = receipt });
        }

        throw new HonuaWcsException(
            response.StatusCode,
            $"WCS request failed with status {(int)response.StatusCode}.",
            new HonuaWcsErrorDetails { ResponseBody = body, FailureReceipt = receipt });
    }

    private static HonuaWcsException CreateWcsException(
        HttpResponseMessage response,
        WcsExceptionReport report,
        string body)
        => new(
            response.StatusCode,
            report.ExceptionText ?? $"WCS exception: {report.ExceptionCode}",
            new HonuaWcsErrorDetails
            {
                ResponseBody = body,
                ExceptionCode = report.ExceptionCode,
                Locator = report.Locator,
                FailureReceipt = HonuaFailureReceiptFactory.FromOwsResponse(response, body, report.ExceptionCode),
            });

    private static Uri CreateRequestUri(string url) => new(url, UriKind.RelativeOrAbsolute);

    private static HonuaWcsClientOptions GetOptionsValue(IOptions<HonuaWcsClientOptions> options)
        => options?.Value ?? throw new ArgumentNullException(nameof(options));
}
