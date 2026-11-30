// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Models;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Coverages.Wcs.Models;
using Microsoft.Extensions.Options;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class HonuaRasterBudgetPromotionTests
{
    [Fact]
    public void DefaultProcessId_MatchesServerCatalogContract()
    {
        Assert.Equal("raster.resample", HonuaRasterPromotionHint.DefaultProcessId);
    }

    [Theory]
    [InlineData("/ogc/processes/processes/raster.resample/execution", "raster.resample")]
    [InlineData("/ogc/processes/raster.resample/execution", "raster.resample")]
    [InlineData("https://honua.example.com/ogc/processes/processes/raster.clip%2Ffast/execution?async=true", "raster.clip/fast")]
    [InlineData("/ogc/coverages/collections/dem", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void TryExtractProcessId_ParsesExecutionUrls(string? rawTarget, string? expected)
    {
        Assert.Equal(expected, HonuaRasterPromotionHint.TryExtractProcessId(rawTarget));
    }

    [Fact]
    public async Task OgcCoverages_413BudgetExceeded_PopulatesStructuredPromotionAndReceipt()
    {
        const string payload = """
            {
              "type": "https://honua.io/problems/raster-budget-exceeded",
              "title": "Payload Too Large",
              "status": 413,
              "detail": "Requested output cells exceed synchronous budget.",
              "code": "RASTER_BUDGET_EXCEEDED",
              "surface": "ogc-coverages",
              "operation": "GetCoverage",
              "dimension": "outputCells",
              "requested": 16000000,
              "limit": 4194304,
              "retryable": false,
              "promotion": {
                "processId": "raster.resample",
                "submitUrl": "/ogc/processes/processes/raster.resample/execution",
                "guidance": "Submit this coverage export as an async OGC Processes job."
              }
            }
            """;

        using RecordingHttpMessageHandler handler = new(_ =>
        {
            HttpResponseMessage response = new(HttpStatusCode.RequestEntityTooLarge)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/problem+json"),
            };
            response.Headers.Add("X-Correlation-ID", "corr-413");
            return response;
        });

        using HttpClient http = new(handler) { BaseAddress = new Uri("https://honua.example.com") };
        HonuaOgcCoveragesClient client = new(http, Options.Create(new HonuaCoveragesClientOptions()));

        HonuaRasterBudgetException ex = await Assert.ThrowsAsync<HonuaRasterBudgetException>(
            () => client.GetCoverageAsync("dem", new OgcCoverageRequest()));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, ex.StatusCode);
        Assert.Equal("outputCells", ex.Dimension);
        Assert.Equal(16_000_000L, ex.Requested);
        Assert.Equal(4_194_304L, ex.Limit);
        Assert.Equal("ogc-coverages", ex.Surface);
        Assert.Equal("GetCoverage", ex.Operation);
        Assert.Equal("RASTER_BUDGET_EXCEEDED", ex.Code);
        Assert.NotNull(ex.Promotion);
        Assert.Equal("raster.resample", ex.Promotion.ProcessId);
        Assert.Equal("/ogc/processes/processes/raster.resample/execution", ex.Promotion.SubmitUrl);
        Assert.Equal("Submit this coverage export as an async OGC Processes job.", ex.Promotion.Guidance);
        Assert.NotNull(ex.FailureReceipt);
        Assert.Equal(413, ex.FailureReceipt.TransportStatus);
        Assert.Equal("RASTER_BUDGET_EXCEEDED", ex.MachineCode);
        Assert.Equal("corr-413", ex.CorrelationId);
        Assert.False(ex.Retryable);
    }

    [Fact]
    public async Task OgcCoverages_429ConcurrencyExceeded_ThrowsBudgetExceptionWithRetryAfter()
    {
        const string payload = """
            {
              "type": "https://honua.io/problems/raster-concurrency-exceeded",
              "title": "Too Many Requests",
              "status": 429,
              "detail": "Raster render concurrency limit reached.",
              "code": "RASTER_CONCURRENCY_EXCEEDED",
              "surface": "ogc-coverages",
              "operation": "GetCoverage",
              "retryable": true,
              "retryAfterSeconds": 7,
              "promotion": {
                "submitUrl": "/ogc/processes/processes/raster.resample/execution",
                "guidance": "Retry later or submit an async job."
              }
            }
            """;

        using RecordingHttpMessageHandler handler = new(_ =>
        {
            HttpResponseMessage response = new(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/problem+json"),
            };
            response.Headers.Add("Retry-After", "7");
            return response;
        });

        using HttpClient http = new(handler) { BaseAddress = new Uri("https://honua.example.com") };
        HonuaOgcCoveragesClient client = new(http, Options.Create(new HonuaCoveragesClientOptions()));

        HonuaRasterBudgetException ex = await Assert.ThrowsAsync<HonuaRasterBudgetException>(
            () => client.GetCoverageAsync("dem", new OgcCoverageRequest()));

        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
        Assert.Equal("RASTER_CONCURRENCY_EXCEEDED", ex.Code);
        Assert.Equal(HonuaFailureKind.Throttled, ex.FailureKind);
        Assert.True(ex.Retryable);
        Assert.Equal(TimeSpan.FromSeconds(7), ex.RetryAfter);
        Assert.NotNull(ex.Promotion);
        Assert.Equal("raster.resample", ex.Promotion.ProcessId);
    }

    [Fact]
    public async Task OgcCoverages_NonRaster429_ThrowsCoveragesExceptionWithReceipt()
    {
        using RecordingHttpMessageHandler handler = new(_ =>
        {
            HttpResponseMessage response = RecordingHttpMessageHandler.JsonResponse(
                """{"title":"Too Many Requests","detail":"API rate limit exceeded."}""",
                HttpStatusCode.TooManyRequests);
            response.Headers.Add("Retry-After", "15");
            return response;
        });

        using HttpClient http = new(handler) { BaseAddress = new Uri("https://honua.example.com") };
        HonuaOgcCoveragesClient client = new(http, Options.Create(new HonuaCoveragesClientOptions()));

        HonuaCoveragesException ex = await Assert.ThrowsAsync<HonuaCoveragesException>(
            () => client.GetLandingPageAsync());

        Assert.Equal(HonuaFailureKind.Throttled, ex.FailureKind);
        Assert.True(ex.Retryable);
        Assert.Equal(TimeSpan.FromSeconds(15), ex.RetryAfter);
    }

    [Fact]
    public async Task Wcs_429OwsExceptionReport_ThrowsRasterBudgetException()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/2.0" version="2.0.0">
              <ows:Exception exceptionCode="NoApplicableCode" locator="concurrency">
                <ows:ExceptionText>WCS concurrency limit exceeded.</ows:ExceptionText>
              </ows:Exception>
            </ows:ExceptionReport>
            """;

        using RecordingHttpMessageHandler handler = new(_ =>
        {
            HttpResponseMessage response = RecordingHttpMessageHandler.XmlResponse(xml, HttpStatusCode.TooManyRequests);
            response.Headers.Add("Retry-After", "5");
            return response;
        });

        using HttpClient http = new(handler) { BaseAddress = new Uri("https://honua.example.com") };
        HonuaWcsClient client = new(http, Options.Create(new HonuaWcsClientOptions { DefaultServiceId = "dem" }));

        HonuaRasterBudgetException ex = await Assert.ThrowsAsync<HonuaRasterBudgetException>(
            () => client.GetCoverageAsync(new WcsGetCoverageRequest { CoverageId = "elev" }));

        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
        Assert.Equal("wcs", ex.Surface);
        Assert.Equal("concurrency", ex.Dimension);
        Assert.Equal("NoApplicableCode", ex.ExceptionCode);
        Assert.Equal(HonuaFailureKind.Throttled, ex.FailureKind);
        Assert.Equal(TimeSpan.FromSeconds(5), ex.RetryAfter);
    }

    [Fact]
    public void GeoServicesDetailArrayPayload_ParsesBreachAndPromotionHint()
    {
        const string geoServicesJson = """
            {
              "error": {
                "code": 413,
                "message": "Raster export exceeded output cell budget.",
                "details": [
                  "dimension=outputCells; requested=5000000; limit=1000000",
                  "promotion=/ogc/processes/processes/raster.resample/execution",
                  "Submit via OGC API Processes for async execution."
                ]
              }
            }
            """;

        HonuaRasterBudgetException ex = new(
            HttpStatusCode.RequestEntityTooLarge,
            "Raster export exceeded output cell budget.",
            new HonuaRasterBudgetDetails { ResponseBody = geoServicesJson });

        Assert.Equal("outputCells", ex.Dimension);
        Assert.Equal(5_000_000L, ex.Requested);
        Assert.Equal(1_000_000L, ex.Limit);
        Assert.Equal("imageserver", ex.Surface);
        Assert.NotNull(ex.Promotion);
        Assert.Equal("raster.resample", ex.Promotion.ProcessId);
        Assert.Equal("/ogc/processes/processes/raster.resample/execution", ex.Promotion.SubmitUrl);
        Assert.Equal("Submit via OGC API Processes for async execution.", ex.Promotion.Guidance);
    }

    [Fact]
    public async Task OgcCoverages_429WithoutRetryAfterHeader_PreservesBodyRetryAfterSeconds()
    {
        const string payload = """
            {
              "type": "https://honua.io/problems/raster-concurrency-exceeded",
              "title": "Too Many Requests",
              "status": 429,
              "code": "RASTER_CONCURRENCY_EXCEEDED",
              "surface": "ogc-coverages",
              "retryable": true,
              "retryAfterSeconds": 9
            }
            """;

        using RecordingHttpMessageHandler handler = new(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/problem+json"),
        });

        using HttpClient http = new(handler) { BaseAddress = new Uri("https://honua.example.com") };
        HonuaOgcCoveragesClient client = new(http, Options.Create(new HonuaCoveragesClientOptions()));

        HonuaRasterBudgetException ex = await Assert.ThrowsAsync<HonuaRasterBudgetException>(
            () => client.GetCoverageAsync("dem", new OgcCoverageRequest()));

        Assert.Equal(TimeSpan.FromSeconds(9), ex.RetryAfter);
        Assert.Equal(TimeSpan.FromSeconds(9), ex.FailureReceipt?.RetryAfter);
    }
}
