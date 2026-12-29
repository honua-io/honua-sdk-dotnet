// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Processes.Exceptions;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

/// <summary>Default CRS, execution, and idempotency prefix settings for a <see cref="HonuaGeoprocessingChain"/>.</summary>
public sealed record HonuaGeoprocessingChainOptions
{
    /// <summary>Optional CRS of an input that states none, and fallback persist SRID; refused for a catalog layer, which the server cannot reproject.</summary>
    public HonuaCrsReference? Crs { get; init; }

    /// <summary>Optional prefix used to derive deterministic per-step Idempotency-Key headers.</summary>
    public string? IdempotencyPrefix { get; init; }

    /// <summary>Optional default execution timeout, polling, and response settings for steps.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Outcome of one executed step inside a <see cref="HonuaGeoprocessingChain"/>.</summary>
public sealed record HonuaGeoprocessingChainStepResult
{
    /// <summary>OGC process identifier executed for this step.</summary>
    public required string ProcessId { get; init; }

    /// <summary>Terminal job status recorded for this step.</summary>
    public required HonuaProcessJobStatus Job { get; init; }

    /// <summary>Document-mode process results returned for this step.</summary>
    public required HonuaProcessResults Results { get; init; }

    /// <summary>Derived or explicit Idempotency-Key header sent for this step, when configured.</summary>
    public string? IdempotencyKey { get; init; }
}

/// <summary>Structured outcome returned by <see cref="HonuaGeoprocessingChain.RunAsync"/>.</summary>
public sealed record HonuaGeoprocessingChainResult
{
    /// <summary>Ordered per-step execution results.</summary>
    public IReadOnlyList<HonuaGeoprocessingChainStepResult> Steps { get; init; } = [];

    /// <summary>Document-mode results of the final step.</summary>
    public required HonuaProcessResults Results { get; init; }

    /// <summary>Terminal job status of the final step.</summary>
    public HonuaProcessJobStatus LastJob => Steps[^1].Job;

    /// <summary>Ordered server job identifiers across all executed chain steps.</summary>
    public IReadOnlyList<string> JobIds { get; init; } = [];
}

/// <summary>Immutable fluent builder for multi-step OGC API Processes vector geoprocessing chains.</summary>
public sealed partial class HonuaGeoprocessingChain
{
    private const int DefaultTargetSrid = 4326;
    private const string ResultInputKey = "input";
    private static readonly IReadOnlyDictionary<string, JsonElement> EmptyParameters =
        new Dictionary<string, JsonElement>(StringComparer.Ordinal);

    private readonly IHonuaProcessesClient _client;
    private readonly ChainState _state;

    private HonuaGeoprocessingChain(IHonuaProcessesClient client, ChainState state)
    {
        _client = client;
        _state = state;
    }

    internal static HonuaGeoprocessingChain Create(
        IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaGeoprocessingChainOptions? options)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);

        var opts = options ?? new HonuaGeoprocessingChainOptions();
        var resolvedCrs = ValidateChainOptions(input, opts);
        var resolvedInitial = ApplyInitialCrs(input, resolvedCrs);
        return new HonuaGeoprocessingChain(client, new ChainState
        {
            Initial = resolvedInitial,
            Crs = resolvedCrs,
            Options = opts,
            Steps = []
        });
    }

    private static HonuaLayerReference ApplyInitialCrs(HonuaLayerReference input, HonuaCrsReference? resolvedCrs)
    {
        if (resolvedCrs is null || input.Crs is not null || input.OutputCrs is not null)
        {
            return input;
        }

        return input.Kind == HonuaLayerReferenceKind.CatalogLayer
            ? input with { OutputCrs = resolvedCrs }
            : input with { Crs = resolvedCrs };
    }

    /// <summary>Appends a vector buffer step dispatched by input layer kind.</summary>
    public HonuaGeoprocessingChain Buffer(double distance, HonuaBufferOptions? options = null)
    {
        var parameters = HonuaGeoprocessingFluentExtensions.BuildBufferParams(distance, options);
        return Append(new PlannedStep
        {
            Kind = "buffer",
            Dispatch = StepDispatchKind.Buffer,
            Parameters = parameters,
            Execution = options?.Execution
        });
    }

    /// <summary>Appends a vector clip step (<c>overlay.clip</c>).</summary>
    public HonuaGeoprocessingChain Clip(HonuaLayerReference clipLayer, HonuaGeoprocessingExecutionOptions? execution = null)
        => AppendOverlay(new OverlayStepSpec("clip", HonuaGeoprocessingFluentExtensions.ClipProcessId, "clip"), clipLayer, execution);

    /// <summary>Appends a vector dissolve step dispatched by input layer kind.</summary>
    public HonuaGeoprocessingChain Dissolve(HonuaDissolveOptions? options = null)
    {
        return Append(new PlannedStep
        {
            Kind = "dissolve",
            Dispatch = StepDispatchKind.Dissolve,
            Parameters = EmptyParameters,
            DissolveOptions = options,
            Execution = options?.Execution
        });
    }

    /// <summary>Appends a vector intersect step (<c>overlay.intersect</c>).</summary>
    public HonuaGeoprocessingChain Intersect(HonuaLayerReference overlayLayer, HonuaGeoprocessingExecutionOptions? execution = null)
        => AppendOverlay(new OverlayStepSpec("intersect", HonuaGeoprocessingFluentExtensions.IntersectProcessId, "overlay"), overlayLayer, execution);

    /// <summary>Appends a vector union step (<c>overlay.union</c>).</summary>
    public HonuaGeoprocessingChain Union(HonuaLayerReference overlayLayer, HonuaGeoprocessingExecutionOptions? execution = null)
        => AppendOverlay(new OverlayStepSpec("union", HonuaGeoprocessingFluentExtensions.UnionProcessId, "overlay"), overlayLayer, execution);

    /// <summary>Appends a vector erase step (<c>overlay.erase</c>).</summary>
    public HonuaGeoprocessingChain Erase(HonuaLayerReference eraseLayer, HonuaGeoprocessingExecutionOptions? execution = null)
        => AppendOverlay(new OverlayStepSpec("erase", HonuaGeoprocessingFluentExtensions.EraseProcessId, "erase"), eraseLayer, execution);

    /// <summary>Appends a custom process step; the current layer goes to the inputs the process declares, unless <paramref name="inputs"/> supplies them.</summary>
    public HonuaGeoprocessingChain Step(
        string processId,
        IReadOnlyDictionary<string, JsonElement>? inputs = null,
        HonuaGeoprocessingExecutionOptions? execution = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(processId);
        var copy = inputs is null
            ? EmptyParameters
            : inputs.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone(), StringComparer.Ordinal);
        return Append(new PlannedStep
        {
            Kind = "step",
            Dispatch = StepDispatchKind.Custom,
            ProcessId = processId.Trim(),
            Parameters = copy,
            Execution = execution
        });
    }

    /// <summary>Appends a <c>sink.honua-layer</c> step; the run throws <see cref="NotSupportedException"/> before any job when the server offers it only inside workflows.</summary>
    public HonuaGeoprocessingChain Persist(
        HonuaLayerDestination destination,
        HonuaGeoprocessingExecutionOptions? execution = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return Append(new PlannedStep
        {
            Kind = "persist",
            Dispatch = StepDispatchKind.Persist,
            ProcessId = HonuaGeoprocessingFluentExtensions.PersistLayerProcessId,
            Parameters = EmptyParameters,
            Destination = destination,
            Execution = execution
        });
    }

    /// <summary>Appends a <c>sink.honua-layer</c> step using the chain CRS SRID or EPSG:4326; see <see cref="Persist(HonuaLayerDestination, HonuaGeoprocessingExecutionOptions?)"/>.</summary>
    public HonuaGeoprocessingChain Persist(string layer, HonuaGeoprocessingExecutionOptions? execution = null)
    {
        var targetSrid = _state.Crs?.Srid ?? DefaultTargetSrid;
        return Persist(HonuaLayerDestination.Create(layer, targetSrid), execution);
    }

    /// <summary>Executes every queued step in order, threading upstream results and derived idempotency keys.</summary>
    public async Task<HonuaGeoprocessingChainResult> RunAsync(CancellationToken cancellationToken = default)
    {
        if (_state.Steps.Count == 0)
        {
            throw new InvalidOperationException("Geoprocessing chain has no steps to run.");
        }

        var steps = await DescribeStepsAsync(cancellationToken).ConfigureAwait(false);
        var completed = new List<HonuaGeoprocessingChainStepResult>(steps.Count);
        try
        {
            await ExecuteStepsAsync(steps, completed, cancellationToken).ConfigureAwait(false);
        }
        catch (HonuaProcessesException error)
        {
            error.CompletedSteps = completed;
            throw;
        }
        catch (OperationCanceledException error) when (completed.Count > 0)
        {
            throw new HonuaChainCanceledException(
                $"The chain was canceled after {completed.Count} finished steps.", error, error.CancellationToken)
            {
                CompletedSteps = completed
            };
        }
        catch (Exception error) when (completed.Count > 0)
        {
            var failure = error is HonuaException
                ? HonuaHttpFailure.FromCause(error)
                : HonuaHttpFailure.FromClient(HonuaFailureKind.Validation, "chain_step_refused") with { InnerException = error };
            throw new HonuaProcessesException($"Step {completed.Count + 1} of the chain could not run: {error.Message}", failure)
            {
                CompletedSteps = completed
            };
        }

        return new HonuaGeoprocessingChainResult
        {
            Steps = completed,
            Results = completed[^1].Results,
            JobIds = completed.Select(step => step.Job.JobId).ToArray()
        };
    }

    private async Task ExecuteStepsAsync(
        List<PlannedStep> steps,
        List<HonuaGeoprocessingChainStepResult> completed,
        CancellationToken cancellationToken)
    {
        var currentLayer = _state.Initial;
        for (var i = 0; i < steps.Count; i++)
        {
            if (i > 0 && steps[i - 1].Destination is null)
            {
                currentLayer = HonuaLayerReference.FromResult(completed[i - 1].Results).WithFallbackCrs(_state.Crs);
            }

            completed.Add(await ExecuteStepAsync(currentLayer, steps[i], i + 1, cancellationToken).ConfigureAwait(false));
        }
    }

    private HonuaGeoprocessingChain AppendOverlay(
        OverlayStepSpec spec,
        HonuaLayerReference overlayLayer,
        HonuaGeoprocessingExecutionOptions? execution)
    {
        ArgumentNullException.ThrowIfNull(overlayLayer);
        var parameters = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [spec.OverlayKey] = overlayLayer.ToFeatureInput(spec.ProcessId)
        };
        return Append(new PlannedStep
        {
            Kind = spec.Kind,
            Dispatch = StepDispatchKind.Overlay,
            ProcessId = spec.ProcessId,
            Parameters = parameters,
            Execution = execution
        });
    }

    private HonuaGeoprocessingChain Append(PlannedStep step)
    {
        var nextSteps = new List<PlannedStep>(_state.Steps.Count + 1);
        nextSteps.AddRange(_state.Steps);
        nextSteps.Add(step);
        return new HonuaGeoprocessingChain(_client, _state with { Steps = nextSteps });
    }

    private async Task<HonuaGeoprocessingChainStepResult> ExecuteStepAsync(
        HonuaLayerReference currentLayer,
        PlannedStep step,
        int stepNumber,
        CancellationToken cancellationToken)
    {
        var execution = ResolveStepExecution(step, stepNumber);
        var (processId, inputs) = ResolveStepInvocation(currentLayer, step);
        var (job, results) = await HonuaGeoprocessingFluentExtensions.ExecuteProcessStepAsync(
            _client,
            new ProcessStepCall(processId, inputs, execution),
            cancellationToken).ConfigureAwait(false);

        return new HonuaGeoprocessingChainStepResult
        {
            ProcessId = processId,
            Job = job,
            Results = results,
            IdempotencyKey = execution.IdempotencyKey
        };
    }

    private static (string ProcessId, Dictionary<string, JsonElement> Inputs) ResolveStepInvocation(
        HonuaLayerReference currentLayer,
        PlannedStep step) => step.Dispatch switch
        {
            StepDispatchKind.Buffer => HonuaGeoprocessingFluentExtensions.ResolveBufferStep(currentLayer, step.Parameters),
            StepDispatchKind.Dissolve => HonuaGeoprocessingFluentExtensions.ResolveDissolveStep(currentLayer, step.DissolveOptions),
            StepDispatchKind.Overlay => (
                step.ProcessId!,
                HonuaGeoprocessingFluentExtensions.MergeInputs(
                    HonuaGeoprocessingFluentExtensions.BuildOverlayPrimaryInputs(currentLayer, step.ProcessId!),
                    step.Parameters)),
            StepDispatchKind.Persist => (
                step.ProcessId!,
                HonuaGeoprocessingFluentExtensions.BuildSinkInputs(currentLayer, step.Destination!, step.Description!)),
            StepDispatchKind.Resolved => step.Resolver!(currentLayer),
            _ => (step.ProcessId!, ResolveCustomInputs(currentLayer, step))
        };

    private HonuaGeoprocessingExecutionOptions ResolveStepExecution(PlannedStep step, int stepIndex)
    {
        var baseOptions = step.Execution ?? _state.Options.Execution ?? new HonuaGeoprocessingExecutionOptions();
        if (step.Execution?.IdempotencyKey is not null)
        {
            return baseOptions;
        }

        var prefix = _state.Options.IdempotencyPrefix ?? _state.Options.Execution?.IdempotencyKey;
        if (string.IsNullOrWhiteSpace(prefix))
        {
            return baseOptions;
        }

        var derived = $"{prefix.Trim()}-{stepIndex.ToString(CultureInfo.InvariantCulture)}-{step.Kind}";
        return baseOptions with { IdempotencyKey = HonuaProcessesClient.ValidateIdempotencyKey(derived) };
    }

    private static HonuaCrsReference? ValidateChainOptions(
        HonuaLayerReference input,
        HonuaGeoprocessingChainOptions options)
    {
        if (options.IdempotencyPrefix is not null && options.Execution?.IdempotencyKey is not null)
        {
            throw new ArgumentException(
                "Supply either IdempotencyPrefix or Execution.IdempotencyKey on chain options, not both.",
                nameof(options));
        }

        if (options.IdempotencyPrefix is not null)
        {
            _ = HonuaProcessesClient.ValidateIdempotencyKey(options.IdempotencyPrefix);
        }

        var inputCrs = input.OutputCrs ?? input.Crs;
        if (options.Crs is not null && inputCrs is not null && options.Crs != inputCrs)
        {
            throw new ArgumentException(
                $"Chain CRS '{options.Crs.Code}' conflicts with input layer CRS '{inputCrs.Code}'.",
                nameof(options));
        }

        return inputCrs ?? options.Crs;
    }

    private readonly record struct OverlayStepSpec(string Kind, string ProcessId, string OverlayKey);

    private sealed record ChainState
    {
        public required HonuaLayerReference Initial { get; init; }
        public HonuaCrsReference? Crs { get; init; }
        public required HonuaGeoprocessingChainOptions Options { get; init; }
        public required List<PlannedStep> Steps { get; init; }
    }

    private enum StepDispatchKind
    {
        Buffer,
        Dissolve,
        Overlay,
        Persist,
        Resolved,
        Custom
    }

    private sealed record PlannedStep
    {
        public required string Kind { get; init; }
        public required StepDispatchKind Dispatch { get; init; }
        public string? ProcessId { get; init; }
        public required IReadOnlyDictionary<string, JsonElement> Parameters { get; init; }
        public HonuaDissolveOptions? DissolveOptions { get; init; }
        public HonuaLayerDestination? Destination { get; init; }
        public Func<HonuaLayerReference, (string ProcessId, Dictionary<string, JsonElement> Inputs)>? Resolver { get; init; }
        public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
        public HonuaProcessDescription? Description { get; init; }
    }
}
