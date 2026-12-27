// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Grpc.Core;
using Grpc.Net.Client;
using Honua.Sdk.Processes.Models;
using Microsoft.Extensions.Options;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

/// <summary>
/// Native gRPC ProcessService client.
/// </summary>
public sealed class HonuaProcessGrpcClient : IHonuaProcessGrpcClient, IDisposable, IAsyncDisposable
{
    private const string ProviderName = "process-grpc";

    private static readonly GrpcChannelSpec ChannelSpec = new(
        ProviderName,
        HonuaSharedGrpcChannel.ProcessServiceName,
        HonuaSharedGrpcChannel.RetryableProcessMethods);

    private readonly Proto.ProcessService.ProcessServiceClient _client;
    private readonly HonuaGrpcClientRuntime _runtime;

    internal GrpcChannel? OwnedChannel => _runtime.OwnedChannel;

    /// <summary>
    /// Creates a process gRPC client using configured options.
    /// </summary>
    public HonuaProcessGrpcClient(IOptions<HonuaGrpcClientOptions> options)
    {
        _runtime = HonuaGrpcClientRuntime.FromOptions(options, ChannelSpec);
        _client = new Proto.ProcessService.ProcessServiceClient(_runtime.Invoker);
    }

    /// <summary>
    /// Creates a process gRPC client using a preconfigured channel.
    /// </summary>
    public HonuaProcessGrpcClient(GrpcChannel channel, HonuaGrpcClientOptions? options = null)
    {
        _runtime = HonuaGrpcClientRuntime.FromChannel(channel, options, ProviderName);
        _client = new Proto.ProcessService.ProcessServiceClient(_runtime.Invoker);
    }

    internal HonuaProcessGrpcClient(HonuaSharedGrpcChannel sharedChannel)
    {
        _runtime = HonuaGrpcClientRuntime.FromShared(sharedChannel, ProviderName);
        _client = new Proto.ProcessService.ProcessServiceClient(_runtime.Invoker);
    }

    internal HonuaProcessGrpcClient(Proto.ProcessService.ProcessServiceClient client, Metadata? metadata = null)
    {
        _client = client;
        _runtime = HonuaGrpcClientRuntime.ForMetadataStub(ProviderName, metadata);
    }

    internal HonuaProcessGrpcClient(Proto.ProcessService.ProcessServiceClient client, HonuaGrpcClientOptions options)
    {
        _client = client;
        _runtime = HonuaGrpcClientRuntime.ForOptionsStub(ProviderName, options);
    }

    /// <inheritdoc />
    public Task<HonuaProcessPlanValidationResult> ValidatePlanAsync(HonuaAnalysisPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var request = new Proto.ValidatePlanRequest { Plan = ToProtoPlan(plan) };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.ValidateResponse, HonuaProcessPlanValidationResult>(
                "ValidatePlan",
                (metadata, deadline, token) => _client.ValidatePlanAsync(request, metadata, deadline: deadline, cancellationToken: token),
                static response => new HonuaProcessPlanValidationResult
                {
                    Valid = response.Valid,
                    Issues = response.Issues.Select(ToValidationIssue).ToList()
                }),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<HonuaProcessDryRunResult> DryRunPlanAsync(HonuaAnalysisPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var request = new Proto.DryRunPlanRequest { Plan = ToProtoPlan(plan) };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.DryRunResponse, HonuaProcessDryRunResult>(
                "DryRunPlan",
                (metadata, deadline, token) => _client.DryRunPlanAsync(request, metadata, deadline: deadline, cancellationToken: token),
                static response => new HonuaProcessDryRunResult
                {
                    Valid = response.Valid,
                    Issues = response.Issues.Select(ToValidationIssue).ToList(),
                    Result = response.Result is null ? null : ToDryRunSummary(response.Result)
                }),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<HonuaProcessExecutionOutcome> ExecutePlanAsync(
        HonuaAnalysisPlan plan,
        HonuaProcessExecutionContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var request = new Proto.ExecutePlanRequest
        {
            Plan = ToProtoPlan(plan),
            Context = ToProtoContext(context)
        };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.ExecutePlanResponse, HonuaProcessExecutionOutcome>(
                "ExecutePlan",
                (metadata, deadline, token) => _client.ExecutePlanAsync(request, metadata, deadline: deadline, cancellationToken: token),
                static response => ToExecutionOutcome(response.JobId, response.OutcomeCase, response.Result, response.Error)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<HonuaProcessExecutionEvent> ExecutePlanStreamAsync(
        HonuaAnalysisPlan plan,
        HonuaProcessExecutionContext? context = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var stream = _runtime.Call("ExecutePlanStream");
        var deadline = _runtime.CreateStreamDeadline();
        var metadata = await _runtime.BuildMetadataAsync("ExecutePlanStream", deadline, cancellationToken).ConfigureAwait(false);
        var request = new Proto.ExecutePlanRequest
        {
            Plan = ToProtoPlan(plan),
            Context = ToProtoContext(context)
        };
        using var call = await HonuaGrpcClientSupport.OpenStreamAsync(
            () => _client.ExecutePlanStream(request, metadata, deadline: deadline, cancellationToken: cancellationToken),
            stream,
            cancellationToken).ConfigureAwait(false);

        var hasOutcome = false;
        while (await HonuaGrpcStream.ReadNextAsync(call, stream, cancellationToken).ConfigureAwait(false) is { } current)
        {
            hasOutcome |= current.EventCase is Proto.ExecutionEvent.EventOneofCase.Result or Proto.ExecutionEvent.EventOneofCase.Error;
            yield return ToExecutionEvent(current);
        }

        if (!hasOutcome)
        {
            throw new HonuaGrpcException(
                StatusCode.Unavailable, "The event stream closed before a result or an error. The outcome of the process is unknown.")
                .AfterPossibleCommit();
        }
    }

    /// <inheritdoc />
    public Task<HonuaProcessJobStatus> SubmitJobAsync(
        HonuaAnalysisPlan plan,
        HonuaProcessExecutionContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var request = new Proto.SubmitJobRequest
        {
            Plan = ToProtoPlan(plan),
            Context = ToProtoContext(context)
        };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.SubmitJobResponse, HonuaProcessJobStatus>(
                "SubmitJob",
                (metadata, deadline, token) => _client.SubmitJobAsync(request, metadata, deadline: deadline, cancellationToken: token),
                static response => new HonuaProcessJobStatus
                {
                    JobId = response.JobId,
                    Status = MapJobStateToOgcStatus(response.State),
                    Type = "process"
                }),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<HonuaProcessJobStatus> GetJobAsync(string jobId, CancellationToken cancellationToken = default)
    {
        EnsureJobId(jobId);
        var request = new Proto.GetJobRequest { JobId = jobId };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.GetJobResponse, HonuaProcessJobStatus>(
                "GetJob",
                (metadata, deadline, token) => _client.GetJobAsync(request, metadata, deadline: deadline, cancellationToken: token),
                static response => ToJobStatus(response.JobId, response.State, response.Progress)),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<HonuaProcessExecutionOutcome> GetJobResultAsync(string jobId, CancellationToken cancellationToken = default)
    {
        EnsureJobId(jobId);
        var request = new Proto.GetJobResultRequest { JobId = jobId };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.GetJobResultResponse, HonuaProcessExecutionOutcome>(
                "GetJobResult",
                (metadata, deadline, token) => _client.GetJobResultAsync(request, metadata, deadline: deadline, cancellationToken: token),
                static response => ToExecutionOutcome(response.JobId, response.OutcomeCase, response.Result, response.Error)),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<HonuaProcessJobStatus> CancelJobAsync(string jobId, CancellationToken cancellationToken = default)
    {
        EnsureJobId(jobId);
        var request = new Proto.CancelJobRequest { JobId = jobId };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.CancelJobResponse, HonuaProcessJobStatus>(
                "CancelJob",
                (metadata, deadline, token) => _client.CancelJobAsync(request, metadata, deadline: deadline, cancellationToken: token),
                static response => new HonuaProcessJobStatus
                {
                    JobId = response.JobId,
                    Status = MapJobStateToOgcStatus(response.State),
                    Type = "process"
                }),
            cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _runtime.Dispose();

    /// <summary>Asynchronously shuts down and disposes the owned gRPC channel, if any.</summary>
    public ValueTask DisposeAsync() => _runtime.DisposeAsync();

    private static Proto.ExecutionPlan ToProtoPlan(HonuaAnalysisPlan plan)
    {
        var proto = new Proto.ExecutionPlan
        {
            PlanId = plan.PlanId,
            SpecVersion = plan.SpecVersion ?? string.Empty,
            WorkflowFamily = ToWorkflowFamily(plan.WorkflowFamily)
        };
        proto.ExpectedOutputs.AddRange(plan.Outputs);
        proto.Steps.AddRange(plan.Steps.Select(ToProtoStep));
        return proto;
    }

    private static Proto.PlanStep ToProtoStep(HonuaPlanStep step)
    {
        var proto = new Proto.PlanStep
        {
            StepId = step.StepId ?? string.Empty,
            Kind = step.Kind
        };
        foreach (var (key, value) in step.Inputs)
        {
            proto.Inputs[key] = new Proto.ParameterValue { StringValue = value };
        }
        if (!string.IsNullOrWhiteSpace(step.ProcessId))
        {
            proto.Inputs["processId"] = new Proto.ParameterValue { StringValue = step.ProcessId };
        }

        proto.Dependencies.AddRange(step.DependsOn);
        return proto;
    }

    private static Proto.ExecutionContext ToProtoContext(HonuaProcessExecutionContext? context)
    {
        var proto = new Proto.ExecutionContext();
        if (context is null)
        {
            return proto;
        }

        if (!string.IsNullOrWhiteSpace(context.WorkspaceId))
        {
            proto.Workspace = new Proto.WorkspaceRef { WorkspaceId = context.WorkspaceId };
        }
        if (context.Timeout.HasValue)
        {
            proto.TimeoutSeconds = (long)Math.Ceiling(context.Timeout.Value.TotalSeconds);
        }

        foreach (var (key, value) in context.Metadata)
        {
            proto.Metadata[key] = value;
        }

        return proto;
    }

    private static Proto.WorkflowFamily ToWorkflowFamily(string? workflowFamily)
    {
        if (string.Equals(workflowFamily, "analyze", StringComparison.OrdinalIgnoreCase))
        {
            return Proto.WorkflowFamily.Analyze;
        }

        if (string.Equals(workflowFamily, "publish", StringComparison.OrdinalIgnoreCase))
        {
            return Proto.WorkflowFamily.Publish;
        }

        if (string.Equals(workflowFamily, "build", StringComparison.OrdinalIgnoreCase))
        {
            return Proto.WorkflowFamily.Build;
        }

        if (string.Equals(workflowFamily, "deploy", StringComparison.OrdinalIgnoreCase))
        {
            return Proto.WorkflowFamily.Deploy;
        }

        return Proto.WorkflowFamily.Unspecified;
    }

    private static HonuaProcessValidationIssue ToValidationIssue(Proto.PlanValidationIssue issue)
        => new()
        {
            NodeId = issue.NodeId,
            Field = issue.Field,
            Message = issue.Message,
            Severity = issue.Severity.ToString()
        };

    private static HonuaProcessDryRunSummary ToDryRunSummary(Proto.DryRunResult result)
        => new()
        {
            EstimatedDuration = result.EstimatedDurationSeconds > 0
                ? TimeSpan.FromSeconds(result.EstimatedDurationSeconds)
                : null,
            EstimatedArtifacts = result.EstimatedArtifacts.Select(artifact => new HonuaProcessEstimatedArtifact
            {
                ArtifactClass = artifact.ArtifactClass.ToString(),
                EstimatedSizeBytes = artifact.EstimatedSizeBytes,
                Description = artifact.Description
            }).ToList(),
            SideEffects = result.SideEffects.Select(effect => new HonuaProcessSideEffect
            {
                EffectType = effect.EffectType,
                Target = effect.Target,
                Description = effect.Description
            }).ToList(),
            CostEstimate = result.CostEstimate is null
                ? null
                : new HonuaProcessCostEstimate
                {
                    Units = result.CostEstimate.Units,
                    Amount = result.CostEstimate.Amount
                }
        };

    private static HonuaProcessJobStatus ToJobStatus(string jobId, Proto.JobState state, Proto.JobProgress? progress)
        => new()
        {
            JobId = jobId,
            Status = MapJobStateToOgcStatus(state),
            Type = "process",
            Progress = progress?.ProgressPercent,
            Message = progress?.Message,
            Created = progress is null ? null : FromUnixMilliseconds(progress.StartedAt),
            Updated = progress is null ? null : FromUnixMilliseconds(progress.UpdatedAt)
        };

    // Normalizes the proto JobState enum to the OGC API Processes job status values
    // ("accepted", "running", "successful", "failed", "dismissed") so the shared
    // HonuaProcessJobStatus / HonuaProcessJobProgress / HonuaProcessExecutionResult
    // surface stays consistent across the REST and gRPC adapters. Mirrors the
    // honua-server ExecutionJobStatus → OGC mapping in
    // Honua.Server.Features.Protocols.Ogc.Api.Processes.OgcProcessesConversionHelpers.
    private static string MapJobStateToOgcStatus(Proto.JobState state) => state switch
    {
        Proto.JobState.Running => "running",
        Proto.JobState.Completed => "successful",
        Proto.JobState.Failed => "failed",
        Proto.JobState.Cancelled => "dismissed",
        _ => "accepted"
    };

    private static HonuaProcessExecutionOutcome ToExecutionOutcome(
        string jobId,
        Proto.ExecutePlanResponse.OutcomeOneofCase outcomeCase,
        Proto.ExecutionResult result,
        Proto.ErrorDetail error)
        => outcomeCase switch
        {
            Proto.ExecutePlanResponse.OutcomeOneofCase.Result => new HonuaProcessExecutionOutcome
            {
                JobId = jobId,
                Result = ToExecutionResult(result)
            },
            Proto.ExecutePlanResponse.OutcomeOneofCase.Error => new HonuaProcessExecutionOutcome
            {
                JobId = jobId,
                Error = ToError(error)
            },
            _ => throw NoOutcome(jobId).AfterPossibleCommit()
        };

    private static HonuaProcessExecutionOutcome ToExecutionOutcome(
        string jobId,
        Proto.GetJobResultResponse.OutcomeOneofCase outcomeCase,
        Proto.ExecutionResult result,
        Proto.ErrorDetail error)
        => outcomeCase switch
        {
            Proto.GetJobResultResponse.OutcomeOneofCase.Result => new HonuaProcessExecutionOutcome
            {
                JobId = jobId,
                Result = ToExecutionResult(result)
            },
            Proto.GetJobResultResponse.OutcomeOneofCase.Error => new HonuaProcessExecutionOutcome
            {
                JobId = jobId,
                Error = ToError(error)
            },
            _ => throw NoOutcome(jobId)
        };

    private static HonuaGrpcException NoOutcome(string jobId)
        => HonuaGrpcFailures.IncompleteResponse($"The server returned neither a result nor an error for job '{jobId}'.");

    private static HonuaProcessExecutionEvent ToExecutionEvent(Proto.ExecutionEvent evt)
        => evt.EventCase switch
        {
            Proto.ExecutionEvent.EventOneofCase.Progress => new HonuaProcessExecutionEvent
            {
                EventType = "progress",
                Progress = ToProgress(evt.Progress)
            },
            Proto.ExecutionEvent.EventOneofCase.StageResult => new HonuaProcessExecutionEvent
            {
                EventType = "stageResult",
                StageResult = ToStageResult(evt.StageResult)
            },
            Proto.ExecutionEvent.EventOneofCase.Result => new HonuaProcessExecutionEvent
            {
                EventType = "result",
                Result = ToExecutionResult(evt.Result)
            },
            Proto.ExecutionEvent.EventOneofCase.Error => new HonuaProcessExecutionEvent
            {
                EventType = "error",
                Error = ToError(evt.Error)
            },
            _ => new HonuaProcessExecutionEvent { EventType = "unspecified" }
        };

    private static HonuaProcessJobProgress ToProgress(Proto.JobProgress progress)
        => new()
        {
            JobId = progress.JobId,
            State = MapJobStateToOgcStatus(progress.State),
            ProgressPercent = progress.ProgressPercent,
            CurrentNodeId = progress.CurrentNodeId,
            StartedAt = FromUnixMilliseconds(progress.StartedAt),
            UpdatedAt = FromUnixMilliseconds(progress.UpdatedAt),
            Message = progress.Message
        };

    private static HonuaProcessExecutionResult ToExecutionResult(Proto.ExecutionResult result)
        => new()
        {
            ResultId = result.ResultId,
            Status = MapJobStateToOgcStatus(result.Status),
            Summary = result.Summary,
            Assumptions = result.Assumptions.Select(assumption => new HonuaProcessAssumption
            {
                AssumptionId = assumption.AssumptionId,
                Description = assumption.Description,
                Rationale = assumption.Rationale,
                UserConfirmed = assumption.UserConfirmed
            }).ToList(),
            Artifacts = result.Artifacts.Select(ToArtifactRef).ToList(),
            StageResults = result.StageResults.Select(ToStageResult).ToList()
        };

    private static HonuaProcessStageResult ToStageResult(Proto.StageResult stage)
        => new()
        {
            NodeId = stage.NodeId,
            State = stage.State.ToString(),
            Error = stage.Error is null ? null : ToError(stage.Error),
            PartialArtifacts = stage.PartialArtifacts.Select(ToArtifactRef).ToList()
        };

    private static HonuaProcessArtifactRef ToArtifactRef(Proto.ArtifactRef artifact)
        => new()
        {
            ArtifactId = artifact.ArtifactId,
            ArtifactClass = artifact.ArtifactClass.ToString(),
            ArtifactVersion = artifact.ArtifactVersion,
            ProducerRef = artifact.ProducerRef
        };

    private static HonuaProcessError ToError(Proto.ErrorDetail error)
        => new()
        {
            ErrorCode = error.Code.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Category = error.Category.ToString(),
            Message = error.Message,
            Phase = error.Phase,
            NodeId = error.NodeId,
            Retryability = error.Retryability.ToString(),
            SuggestedAction = error.SuggestedAction,
            Details = error.Details.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
        };

    private static DateTimeOffset? FromUnixMilliseconds(long value)
        => value > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(value) : null;

    private static void EnsureJobId(string jobId)
    {
        if (string.IsNullOrWhiteSpace(jobId))
        {
            throw new ArgumentException("Job ID must be supplied.", nameof(jobId));
        }
    }
}
