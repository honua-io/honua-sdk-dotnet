// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.GeoServices.Printing;

/// <summary>Typed HTTP client for the Honua PrintingTools GPServer service.</summary>
public sealed class HonuaPrintingClient : IHonuaPrintingClient
{
    /// <summary>Default PrintingTools GPServer service identifier (<c>Utilities/PrintingTools</c>).</summary>
    public const string DefaultServiceId = "Utilities/PrintingTools";

    /// <summary>Default maximum output artifact or JSON payload size in bytes (64 MiB).</summary>
    public const long DefaultMaxResponseBytes = 64L * 1024 * 1024;

    private const string ExportTaskSegment = "Export%20Web%20Map%20Task";
    private const string TemplatesTaskSegment = "Get%20Layout%20Templates%20Info%20Task";
    private const string OutputFileParamName = "Output_File";
    private const long MaxJsonResponseBytes = 4L * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly string _taskBasePath;
    private readonly string _templatesTaskPath;
    private readonly long _maxResponseBytes;

    /// <summary>Initializes a new instance of <see cref="HonuaPrintingClient"/> using DI options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaPrintingClient(HttpClient httpClient, IOptions<HonuaGeoServicesClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    internal HonuaPrintingClient(HttpClient httpClient, HonuaGeoServicesClientOptions options)
        : this(
            httpClient,
            (options ?? throw new ArgumentNullException(nameof(options))).PrintingServiceId,
            options.PrintingMaxResponseBytes)
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaPrintingClient"/> with optional service path and byte cap.</summary>
    public HonuaPrintingClient(
        HttpClient httpClient,
        string serviceId = DefaultServiceId,
        long maxResponseBytes = DefaultMaxResponseBytes)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxResponseBytes, 0L);

        var escapedServiceId = PrintingRequestHelpers.EscapeServicePath(serviceId);
        _taskBasePath = $"/rest/services/{escapedServiceId}/GPServer/{ExportTaskSegment}";
        _templatesTaskPath = $"/rest/services/{escapedServiceId}/GPServer/{TemplatesTaskSegment}/execute";
        _maxResponseBytes = maxResponseBytes;
    }

    /// <summary>Retrieves PrintingTools export task metadata, including edition-gated format and template choices.</summary>
    public async Task<PrintServiceInfo> GetServiceInfoAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetJsonStringAsync(_taskBasePath, cancellationToken).ConfigureAwait(false);
        return PrintingRequestHelpers.DeserializeOrThrow(
            body,
            PrintingJsonContext.Default.PrintServiceInfo,
            "print service metadata");
    }

    /// <summary>Lists available layout templates from <c>Get Layout Templates Info Task/execute</c>.</summary>
    public async Task<IReadOnlyList<PrintLayoutTemplateInfo>> ListTemplatesAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetJsonStringAsync(_templatesTaskPath, cancellationToken).ConfigureAwait(false);
        var wire = PrintingRequestHelpers.DeserializeOrThrow(
            body,
            PrintingJsonContext.Default.PrintTemplatesWireResponse,
            "layout templates");
        var entry = wire.Results?.FirstOrDefault(r =>
                string.Equals(r.ParamName, "Output_JSON", StringComparison.OrdinalIgnoreCase))
            ?? wire.Results?.FirstOrDefault();
        return entry?.Value ?? [];
    }

    /// <summary>Executes a synchronous map export with <c>f=json</c> and returns the output file URL and messages.</summary>
    public async Task<PrintExportResult> ExportMapAsync(
        PrintMapRequest request,
        CancellationToken cancellationToken = default)
    {
        var parameters = PrintingRequestHelpers.BuildExportFormParameters(request, responseFormat: "json");
        var body = await PostFormJsonAsync($"{_taskBasePath}/execute", parameters, cancellationToken).ConfigureAwait(false);
        var wire = PrintingRequestHelpers.DeserializeOrThrow(
            body,
            PrintingJsonContext.Default.PrintExecuteWireResponse,
            "print export result");
        return new PrintExportResult
        {
            Results = wire.Results?.Select(PrintingRequestHelpers.ToOutputParameter).ToArray() ?? [],
            Messages = wire.Messages ?? [],
        };
    }

    /// <summary>Executes a synchronous map export and returns the bounded binary artifact; dispose the result when done.</summary>
    public async Task<PrintOutputFile> ExportMapFileAsync(
        PrintMapRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var maxBytes = ResolveMaxBytes(request.MaxResponseBytes);
        var parameters = PrintingRequestHelpers.BuildExportFormParameters(request, responseFormat: null);

        using var content = new FormUrlEncodedContent(parameters);
        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, GeoServicesHttp.CreateRequestUri($"{_taskBasePath}/execute"))
        {
            Content = content,
        };
        return await SendForBinaryFileAsync(requestMessage, maxBytes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Queues an asynchronous print job via <c>POST .../submitJob</c> and returns the submission receipt.</summary>
    public async Task<PrintJobSubmission> SubmitJobAsync(
        PrintMapRequest request,
        CancellationToken cancellationToken = default)
    {
        var parameters = PrintingRequestHelpers.BuildExportFormParameters(request, responseFormat: null);
        var body = await PostFormJsonAsync($"{_taskBasePath}/submitJob", parameters, cancellationToken).ConfigureAwait(false);
        return PrintingRequestHelpers.DeserializeOrThrow(
            body,
            PrintingJsonContext.Default.PrintJobSubmission,
            "print job submission");
    }

    /// <summary>Fetches the current status snapshot for an asynchronous print job via <c>GET .../jobs/{jobId}</c>.</summary>
    public async Task<PrintJobStatus> GetJobStatusAsync(
        string jobId,
        CancellationToken cancellationToken = default)
    {
        var escapedJobId = HonuaPathSegment.Escape(jobId, nameof(jobId));
        var body = await GetJsonStringAsync($"{_taskBasePath}/jobs/{escapedJobId}", cancellationToken).ConfigureAwait(false);
        var wire = PrintingRequestHelpers.DeserializeOrThrow(
            body,
            PrintingJsonContext.Default.PrintJobStatusWireResponse,
            "print job status");
        PrintJobResultRefWire? outputRef = null;
        wire.Results?.TryGetValue(OutputFileParamName, out outputRef);
        return new PrintJobStatus
        {
            JobId = wire.JobId,
            JobStatus = wire.JobStatus,
            Messages = wire.Messages ?? [],
            OutputParamUrl = outputRef?.ParamUrl,
        };
    }

    /// <summary>Fetches the <c>Output_File</c> download descriptor for a completed print job.</summary>
    public async Task<PrintOutputParameter> GetJobResultAsync(
        string jobId,
        CancellationToken cancellationToken = default)
    {
        var escapedJobId = HonuaPathSegment.Escape(jobId, nameof(jobId));
        var path = $"{_taskBasePath}/jobs/{escapedJobId}/results/{OutputFileParamName}";
        var body = await GetJsonStringAsync(path, cancellationToken).ConfigureAwait(false);
        var wire = PrintingRequestHelpers.DeserializeOrThrow(
            body,
            PrintingJsonContext.Default.PrintResultWire,
            "print job result");
        return PrintingRequestHelpers.ToOutputParameter(wire);
    }

    /// <summary>Polls <see cref="GetJobStatusAsync"/> until the print job reaches a terminal state or times out.</summary>
    public async Task<PrintJobStatus> WaitForJobAsync(
        string jobId,
        PrintJobPollOptions? pollOptions = null,
        CancellationToken cancellationToken = default)
    {
        _ = HonuaPathSegment.Escape(jobId, nameof(jobId));
        var options = PrintingRequestHelpers.ValidatePollOptions(pollOptions);
        var stopwatch = Stopwatch.StartNew();
        using var timeoutCts = new CancellationTokenSource(options.Timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            for (var poll = 1; ; poll++)
            {
                var status = await GetJobStatusAsync(jobId, linkedCts.Token).ConfigureAwait(false);
                if (status.IsTerminal)
                {
                    return status;
                }

                PrintingRequestHelpers.EnsureWithinPollBudget(
                    new PrintingRequestHelpers.PrintPollProgress(jobId, poll, stopwatch.Elapsed),
                    options);
                await Task.Delay(options.PollInterval, linkedCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new HonuaFeatureServerException(
                System.Net.HttpStatusCode.RequestTimeout,
                $"Print job '{jobId}' did not complete within the configured polling budget.");
        }
    }

    /// <summary>Downloads a bounded print artifact from a result URL; dispose the returned file when done.</summary>
    public async Task<PrintOutputFile> DownloadOutputFileAsync(
        Uri outputUrl,
        long? maxResponseBytes = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(outputUrl);
        ValidateOutputFileUri(outputUrl);

        var maxBytes = ResolveMaxBytes(maxResponseBytes);
        using var requestMessage = new HttpRequestMessage(HttpMethod.Get, outputUrl);
        return await SendForBinaryFileAsync(requestMessage, maxBytes, cancellationToken).ConfigureAwait(false);
    }

    private static void ValidateOutputFileUri(Uri outputUrl)
    {
        if (!outputUrl.IsAbsoluteUri)
        {
            if (outputUrl.OriginalString.StartsWith("//", StringComparison.Ordinal))
            {
                throw new ArgumentException("Output file URI must not be a protocol-relative URI.", nameof(outputUrl));
            }

            return;
        }

        if (outputUrl.Scheme is not ("http" or "https"))
        {
            throw new ArgumentException("Output file URI must use http or https.", nameof(outputUrl));
        }
    }

    private async Task<string> GetJsonStringAsync(string path, CancellationToken cancellationToken)
    {
        using var requestMessage = new HttpRequestMessage(HttpMethod.Get, GeoServicesHttp.CreateRequestUri(path));
        using var response = await _http
            .SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var body = await GeoServicesHttp
            .ReadStringWithLimitAsync(response, MaxJsonResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        GeoServicesHttp.EnsureSuccess(response, body);
        return body;
    }

    private async Task<string> PostFormJsonAsync(
        string path,
        IEnumerable<KeyValuePair<string, string>> parameters,
        CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(parameters);
        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, GeoServicesHttp.CreateRequestUri(path))
        {
            Content = content,
        };
        using var response = await _http
            .SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var body = await GeoServicesHttp
            .ReadStringWithLimitAsync(response, MaxJsonResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        GeoServicesHttp.EnsureSuccess(response, body);
        return body;
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MemoryStream ownership is transferred to PrintOutputFile.")]
    private async Task<PrintOutputFile> SendForBinaryFileAsync(
        HttpRequestMessage requestMessage,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        using var response = await _http
            .SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (!response.IsSuccessStatusCode || GeoServicesHttp.IsJsonMediaType(contentType))
        {
            await ThrowForNonBinaryResponseAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var read = await BoundedHttpContentReader
            .TryReadBytesAsync(response.Content, maxBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaFeatureServerResponseTooLargeException(
                response.StatusCode,
                GeoServicesHttp.RedactSensitiveQueryParameters(response.RequestMessage?.RequestUri),
                maxBytes,
                read.DeclaredContentLength);
        }

        return new PrintOutputFile(read.Buffer!, contentType, PrintingRequestHelpers.ExtractFileName(response));
    }

    [DoesNotReturn]
    private static async Task ThrowForNonBinaryResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await GeoServicesHttp
            .ReadStringWithLimitAsync(response, MaxJsonResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        GeoServicesHttp.EnsureSuccess(response, body);
        throw new HonuaFeatureServerException(
            response.StatusCode,
            "PrintingTools endpoint returned JSON instead of a binary artifact.",
            body,
            null,
            null,
            HonuaFailureReceiptFactory.FromHttpResponse(response, body))
        {
            RetryAfter = GeoServicesHttp.TryGetRetryAfter(response),
        };
    }

    private long ResolveMaxBytes(long? overrideBytes)
    {
        if (!overrideBytes.HasValue)
        {
            return _maxResponseBytes;
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(overrideBytes.Value, 0L, nameof(PrintMapRequest.MaxResponseBytes));
        return overrideBytes.Value;
    }
}
