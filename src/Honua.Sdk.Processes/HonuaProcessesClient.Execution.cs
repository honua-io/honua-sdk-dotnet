// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Processes.Exceptions;
using Honua.Sdk.Processes.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Processes;

public sealed partial class HonuaProcessesClient
{
    /// <inheritdoc />
    public Task<HonuaProcessExecutionResponse> ExecuteSyncAsync(string processId,
        IReadOnlyDictionary<string, JsonElement> inputs, TimeSpan timeout,
        TimeSpan? pollingInterval = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return ExecuteSyncAsync(processId, new HonuaProcessExecuteRequest
        {
            Inputs = HonuaProcessExecuteInputs.FromDirectInputs(inputs)
        }, timeout, pollingInterval, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<HonuaProcessExecutionResponse> ExecuteSyncAsync(string processId,
        HonuaProcessExecuteRequest request, TimeSpan timeout,
        TimeSpan? pollingInterval = null, CancellationToken cancellationToken = default)
    {
        EnsureId(processId, nameof(processId));
        ArgumentNullException.ThrowIfNull(request);
        if (request.Response is not ("document" or "raw"))
        {
            throw new ArgumentException("Response must be document or raw.", nameof(request));
        }

        var interval = ValidateWait(timeout, pollingInterval);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        string? jobId = null;
        var submitting = false;
        try
        {
            var description = await GetProcessAsync(processId, deadline.Token).ConfigureAwait(false);
            var supportsSync = description.JobControlOptions?.Contains("sync-execute", StringComparer.Ordinal) == true;
            var supportsAsync = description.JobControlOptions?.Contains("async-execute", StringComparer.Ordinal) == true;
            if (!supportsSync && !supportsAsync)
            {
                throw Json.Invalid(
                    "Process description does not advertise a supported execution mode (sync-execute or async-execute).");
            }

            using var message = new HttpRequestMessage(HttpMethod.Post,
                CreateRequestUri($"{BasePath}/processes/{HonuaPathSegment.Escape(processId, nameof(processId))}/execution"))
            {
                Content = JsonContent.Create(request, ProcessesJsonContext.Default.HonuaProcessExecuteRequest)
            };
            if (!supportsSync)
            {
                message.Headers.TryAddWithoutValidation("Prefer", "respond-async");
            }

            ApplyIdempotencyKey(message, request.IdempotencyKey);

            submitting = true;
            using var response = await _http.SendOrFailAsync(message, deadline.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                return await ReadExecutionResultAsync(response, request.Response, null, deadline.Token).ConfigureAwait(false);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw CreateException(response,
                    await BoundedHttpContentReader.ReadResponseStringAsync(response, deadline.Token).ConfigureAwait(false));
            }

            if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.Accepted))
            {
                throw Json.AnswerTo(message).Invalid($"Process execution answered with unexpected HTTP status {(int)response.StatusCode}.");
            }

            var submitted = await ReadAsync(response, ProcessesJsonContext.Default.HonuaProcessJobStatus, deadline.Token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(submitted.JobId))
            {
                throw Json.AnswerTo(message).Invalid("Process execution returned a job without a jobID.");
            }

            jobId = submitted.JobId;
            var terminal = await WaitForTerminalCoreAsync(jobId, submitted, interval, deadline.Token).ConfigureAwait(false);
            using var resultsRequest = new HttpRequestMessage(
                HttpMethod.Get, CreateRequestUri($"{BasePath}/jobs/{HonuaPathSegment.Escape(jobId, nameof(jobId))}/results"));
            using var resultsResponse = await _http.SendOrFailAsync(resultsRequest, deadline.Token).ConfigureAwait(false);
            return await ReadExecutionResultAsync(resultsResponse, request.Response, terminal, deadline.Token).ConfigureAwait(false);
        }
        catch (HonuaProcessesException ex)
        {
            ex.JobId ??= jobId;
            throw;
        }
        catch (Exception ex) when (ex is OperationCanceledException or HonuaHttpException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw DescribeFailure(ex, new WaitState(jobId, deadline.IsCancellationRequested, submitting));
        }
    }

    /// <inheritdoc />
    public async Task<HonuaProcessJobStatus> WaitForTerminalAsync(string jobId, TimeSpan timeout,
        TimeSpan? pollingInterval = null, CancellationToken cancellationToken = default)
    {
        EnsureId(jobId, nameof(jobId));
        var interval = ValidateWait(timeout, pollingInterval);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            return await WaitForTerminalCoreAsync(jobId, null, interval, deadline.Token).ConfigureAwait(false);
        }
        catch (HonuaProcessesException ex)
        {
            ex.JobId ??= jobId;
            throw;
        }
        catch (Exception ex) when (ex is OperationCanceledException or HonuaHttpException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw DescribeFailure(ex, new WaitState(jobId, deadline.IsCancellationRequested, Submitted: false));
        }
    }

    private async Task<HonuaProcessJobStatus> WaitForTerminalCoreAsync(string jobId,
        HonuaProcessJobStatus? initial, TimeSpan interval, CancellationToken cancellationToken)
    {
        var status = initial ?? await GetJobAsync(jobId, cancellationToken).ConfigureAwait(false);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(status.JobId, jobId, StringComparison.Ordinal))
            {
                throw Json.Invalid("Job status returned a missing or mismatched jobID.");
            }

            switch (status.Status)
            {
                case "successful":
                    return status;
                case "failed":
                case "dismissed":
                    throw CreateJobFailure(status);
                case "accepted":
                case "running":
                    break;
                default:
                    throw Json.Invalid($"Process job '{jobId}' returned an unknown status '{status.Status}'.");
            }

            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            status = await GetJobAsync(jobId, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<HonuaProcessExecutionResponse> ReadExecutionResultAsync(HttpResponseMessage response,
        string mode, HonuaProcessJobStatus? job, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw CreateException(response,
                await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false));
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw Json.AnswerTo(response.RequestMessage)
                .Invalid($"Process results answered with unexpected HTTP status {(int)response.StatusCode}.");
        }

        var mediaType = response.Content.Headers.ContentType?.ToString();
        if (mode == "document")
        {
            var document = await ReadAsync(response, ProcessesJsonContext.Default.HonuaProcessResults, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new HonuaProcessExecutionResponse(document, default, mediaType, job);
        }

        var bytes = await BoundedHttpContentReader
            .ReadSuccessBytesAsync(response, _maxRawResultBytes, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return new HonuaProcessExecutionResponse(null, bytes, mediaType, job);
    }

    private static TimeSpan ValidateWait(TimeSpan timeout, TimeSpan? pollingInterval)
    {
        // CancellationTokenSource and Task.Delay require a finite duration below UInt32.MaxValue milliseconds.
        if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > uint.MaxValue - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be positive and finite, at most 4294967294 milliseconds.");
        }

        var interval = pollingInterval ?? TimeSpan.FromSeconds(1);
        if (interval <= TimeSpan.Zero || interval.TotalMilliseconds > uint.MaxValue - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pollingInterval), "Polling interval must be positive and finite, at most 4294967294 milliseconds.");
        }

        return interval;
    }

    internal static HonuaProcessesException CreateJobFailure(HonuaProcessJobStatus job)
    {
        var dismissed = job.Status == "dismissed";
        return new HonuaProcessesException(
            $"Process job '{job.JobId}' {job.Status}: {job.Message}",
            HonuaHttpFailure.FromClient(
                dismissed ? HonuaFailureKind.Conflict : HonuaFailureKind.Server,
                dismissed ? "job_dismissed" : "job_failed"))
        {
            JobId = job.JobId,
        };
    }

    private readonly record struct WaitState(string? JobId, bool DeadlinePassed, bool Submitted);

    private static HonuaProcessesException DescribeFailure(Exception exception, WaitState wait)
    {
        var failed = exception as HonuaHttpException;
        var timedOut = failed is null || failed.FailureKind == HonuaFailureKind.Timeout;
        var failure = timedOut && (wait.DeadlinePassed || failed is null)
            ? HonuaHttpFailure.FromClient(HonuaFailureKind.Timeout, "timeout") with { InnerException = exception }
            : HonuaHttpFailure.FromException(failed!);
        var jobMayRun = timedOut && (wait.Submitted || wait.JobId is not null);
        var submissionIsUnsettled = wait.Submitted && (wait.JobId is not null || failure.Receipt!.WriteMayHaveCommitted);
        return new HonuaProcessesException(
            timedOut ? DescribeTimeout(exception, wait) : exception.Message,
            failure with
            {
                Receipt = failure.Receipt! with
                {
                    WriteMayHaveCommitted = jobMayRun || submissionIsUnsettled,
                },
            })
        {
            JobId = wait.JobId,
        };
    }

    private static string DescribeTimeout(Exception exception, WaitState wait) =>
        wait.DeadlinePassed
            ? "Process execution exceeded the elapsed timeout passed as 'timeout'. The server job may still be running."
            : $"A process HTTP request timed out: {exception.Message} The server job may still be running.";
}
