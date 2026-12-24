// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Tests.Printing;

public sealed class HonuaPrintingClientTests
{
    [Fact]
    public async Task GetServiceInfoAsync_DeserializesParametersAndChoiceLists()
    {
        Uri? uri = null;
        var client = CreateClient(request =>
        {
            uri = request.RequestUri;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse("""
            {
              "name": "Export Web Map Task",
              "displayName": "Export Web Map",
              "parameters": [
                {
                  "name": "Format",
                  "dataType": "GPString",
                  "displayName": "Format",
                  "direction": "esriGPParameterDirectionInput",
                  "defaultValue": "PNG32",
                  "choiceList": ["PDF", "PNG32", "JPG"]
                },
                {
                  "name": "Layout_Template",
                  "dataType": "GPString",
                  "displayName": "Layout Template",
                  "direction": "esriGPParameterDirectionInput",
                  "defaultValue": "MAP_ONLY",
                  "choiceList": ["MAP_ONLY", "A4 Portrait"]
                }
              ]
            }
            """));
        });

        var info = await client.GetServiceInfoAsync();

        Assert.Equal("http://localhost:5000/rest/services/Utilities/PrintingTools/GPServer/Export%20Web%20Map%20Task", uri?.AbsoluteUri);
        Assert.Equal("Export Web Map Task", info.Name);
        Assert.Equal(2, info.Parameters.Count);
        Assert.Equal(["PDF", "PNG32", "JPG"], info.Parameters[0].ChoiceList);
    }

    private const string LayoutTemplatesJson = """
        {
          "results": [{
            "paramName": "Output_JSON",
            "dataType": "GPString",
            "value": [
              {
                "layoutTemplate": "MAP_ONLY", "pageSize": [8.5, 11], "pageUnits": "inches", "webMapFrameSize": [8.5, 11],
                "layoutOptions": { "titleText": { "type": "esriLayoutTextElement", "isVisible": false } }
              },
              {
                "layoutTemplate": "A4 Portrait", "pageSize": [8.268, 11.693], "pageUnits": "inches", "webMapFrameSize": [5.157, 9.526],
                "layoutOptions": { "titleText": { "type": "esriLayoutTextElement", "isVisible": true } }
              }
            ]
          }],
          "messages": []
        }
        """;

    private const string ExportResultJson = """
        {
          "results": [{ "paramName": "Output_File", "dataType": "GPDataFile", "value": { "url": "/rest/services/Utilities/PrintingTools/temp/abc.pdf" } }],
          "messages": [{ "type": "esriJobMessageTypeWarning", "description": "baseMap omitted" }]
        }
        """;

    [Fact]
    public async Task ListTemplatesAsync_ParsesGpLayoutTemplatesInfoPayload()
    {
        Uri? uri = null;
        var client = CreateClient(request =>
        {
            uri = request.RequestUri;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(LayoutTemplatesJson));
        });

        var templates = await client.ListTemplatesAsync();

        Assert.Equal(
            "http://localhost:5000/rest/services/Utilities/PrintingTools/GPServer/Get%20Layout%20Templates%20Info%20Task/execute",
            uri?.AbsoluteUri);
        Assert.Equal(2, templates.Count);
        Assert.Equal(PrintLayoutTemplates.MapOnly, templates[0].LayoutTemplate);
        Assert.Equal([8.5, 11], templates[0].MapFrameSize);
        Assert.False(templates[0].LayoutOptions?.TitleText?.IsVisible);
        Assert.Equal(PrintLayoutTemplates.A4Portrait, templates[1].LayoutTemplate);
        Assert.True(templates[1].LayoutOptions?.TitleText?.IsVisible);
    }

    [Fact]
    public async Task ExportMapAsync_SendsFormPayloadWithJsonFormatAndParsesOutputUrl()
    {
        Dictionary<string, string>? form = null;
        Uri? uri = null;
        HttpMethod? method = null;
        var client = CreateClient(async request =>
        {
            uri = request.RequestUri;
            method = request.Method;
            form = await ReadFormAsync(request);
            return TestHelpers.CreateRawJsonResponse(ExportResultJson);
        });

        var result = await client.ExportMapAsync(new PrintMapRequest
        {
            Map = CreateSampleMapDefinition(),
            Format = PrintOutputFormat.Pdf,
            LayoutTemplate = PrintLayoutTemplates.LetterAnsiALandscape,
        });

        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal(
            "http://localhost:5000/rest/services/Utilities/PrintingTools/GPServer/Export%20Web%20Map%20Task/execute",
            uri?.AbsoluteUri);
        Assert.NotNull(form);
        Assert.Equal("json", form["f"]);
        Assert.Equal("PDF", form["Format"]);
        Assert.Equal(PrintLayoutTemplates.LetterAnsiALandscape, form["Layout_Template"]);

        using var mapDoc = JsonDocument.Parse(form["Web_Map_as_JSON"]);
        Assert.Equal(4326, mapDoc.RootElement.GetProperty("mapOptions").GetProperty("extent").GetProperty("spatialReference").GetProperty("wkid").GetInt32());
        Assert.Equal("Parcels", mapDoc.RootElement.GetProperty("operationalLayers")[0].GetProperty("title").GetString());
        Assert.Equal("/rest/services/Utilities/PrintingTools/temp/abc.pdf", result.OutputUrl);
        Assert.Single(result.Messages);
    }

    [Fact]
    public async Task ExportMapFileAsync_ReturnsBoundedBinaryArtifactWithFilename()
    {
        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.7 sample");
        Dictionary<string, string>? form = null;
        var client = CreateClient(async request =>
        {
            form = await ReadFormAsync(request);
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(pdfBytes),
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
            {
                FileName = "\"../export.pdf\"",
            };
            return response;
        });

        using var file = await client.ExportMapFileAsync(new PrintMapRequest
        {
            RawMapJson = """{"mapOptions":{"extent":{"xmin":-1,"ymin":-1,"xmax":1,"ymax":1}},"exportOptions":{"outputSize":[400,300]}}""",
            Format = PrintOutputFormat.Pdf,
        });

        Assert.NotNull(form);
        Assert.False(form.ContainsKey("f"));
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal("export.pdf", file.FileName);
        Assert.Equal(pdfBytes.Length, file.ContentLength);
        Assert.Equal(pdfBytes, file.Bytes.ToArray());
    }

    [Fact]
    public async Task ExportMapFileAsync_GeoServices200ErrorEnvelope_ThrowsHonuaFeatureServerException()
    {
        var client = CreateClient(_ => Task.FromResult(
            TestHelpers.CreateGeoServicesErrorResponse(402, "Payment Required", ["PDF output requires Pro."])));

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.ExportMapFileAsync(new PrintMapRequest
            {
                Map = CreateSampleMapDefinition(),
                Format = PrintOutputFormat.Pdf,
            }));

        Assert.Equal(HttpStatusCode.OK, ex.StatusCode);
        Assert.Equal(402, ex.GeoServicesErrorCode);
    }

    [Fact]
    public async Task AsyncJobLifecycle_SubmitPollFetchAndDownload_WorksEndToEnd()
    {
        var statusCalls = 0;
        var pngBytes = new byte[] { 137, 80, 78, 71, 1, 2, 3 };
        var client = CreateClient(request => RouteAsyncPrintJob(request, pngBytes, ref statusCalls));

        var submission = await client.SubmitJobAsync(new PrintMapRequest
        {
            Map = CreateSampleMapDefinition(),
            Format = PrintOutputFormat.Png32,
        });
        Assert.Equal("job-42", submission.JobId);
        Assert.Equal(PrintJobStatuses.Submitted, submission.JobStatus);

        var finalStatus = await client.WaitForJobAsync(
            submission.JobId!,
            new PrintJobPollOptions { PollInterval = TimeSpan.FromMilliseconds(5), Timeout = TimeSpan.FromSeconds(5) });
        Assert.True(finalStatus.IsSucceeded);
        Assert.True(finalStatus.IsTerminal);
        Assert.Equal("results/Output_File", finalStatus.OutputParamUrl);
        Assert.Equal(2, statusCalls);

        var outputParam = await client.GetJobResultAsync(submission.JobId!);
        Assert.Equal("Output_File", outputParam.ParamName);
        Assert.Equal("http://localhost:5000/files/job-42.png", outputParam.Url);

        using var artifact = await client.DownloadOutputFileAsync(new Uri(outputParam.Url!));
        Assert.Equal("image/png", artifact.ContentType);
        Assert.Equal(pngBytes, artifact.Bytes.ToArray());
    }

    private static Task<HttpResponseMessage> RouteAsyncPrintJob(HttpRequestMessage request, byte[] pngBytes, ref int statusCalls)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/submitJob", StringComparison.Ordinal))
        {
            return Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"jobId":"job-42","jobStatus":"esriJobSubmitted"}""", HttpStatusCode.Accepted));
        }

        if (path.EndsWith("/jobs/job-42", StringComparison.Ordinal))
        {
            var payload = ++statusCalls == 1
                ? """{"jobId":"job-42","jobStatus":"esriJobExecuting","messages":[{"type":"esriJobMessageTypeInformative","description":"Rendering"}]}"""
                : """{"jobId":"job-42","jobStatus":"esriJobSucceeded","messages":[],"results":{"Output_File":{"paramUrl":"results/Output_File"}}}""";
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(payload));
        }

        if (path.EndsWith("/jobs/job-42/results/Output_File", StringComparison.Ordinal))
        {
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(
                """{"paramName":"Output_File","dataType":"GPDataFile","value":{"url":"http://localhost:5000/files/job-42.png"}}"""));
        }

        return Task.FromResult(CreateBinaryResponse(pngBytes, "image/png"));
    }

    [Fact]
    public async Task WaitForJobAsync_JobThatTheServerTimedOut_EndsTheWait()
    {
        var client = CreateClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"jobId":"slow-1","jobStatus":"esriJobTimedOut"}""")));

        var status = await client.WaitForJobAsync("slow-1", new PrintJobPollOptions { MaxPolls = 1 });

        Assert.True(status.IsTimedOut);
        Assert.False(status.IsSucceeded);
    }

    [Fact]
    public async Task WaitForJobAsync_ExceedingMaxPolls_ThrowsRequestTimeoutException()
    {
        var client = CreateClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(
            """{"jobId":"slow-1","jobStatus":"esriJobExecuting","messages":[]}""")));

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.WaitForJobAsync(
                "slow-1",
                new PrintJobPollOptions
                {
                    PollInterval = TimeSpan.FromMilliseconds(5),
                    Timeout = TimeSpan.FromSeconds(10),
                    MaxPolls = 2,
                }));

        Assert.Null(ex.StatusCode);
        Assert.Equal(HonuaFailureKind.Timeout, ex.FailureKind);
        Assert.True(ex.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task WaitForJobAsync_CancelsSlowInFlightStatusRequestAtTimeout()
    {
        var client = new HonuaPrintingClient(
            new HttpClient(new SlowStatusHandler()) { BaseAddress = new Uri("http://localhost:5000") });

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.WaitForJobAsync(
                "slow-inflight",
                new PrintJobPollOptions
                {
                    PollInterval = TimeSpan.FromMilliseconds(5),
                    Timeout = TimeSpan.FromMilliseconds(40),
                }));

        Assert.Null(ex.StatusCode);
        Assert.Equal(HonuaFailureKind.Timeout, ex.FailureKind);
        Assert.True(ex.WriteMayHaveCommitted);
    }

    private sealed class SlowStatusHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return TestHelpers.CreateRawJsonResponse("""{"jobId":"slow-inflight","jobStatus":"esriJobSucceeded","messages":[]}""");
        }
    }

    [Fact]
    public async Task DownloadOutputFileAsync_ExceedingByteCapAndInvalidScheme_FailsSafely()
    {
        var client = CreateClient(_ => Task.FromResult(CreateBinaryResponse(new byte[128], "application/pdf")));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.DownloadOutputFileAsync(new Uri("file:///etc/passwd")));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.DownloadOutputFileAsync(new Uri("//evil.example/steal.pdf", UriKind.Relative)));

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerResponseTooLargeException>(() =>
            client.DownloadOutputFileAsync(new Uri("http://localhost:5000/files/big.pdf"), maxResponseBytes: 64));
        Assert.Equal(64, ex.MaxResponseBytes);
        Assert.Equal(128, ex.DeclaredContentLength);
    }

    [Fact]
    public void AddHonuaPrinting_RegistersClientAndValidatesOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaPrinting(o =>
        {
            o.BaseAddress = new Uri("https://maps.example.com");
            o.PrintingMaxResponseBytes = 8 * 1024 * 1024;
        });

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IHonuaPrintingClient>());

        Assert.Throws<HonuaConfigurationException>(() => new ServiceCollection().AddHonuaPrinting(o =>
        {
            o.BaseAddress = new Uri("https://maps.example.com");
            o.PrintingServiceId = "../bad";
        }));
    }

    [Fact]
    public void PrintMapRequest_ForExtent_BuildsFluentRequest()
    {
        var extent = new PrintMapExtent
        {
            Xmin = -158.3,
            Ymin = 21.2,
            Xmax = -157.6,
            Ymax = 21.7,
            SpatialReference = new PrintSpatialReference { Wkid = 4326 },
        };

        var request = PrintMapRequest
            .ForExtent(extent, PrintOutputFormat.Pdf, PrintLayoutTemplates.LetterAnsiALandscape)
            .WithSize(1600, 1200, dpi: 150)
            .WithLayout(new PrintLayoutOptions { TitleText = "Oahu Parcels", ShowLegend = true })
            .WithLayers(new PrintOperationalLayer { Id = "parcels", Title = "Parcels", Url = "https://maps.example.com/rest/services/parcels/MapServer" });

        Assert.Equal(PrintOutputFormat.Pdf, request.Format);
        Assert.Equal(PrintLayoutTemplates.LetterAnsiALandscape, request.LayoutTemplate);
        Assert.Equal(extent, request.Map?.MapOptions?.Extent);
        Assert.Equal(4326, request.Map?.MapOptions?.SpatialReference?.Wkid);
        Assert.Equal([1600, 1200], request.Map?.ExportOptions?.OutputSize);
        Assert.Equal(150, request.Map?.ExportOptions?.Dpi);
        Assert.Equal("Oahu Parcels", request.Map?.LayoutOptions?.TitleText);
        Assert.Single(request.Map?.OperationalLayers ?? []);
    }

    [Fact]
    public void GeoServicesRootOverloads_RegisterStaticMapPrintingAndWave25Clients()
    {
        var baseUri = new Uri("https://maps.example.com");
        var services = new ServiceCollection();
        services.AddHonuaStaticMap(baseUri);
        services.AddHonuaPrinting(baseUri);
        services.AddHonuaMapServer(baseUri, o => o.EnableRetry = false);
        services.AddHonuaVectorTileServer(baseUri, o => o.EnableRetry = false);
        services.AddHonuaVersionManagement(baseUri, o => o.EnableRetry = false);

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<Honua.Sdk.GeoServices.StaticMap.IHonuaStaticMapClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaPrintingClient>());
        Assert.NotNull(provider.GetRequiredService<Honua.Sdk.GeoServices.MapServer.IHonuaMapServerClient>());
        Assert.NotNull(provider.GetRequiredService<Honua.Sdk.GeoServices.VectorTileServer.IHonuaVectorTileServerClient>());
        Assert.NotNull(provider.GetRequiredService<Honua.Sdk.GeoServices.VersionManagement.IHonuaVersionManagementClient>());
    }

    private static PrintMapDefinition CreateSampleMapDefinition() => new()
    {
        MapOptions = new PrintMapOptions
        {
            Extent = new PrintMapExtent
            {
                Xmin = -122.5,
                Ymin = 37.7,
                Xmax = -122.3,
                Ymax = 37.9,
                SpatialReference = new PrintSpatialReference { Wkid = 4326 },
            },
        },
        OperationalLayers =
        [
            new PrintOperationalLayer
            {
                Id = "parcels-0",
                Title = "Parcels",
                Url = "http://localhost:5000/rest/services/parcels/MapServer/0",
                Opacity = 0.85,
                Visibility = true,
            },
        ],
        ExportOptions = new PrintExportOptions
        {
            Dpi = 150,
            OutputSize = [800, 600],
        },
        LayoutOptions = new PrintLayoutOptions
        {
            TitleText = "Parcel Map",
            CopyrightText = "Honua",
            ShowLegend = true,
        },
    };

    private static HonuaPrintingClient CreateClient(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        => new(new HttpClient(new MockHttpHandler(handler)) { BaseAddress = new Uri("http://localhost:5000") });

    private static HttpResponseMessage CreateBinaryResponse(byte[] bytes, string mediaType)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return response;
    }

    private static async Task<Dictionary<string, string>> ReadFormAsync(HttpRequestMessage request)
    {
        var body = await request.Content!.ReadAsStringAsync();
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=', StringComparison.Ordinal);
            var key = Uri.UnescapeDataString((idx >= 0 ? pair[..idx] : pair).Replace('+', ' '));
            var value = idx >= 0 ? Uri.UnescapeDataString(pair[(idx + 1)..].Replace('+', ' ')) : string.Empty;
            result[key] = value;
        }

        return result;
    }
}
