// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Internal;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient : IHonuaAdminImportClient
{
    /// <summary>Gets the geospatial file formats supported for dataset import.</summary>
    public async Task<DatasetImportFormatsResponse> GetSupportedImportFormatsAsync(CancellationToken cancellationToken = default)
        => await GetRawAsync(
                $"{ApiPrefix}/import/formats",
                HonuaAdminJsonContext.Default.DatasetImportFormatsResponse,
                cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned null import formats response.", "GetSupportedImportFormats");

    /// <summary>Gets the current server import configuration limits.</summary>
    public async Task<DatasetImportLimits> GetImportLimitsAsync(CancellationToken cancellationToken = default)
        => await GetRawAsync(
                $"{ApiPrefix}/import/limits",
                HonuaAdminJsonContext.Default.DatasetImportLimits,
                cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned null import limits response.", "GetImportLimits");

    /// <summary>Imports a geospatial dataset from a stream, local file, or public URL, optionally polling background jobs; a refused import throws <see cref="HonuaAdminApiException"/> or <see cref="DatasetImportTargetExistsException"/>, and a failed polled job throws.</summary>
    public async Task<DatasetImportOutcome> ImportDatasetAsync(
        DatasetImportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateImportRequest(request);

        var outcome = request.SourceUrl is not null
            ? await SendUrlImportAsync(request, cancellationToken).ConfigureAwait(false)
            : await SendFileImportAsync(request, cancellationToken).ConfigureAwait(false);

        if (!outcome.IsBackgroundJob || !request.WaitForCompletion || outcome.AcceptedJob is null)
        {
            return outcome;
        }

        var progress = await WaitForImportStatusUrlAsync(
            outcome.AcceptedJob,
            request.PollOptions,
            cancellationToken).ConfigureAwait(false);
        ThrowIfBackgroundImportFailed(progress, request.TableName);
        return outcome with { JobProgress = progress };
    }

    /// <summary>Lists active dataset import jobs visible to the caller.</summary>
    public async Task<IReadOnlyList<DatasetImportJobProgress>> ListImportJobsAsync(CancellationToken cancellationToken = default)
    {
        var payload = await GetRawAsync(
            $"{ApiPrefix}/import/jobs",
            HonuaAdminJsonContext.Default.ActiveDatasetImportJobsPayload,
            cancellationToken).ConfigureAwait(false);
        return payload?.Jobs ?? [];
    }

    /// <summary>Gets the current progress of a background dataset import job.</summary>
    public async Task<DatasetImportJobProgress> GetImportJobStatusAsync(
        string jobId,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(jobId, nameof(jobId));
        return await GetImportJobStatusByUrlAsync($"{ApiPrefix}/import/jobs/{escaped}", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Polls a dataset import job until it reaches a terminal status or the timeout elapses.</summary>
    public Task<DatasetImportJobProgress> WaitForImportJobAsync(
        string jobId,
        DatasetJobPollOptions? pollOptions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        var spec = new DatasetJobPollSpec<DatasetImportJobProgress>(
            ct => GetImportJobStatusAsync(jobId, ct),
            IsTerminalImportStatus,
            $"Dataset import job '{jobId}'");
        return DatasetJobPoller.PollUntilTerminalAsync(spec, pollOptions, cancellationToken);
    }

    /// <summary>Requests cancellation of a running dataset import job.</summary>
    public async Task<DatasetImportCancelResponse> CancelImportJobAsync(
        string jobId,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(jobId, nameof(jobId));
        return await PostRawAsync(
                $"{ApiPrefix}/import/jobs/{escaped}/cancel",
                HonuaAdminJsonContext.Default.DatasetImportCancelResponse,
                cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned null import cancel response.", "CancelImportJob");
    }

    private async Task<DatasetImportJobProgress> WaitForImportStatusUrlAsync(
        DatasetImportAcceptedJob accepted,
        DatasetJobPollOptions? pollOptions,
        CancellationToken cancellationToken)
    {
        var statusUrl = ResolveImportStatusUrl(accepted);
        var spec = new DatasetJobPollSpec<DatasetImportJobProgress>(
            ct => GetImportJobStatusByUrlAsync(statusUrl, ct),
            IsTerminalImportStatus,
            $"Dataset import job '{accepted.JobId}'");
        return await DatasetJobPoller.PollUntilTerminalAsync(spec, pollOptions, cancellationToken).ConfigureAwait(false);
    }

    private string ResolveImportStatusUrl(DatasetImportAcceptedJob accepted)
    {
        if (string.IsNullOrWhiteSpace(accepted.StatusUrl))
        {
            return $"{ApiPrefix}/import/jobs/{HonuaPathSegment.Escape(accepted.JobId, nameof(accepted.JobId))}";
        }

        if (!NextLinkOriginValidator.IsSameOrigin(accepted.StatusUrl, _http.BaseAddress))
        {
            throw new HonuaAdminOperationException(
                NextLinkOriginValidator.CrossOriginMessage(accepted.StatusUrl),
                "ImportDataset");
        }

        return accepted.StatusUrl;
    }

    private async Task<DatasetImportJobProgress> GetImportJobStatusByUrlAsync(
        string statusUrl,
        CancellationToken cancellationToken)
        => await GetRawAsync(
                statusUrl,
                HonuaAdminJsonContext.Default.DatasetImportJobProgress,
                cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned null import job progress.", "GetImportJobStatus");

    private async Task<DatasetImportOutcome> SendUrlImportAsync(
        DatasetImportRequest request,
        CancellationToken cancellationToken)
    {
        var payload = new DatasetUrlImportPayload
        {
            SourceUrl = request.SourceUrl!.AbsoluteUri,
            FileName = request.FileName,
            TableName = request.TableName,
            TargetSchema = request.TargetSchema,
            SourceSrid = request.SourceSrid,
            DatumTransformationWkid = request.DatumTransformationWkid,
            DatumTransformationName = request.DatumTransformationName,
            CoordinateEpoch = request.CoordinateEpoch,
            TargetSrid = request.TargetSrid,
            LoadMode = request.LoadMode,
            ForceBackground = request.ForceBackground,
            TrackProgress = request.TrackProgress,
        };

        using var content = JsonContent.Create(payload, HonuaAdminJsonContext.Default.DatasetUrlImportPayload);
        using var response = await _http.PostAsync(
            CreateRequestUri($"{ApiPrefix}/import/upload-url"),
            content,
            cancellationToken).ConfigureAwait(false);
        return await ParseImportResponseAsync(response, request.TableName, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DatasetImportOutcome> SendFileImportAsync(
        DatasetImportRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Content is not null)
        {
            using var form = BuildMultipartImportContent(request, request.Content, request.FileName!);
            return await PostMultipartImportAsync(form, request.TableName, cancellationToken).ConfigureAwait(false);
        }

        var fileStream = File.OpenRead(request.FilePath!);
        await using (fileStream.ConfigureAwait(false))
        {
            var fileName = string.IsNullOrWhiteSpace(request.FileName)
                ? Path.GetFileName(request.FilePath!)
                : request.FileName;
            using var fileForm = BuildMultipartImportContent(request, fileStream, fileName);
            return await PostMultipartImportAsync(fileForm, request.TableName, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<DatasetImportOutcome> PostMultipartImportAsync(
        MultipartFormDataContent form,
        string tableName,
        CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsync(
            CreateRequestUri($"{ApiPrefix}/import/upload"),
            form,
            cancellationToken).ConfigureAwait(false);
        return await ParseImportResponseAsync(response, tableName, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<DatasetImportOutcome> ParseImportResponseAsync(
        HttpResponseMessage response,
        string tableName,
        CancellationToken cancellationToken)
    {
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            ThrowImportFailure(response, body, tableName);
        }

        if (response.StatusCode == HttpStatusCode.Accepted)
        {
            var accepted = JsonSerializer.Deserialize(body, HonuaAdminJsonContext.Default.DatasetImportAcceptedJob)
                ?? throw new HonuaAdminOperationException("Server returned null background import response.", "ImportDataset");
            return new DatasetImportOutcome { IsBackgroundJob = true, AcceptedJob = accepted };
        }

        var result = JsonSerializer.Deserialize(body, HonuaAdminJsonContext.Default.DatasetImportResult)
            ?? throw new HonuaAdminOperationException("Server returned null dataset import result.", "ImportDataset");
        return new DatasetImportOutcome { IsBackgroundJob = false, Result = result };
    }

    private static void ThrowImportFailure(HttpResponseMessage response, string body, string tableName)
    {
        var message = AdminHttpHelper.TryExtractErrorMessage(body)
            ?? response.ReasonPhrase
            ?? "Dataset import failed";
        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body);
        if (response.StatusCode == HttpStatusCode.Conflict && IsTargetExistsCode(receipt.Code))
        {
            throw new DatasetImportTargetExistsException(
                new DatasetImportTargetExistsException.TargetExistsError(message, tableName, body, receipt));
        }

        throw new HonuaAdminApiException(response.StatusCode, message, body, receipt);
    }

    private static void ThrowIfBackgroundImportFailed(DatasetImportJobProgress progress, string tableName)
    {
        if (progress.Status == DatasetImportStatus.Completed)
        {
            return;
        }

        var message = progress.ErrorMessage
            ?? $"Dataset import job '{progress.JobId}' ended {progress.Status}.";
        if (progress.Status == DatasetImportStatus.Failed && IsTargetExistsCode(progress.ErrorCode))
        {
            var receipt = new HonuaFailureReceipt
            {
                Kind = HonuaFailureKind.Conflict,
                Code = DatasetImportTargetExistsException.TargetExistsErrorCode,
                Retryable = false,
                ProtocolMetadata = new HonuaProtocolMetadata(),
            };
            throw new DatasetImportTargetExistsException(
                new DatasetImportTargetExistsException.TargetExistsError(
                    message,
                    string.IsNullOrWhiteSpace(progress.TableName) ? tableName : progress.TableName,
                    ResponseBody: null,
                    receipt));
        }

        throw new HonuaAdminOperationException(message, "ImportDataset");
    }

    private static bool IsTargetExistsCode(string? code)
        => string.Equals(code, DatasetImportTargetExistsException.TargetExistsErrorCode, StringComparison.OrdinalIgnoreCase);

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MultipartFormDataContent owns and disposes child HttpContent instances.")]
    private static MultipartFormDataContent BuildMultipartImportContent(
        DatasetImportRequest request,
        Stream sourceStream,
        string fileName)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new StreamContent(new NonDisposingStream(sourceStream));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(
            string.IsNullOrWhiteSpace(request.ContentType) ? "application/octet-stream" : request.ContentType);
        form.Add(fileContent, "file", fileName);
        form.Add(new StringContent(request.TableName), "TableName");

        AddOptionalFormFields(form, request);
        AddOptionalNumericAndFlagFields(form, request);
        return form;
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MultipartFormDataContent owns and disposes child HttpContent instances.")]
    private static void AddOptionalFormFields(MultipartFormDataContent form, DatasetImportRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.TargetSchema)) form.Add(new StringContent(request.TargetSchema), "TargetSchema");
        if (!string.IsNullOrWhiteSpace(request.SourceLayer)) form.Add(new StringContent(request.SourceLayer), "SourceLayer");
        if (!string.IsNullOrWhiteSpace(request.DatumTransformationName)) form.Add(new StringContent(request.DatumTransformationName), "DatumTransformationName");
        if (!string.IsNullOrWhiteSpace(request.UploadId)) form.Add(new StringContent(request.UploadId), "UploadId");
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MultipartFormDataContent owns and disposes child HttpContent instances.")]
    private static void AddOptionalNumericAndFlagFields(MultipartFormDataContent form, DatasetImportRequest request)
    {
        if (request.SourceSrid is { } sourceSrid) form.Add(new StringContent(sourceSrid.ToString(CultureInfo.InvariantCulture)), "SourceSrid");
        if (request.TargetSrid is { } targetSrid) form.Add(new StringContent(targetSrid.ToString(CultureInfo.InvariantCulture)), "TargetSrid");
        if (request.DatumTransformationWkid is { } wkid) form.Add(new StringContent(wkid.ToString(CultureInfo.InvariantCulture)), "DatumTransformationWkid");
        if (request.CoordinateEpoch is { } epoch) form.Add(new StringContent(epoch.ToString("R", CultureInfo.InvariantCulture)), "CoordinateEpoch");
        if (request.LoadMode is { } loadMode) form.Add(new StringContent(FormatLoadMode(loadMode)), "LoadMode");
        if (request.ForceBackground) form.Add(new StringContent("true"), "ForceBackground");
        if (request.TrackProgress) form.Add(new StringContent("true"), "TrackProgress");
    }

    private static string FormatLoadMode(DatasetImportLoadMode loadMode) => loadMode switch
    {
        DatasetImportLoadMode.CreateOnly => nameof(DatasetImportLoadMode.CreateOnly),
        DatasetImportLoadMode.Append => nameof(DatasetImportLoadMode.Append),
        DatasetImportLoadMode.Replace => nameof(DatasetImportLoadMode.Replace),
        _ => throw new ArgumentOutOfRangeException(nameof(loadMode), loadMode, "LoadMode must be CreateOnly, Append, or Replace."),
    };

    private static void ValidateImportRequest(DatasetImportRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TableName, nameof(request.TableName));

        var sourceCount = (request.Content is not null ? 1 : 0)
            + (!string.IsNullOrWhiteSpace(request.FilePath) ? 1 : 0)
            + (request.SourceUrl is not null ? 1 : 0);
        if (sourceCount != 1)
        {
            throw new ArgumentException(
                "Exactly one of Content, FilePath, or SourceUrl must be specified.",
                nameof(request));
        }

        if (request.Content is not null && string.IsNullOrWhiteSpace(request.FileName))
        {
            throw new ArgumentException("FileName is required when importing from Content.", nameof(request));
        }

        if (request.SourceUrl is not null)
        {
            ValidateUrlImportOptions(request);
        }

        if (request.DatumTransformationWkid is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "DatumTransformationWkid must be a positive integer.");
        }

        if (request.CoordinateEpoch is { } epoch && !double.IsFinite(epoch))
        {
            throw new ArgumentOutOfRangeException(nameof(request), "CoordinateEpoch must be a finite decimal year.");
        }

        if (request.LoadMode is { } loadMode && !Enum.IsDefined(loadMode))
        {
            throw new ArgumentOutOfRangeException(nameof(request), "LoadMode must be CreateOnly, Append, or Replace.");
        }

        request.PollOptions?.Validate();
    }

    private static void ValidateUrlImportOptions(DatasetImportRequest request)
    {
        var uri = request.SourceUrl!;
        if (!uri.IsAbsoluteUri || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("SourceUrl must be an absolute HTTP or HTTPS URI.", nameof(request));
        }

        if (!string.IsNullOrWhiteSpace(request.SourceLayer))
        {
            throw new ArgumentException("SourceLayer is only supported for multipart file uploads.", nameof(request));
        }

        if (!string.IsNullOrWhiteSpace(request.UploadId))
        {
            throw new ArgumentException("UploadId is only supported for multipart file uploads.", nameof(request));
        }
    }

    private static bool IsTerminalImportStatus(DatasetImportJobProgress progress) => progress.Status is
        DatasetImportStatus.Completed or
        DatasetImportStatus.Failed or
        DatasetImportStatus.Cancelled;
}
