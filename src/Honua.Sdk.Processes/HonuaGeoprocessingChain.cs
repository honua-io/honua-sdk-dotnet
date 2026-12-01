// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

/// <summary>Default CRS, execution, and idempotency prefix settings for a <see cref="HonuaGeoprocessingChain"/>.</summary>
public sealed record HonuaGeoprocessingChainOptions
{
    /// <summary>Optional default CRS carried across chained steps and fallback persist SRID.</summary>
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

    /// <summary>Appends a custom registered OGC process step.</summary>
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

    /// <summary>Appends a governed catalog persistence step (<c>sink.honua-layer</c>) targeting a typed destination.</summary>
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

    /// <summary>Appends a governed catalog persistence step (<c>sink.honua-layer</c>) using the chain CRS SRID or EPSG:4326.</summary>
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

        var currentLayer = _state.Initial;
        var completed = new List<HonuaGeoprocessingChainStepResult>(_state.Steps.Count);
        for (var i = 0; i < _state.Steps.Count; i++)
        {
            var step = _state.Steps[i];
            var context = new ChainStepExecutionContext
            {
                CurrentLayer = currentLayer,
                Step = step,
                Execution = ResolveStepExecution(step, i + 1),
                HasNextStep = i + 1 < _state.Steps.Count
            };
            var (stepResult, nextLayer) = await ExecuteStepAsync(context, cancellationToken).ConfigureAwait(false);
            completed.Add(stepResult);
            currentLayer = nextLayer;
        }

        return new HonuaGeoprocessingChainResult
        {
            Steps = completed,
            Results = completed[^1].Results,
            JobIds = completed.Select(step => step.Job.JobId).ToArray()
        };
    }

    private HonuaGeoprocessingChain AppendOverlay(
        OverlayStepSpec spec,
        HonuaLayerReference overlayLayer,
        HonuaGeoprocessingExecutionOptions? execution)
    {
        ArgumentNullException.ThrowIfNull(overlayLayer);
        var parameters = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [spec.OverlayKey] = HonuaLayerDestination.SerializeString(overlayLayer.ToOverlayUri(spec.ProcessId))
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

    private async Task<(HonuaGeoprocessingChainStepResult StepResult, HonuaLayerReference NextLayer)> ExecuteStepAsync(
        ChainStepExecutionContext context,
        CancellationToken cancellationToken)
    {
        var (processId, inputs) = ResolveStepInvocation(context.CurrentLayer, context.Step);
        var (job, results) = await HonuaGeoprocessingFluentExtensions.ExecuteProcessStepAsync(
            _client,
            new ProcessStepCall(processId, inputs, context.Execution),
            cancellationToken).ConfigureAwait(false);

        var stepResult = new HonuaGeoprocessingChainStepResult
        {
            ProcessId = processId,
            Job = job,
            Results = results,
            IdempotencyKey = context.Execution.IdempotencyKey
        };

        var nextLayer = !context.HasNextStep || context.Step.Destination is not null
            ? context.CurrentLayer
            : HonuaLayerReference.FromResult(results, null, _state.Crs);
        return (stepResult, nextLayer);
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
            HonuaGeoprocessingFluentExtensions.BuildSinkInputs(currentLayer, step.Destination!)),
        StepDispatchKind.Resolved => step.Resolver!(currentLayer),
        _ => (
            step.ProcessId!,
            HonuaGeoprocessingFluentExtensions.MergeInputs(currentLayer.ToInputs(), step.Parameters))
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
    }

    private sealed record ChainStepExecutionContext
    {
        public required HonuaLayerReference CurrentLayer { get; init; }
        public required PlannedStep Step { get; init; }
        public required HonuaGeoprocessingExecutionOptions Execution { get; init; }
        public bool HasNextStep { get; init; }
    }
}
