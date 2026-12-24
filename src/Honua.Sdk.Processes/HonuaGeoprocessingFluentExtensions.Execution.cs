// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Processes.Exceptions;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public static partial class HonuaGeoprocessingFluentExtensions
{
    internal static async Task<(HonuaProcessJobStatus Job, HonuaProcessResults Results)> ExecuteProcessStepAsync(
        IHonuaProcessesClient client,
        ProcessStepCall call,
        CancellationToken cancellationToken)
    {
        var opts = call.Execution ?? new HonuaGeoprocessingExecutionOptions();
        if (opts.ResponseMode is not ("document" or "raw"))
        {
            throw new ArgumentException($"ResponseMode must be document or raw; got '{opts.ResponseMode}'.", nameof(call));
        }

        var request = new HonuaProcessExecuteRequest
        {
            Inputs = HonuaProcessExecuteInputs.FromDirectInputs(call.Inputs),
            Response = opts.ResponseMode,
            IdempotencyKey = opts.IdempotencyKey
        };

        var submitted = await client.SubmitJobAsync(call.ProcessId, request, cancellationToken).ConfigureAwait(false);
        var terminal = await ResolveTerminalJobAsync(client, submitted, opts, cancellationToken).ConfigureAwait(false);
        var results = await ReadResultsAsync(client, terminal, opts.ResponseMode, cancellationToken).ConfigureAwait(false);
        return (terminal, results);
    }

    private static async Task<HonuaProcessResults> ReadResultsAsync(
        IHonuaProcessesClient client,
        HonuaProcessJobStatus job,
        string responseMode,
        CancellationToken cancellationToken)
    {
        try
        {
            return responseMode == "raw"
                ? ProcessJson.ToResults(await client.GetRawJobResultsAsync(job.JobId, cancellationToken).ConfigureAwait(false))
                : await client.GetJobResultsAsync(job.JobId, cancellationToken).ConfigureAwait(false);
        }
        catch (HonuaProcessesException error)
        {
            error.JobId ??= job.JobId;
            throw;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw new HonuaProcessesException(
                $"Job '{job.JobId}' finished, but its results could not be read: {error.Message}", HonuaHttpFailure.FromCause(error))
            {
                JobId = job.JobId
            };
        }
    }

    private static async Task<HonuaProcessJobStatus> ResolveTerminalJobAsync(
        IHonuaProcessesClient client,
        HonuaProcessJobStatus submitted,
        HonuaGeoprocessingExecutionOptions options,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(submitted.JobId))
        {
            throw new HonuaProcessesException("Process submission returned a job without a jobID.", HonuaHttpFailure.InvalidResponse());
        }

        if (string.Equals(submitted.Status, "successful", StringComparison.Ordinal))
        {
            return submitted;
        }

        if (submitted.Status is "failed" or "dismissed")
        {
            throw HonuaProcessesClient.CreateJobFailure(submitted);
        }

        return await client.WaitForTerminalAsync(
            submitted.JobId,
            options.Timeout,
            options.PollingInterval,
            cancellationToken).ConfigureAwait(false);
    }

    internal static Dictionary<string, JsonElement> BuildSinkInputs(
        HonuaLayerReference source,
        HonuaLayerDestination destination,
        HonuaProcessDescription sink)
        => MergeInputs(WithDefaultInputKey(source).ToInputs(DeclaredInputs.Of(sink)), destination.ToInputs());

    internal static async Task<HonuaProcessDescription> DescribePersistAsync(
        IHonuaProcessesClient client,
        CancellationToken cancellationToken)
    {
        try
        {
            return await client.GetProcessAsync(PersistLayerProcessId, cancellationToken).ConfigureAwait(false);
        }
        catch (HonuaProcessesException error) when (error.FailureKind == HonuaFailureKind.NotFound)
        {
            throw new NotSupportedException(
                $"This server does not run '{PersistLayerProcessId}' as a process of its own; it writes catalog layers only inside workflows. " +
                "Run a workflow with that step, or read the results and write the features with an editing client.",
                error);
        }
    }
}
