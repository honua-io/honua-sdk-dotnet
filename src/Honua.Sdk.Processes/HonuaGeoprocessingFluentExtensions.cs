// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Processes.Exceptions;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

/// <summary>Execution wait, polling, response-mode, and idempotency settings for fluent geoprocessing calls.</summary>
public sealed record HonuaGeoprocessingExecutionOptions
{
    /// <summary>Elapsed wait timeout for job completion.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Optional polling interval between status requests.</summary>
    public TimeSpan? PollingInterval { get; init; }

    /// <summary>Optional Idempotency-Key HTTP header value.</summary>
    public string? IdempotencyKey { get; init; }

    /// <summary>OGC response mode (<c>document</c> or <c>raw</c>).</summary>
    public string ResponseMode { get; init; } = "document";
}

/// <summary>Typed options for fluent vector buffer operations (<c>analytics.buffer-aggregate</c>).</summary>
public sealed record HonuaBufferOptions
{
    /// <summary>Buffer distance in <see cref="Unit"/>.</summary>
    public double Distance { get; init; }

    /// <summary>Distance unit name; defaults to <c>meters</c>.</summary>
    public string Unit { get; init; } = "meters";

    /// <summary>Whether to dissolve overlapping output buffers.</summary>
    public bool Dissolve { get; init; }

    /// <summary>Optional attribute fields to group dissolved outputs by.</summary>
    public IReadOnlyList<string>? GroupByFields { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for fluent vector dissolve operations (<c>analytics.buffer-aggregate-managed</c>).</summary>
public sealed record HonuaDissolveOptions
{
    /// <summary>Distance unit name; defaults to <c>meters</c>.</summary>
    public string Unit { get; init; } = "meters";

    /// <summary>Optional attribute fields to group dissolved features by.</summary>
    public IReadOnlyList<string>? GroupByFields { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed request for binary vector overlay operations with optional execution settings.</summary>
public sealed record HonuaOverlayRequest
{
    /// <summary>Secondary overlay, clip, or erase layer reference.</summary>
    public required HonuaLayerReference Overlay { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed request for catalog layer persistence (<c>sink.honua-layer</c>) with optional execution settings.</summary>
public sealed record HonuaPersistLayerRequest
{
    /// <summary>Source layer reference to persist.</summary>
    public required HonuaLayerReference Source { get; init; }

    /// <summary>Governed catalog destination.</summary>
    public required HonuaLayerDestination Destination { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

internal readonly record struct ProcessStepCall(
    string ProcessId,
    IReadOnlyDictionary<string, JsonElement> Inputs,
    HonuaGeoprocessingExecutionOptions? Execution);

/// <summary>Fluent typed vector geoprocessing and chain extensions for <see cref="IHonuaProcessesClient"/>.</summary>
public static class HonuaGeoprocessingFluentExtensions
{
    internal const string BufferProcessId = "analytics.buffer-aggregate";
    internal const string ClipProcessId = "overlay.clip";
    internal const string DissolveProcessId = "analytics.buffer-aggregate-managed";
    internal const string IntersectProcessId = "overlay.intersect";
    internal const string UnionProcessId = "overlay.union";
    internal const string EraseProcessId = "overlay.erase";
    internal const string PersistLayerProcessId = "sink.honua-layer";

    /// <summary>Buffers features in a layer by a finite distance via <c>analytics.buffer-aggregate</c>.</summary>
    public static Task<HonuaProcessResults> BufferAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        double distance,
        CancellationToken cancellationToken = default)
        => client.BufferAsync(input, new HonuaBufferOptions { Distance = distance }, cancellationToken);

    /// <summary>Buffers features in a layer using typed buffer options via <c>analytics.buffer-aggregate</c>.</summary>
    public static async Task<HonuaProcessResults> BufferAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaBufferOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = MergeInputs(input.ToInputs(), BuildBufferParams(options.Distance, options));
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(BufferProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Clips an input layer against a clip layer via <c>overlay.clip</c>.</summary>
    public static Task<HonuaProcessResults> ClipAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaLayerReference clipLayer,
        CancellationToken cancellationToken = default)
        => client.ClipAsync(input, new HonuaOverlayRequest { Overlay = clipLayer }, cancellationToken);

    /// <summary>Clips an input layer against a clip layer with execution options via <c>overlay.clip</c>.</summary>
    public static Task<HonuaProcessResults> ClipAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaOverlayRequest request,
        CancellationToken cancellationToken = default)
        => RunOverlayAsync(client, new OverlayCall(input, ClipProcessId, "clip", request), cancellationToken);

    /// <summary>Dissolves layer geometries with optional grouping fields via <c>analytics.buffer-aggregate-managed</c>.</summary>
    public static async Task<HonuaProcessResults> DissolveAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaDissolveOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);

        var resolved = options ?? new HonuaDissolveOptions();
        var inputs = MergeInputs(input.ToInputs(), BuildDissolveParams(resolved));
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(DissolveProcessId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Intersects an input layer with an overlay layer via <c>overlay.intersect</c>.</summary>
    public static Task<HonuaProcessResults> IntersectAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaLayerReference overlayLayer,
        CancellationToken cancellationToken = default)
        => client.IntersectAsync(input, new HonuaOverlayRequest { Overlay = overlayLayer }, cancellationToken);

    /// <summary>Intersects an input layer with an overlay layer with execution options via <c>overlay.intersect</c>.</summary>
    public static Task<HonuaProcessResults> IntersectAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaOverlayRequest request,
        CancellationToken cancellationToken = default)
        => RunOverlayAsync(client, new OverlayCall(input, IntersectProcessId, "overlay", request), cancellationToken);

    /// <summary>Unions an input layer with an overlay layer via <c>overlay.union</c>.</summary>
    public static Task<HonuaProcessResults> UnionAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaLayerReference overlayLayer,
        CancellationToken cancellationToken = default)
        => client.UnionAsync(input, new HonuaOverlayRequest { Overlay = overlayLayer }, cancellationToken);

    /// <summary>Unions an input layer with an overlay layer with execution options via <c>overlay.union</c>.</summary>
    public static Task<HonuaProcessResults> UnionAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaOverlayRequest request,
        CancellationToken cancellationToken = default)
        => RunOverlayAsync(client, new OverlayCall(input, UnionProcessId, "overlay", request), cancellationToken);

    /// <summary>Erases an erase layer from an input layer via <c>overlay.erase</c>.</summary>
    public static Task<HonuaProcessResults> EraseAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaLayerReference eraseLayer,
        CancellationToken cancellationToken = default)
        => client.EraseAsync(input, new HonuaOverlayRequest { Overlay = eraseLayer }, cancellationToken);

    /// <summary>Erases an erase layer from an input layer with execution options via <c>overlay.erase</c>.</summary>
    public static Task<HonuaProcessResults> EraseAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaOverlayRequest request,
        CancellationToken cancellationToken = default)
        => RunOverlayAsync(client, new OverlayCall(input, EraseProcessId, "erase", request), cancellationToken);

    /// <summary>Persists a layer reference to a governed catalog destination via <c>sink.honua-layer</c>.</summary>
    public static Task<HonuaProcessResults> PersistLayerAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference source,
        HonuaLayerDestination destination,
        CancellationToken cancellationToken = default)
        => client.PersistLayerAsync(new HonuaPersistLayerRequest { Source = source, Destination = destination }, cancellationToken);

    /// <summary>Persists a layer reference to a governed catalog destination with execution options via <c>sink.honua-layer</c>.</summary>
    public static async Task<HonuaProcessResults> PersistLayerAsync(
        this IHonuaProcessesClient client,
        HonuaPersistLayerRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Source);
        ArgumentNullException.ThrowIfNull(request.Destination);

        var inputs = BuildSinkInputs(request.Source, request.Destination);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(PersistLayerProcessId, inputs, request.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Starts an immutable fluent geoprocessing chain over an input layer reference.</summary>
    public static HonuaGeoprocessingChain Chain(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaGeoprocessingChainOptions? options = null)
        => HonuaGeoprocessingChain.Create(client, input, options);

    internal static Dictionary<string, JsonElement> BuildBufferParams(double distance, HonuaBufferOptions? options)
    {
        var opts = options ?? new HonuaBufferOptions { Distance = distance };
        var unit = string.IsNullOrWhiteSpace(opts.Unit) ? "meters" : opts.Unit.Trim();
        var parameters = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["distance"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(distance, nameof(distance))),
            ["unit"] = HonuaLayerDestination.SerializeString(unit),
            ["dissolve"] = HonuaLayerDestination.SerializeString(opts.Dissolve ? "true" : "false")
        };

        var groupBy = HonuaLayerReference.FormatFieldList(opts.GroupByFields);
        if (groupBy is not null)
        {
            parameters["groupByFields"] = HonuaLayerDestination.SerializeString(groupBy);
        }

        return parameters;
    }

    internal static Dictionary<string, JsonElement> BuildDissolveParams(HonuaDissolveOptions? options)
    {
        var opts = options ?? new HonuaDissolveOptions();
        var unit = string.IsNullOrWhiteSpace(opts.Unit) ? "meters" : opts.Unit.Trim();
        var parameters = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["distance"] = HonuaLayerDestination.SerializeString("0"),
            ["unit"] = HonuaLayerDestination.SerializeString(unit),
            ["dissolve"] = HonuaLayerDestination.SerializeString("true")
        };

        var groupBy = HonuaLayerReference.FormatFieldList(opts.GroupByFields);
        if (groupBy is not null)
        {
            parameters["groupByFields"] = HonuaLayerDestination.SerializeString(groupBy);
        }

        return parameters;
    }

    internal static Dictionary<string, JsonElement> BuildSinkInputs(
        HonuaLayerReference source,
        HonuaLayerDestination destination)
    {
        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["input"] = HonuaLayerDestination.SerializeString(source.ToOverlayUri())
        };

        foreach (var kvp in destination.ToInputs())
        {
            inputs[kvp.Key] = kvp.Value;
        }

        return inputs;
    }

    internal static Dictionary<string, JsonElement> MergeInputs(
        IReadOnlyDictionary<string, JsonElement> baseInputs,
        IReadOnlyDictionary<string, JsonElement> extraInputs)
    {
        var merged = new Dictionary<string, JsonElement>(baseInputs.Count + extraInputs.Count, StringComparer.Ordinal);
        foreach (var kvp in baseInputs)
        {
            merged[kvp.Key] = kvp.Value;
        }

        foreach (var kvp in extraInputs)
        {
            merged[kvp.Key] = kvp.Value;
        }

        return merged;
    }

    internal static async Task<(HonuaProcessJobStatus Job, HonuaProcessResults Results)> ExecuteProcessStepAsync(
        IHonuaProcessesClient client,
        ProcessStepCall call,
        CancellationToken cancellationToken)
    {
        var opts = call.Execution ?? new HonuaGeoprocessingExecutionOptions();
        var request = new HonuaProcessExecuteRequest
        {
            Inputs = HonuaProcessExecuteInputs.FromDirectInputs(call.Inputs),
            Response = opts.ResponseMode,
            IdempotencyKey = opts.IdempotencyKey
        };

        var submitted = await client.SubmitJobAsync(call.ProcessId, request, cancellationToken).ConfigureAwait(false);
        var terminal = await ResolveTerminalJobAsync(client, submitted, opts, cancellationToken).ConfigureAwait(false);
        var results = await client.GetJobResultsAsync(terminal.JobId, cancellationToken).ConfigureAwait(false);
        return (terminal, results);
    }

    private static async Task<HonuaProcessResults> RunOverlayAsync(
        IHonuaProcessesClient client,
        OverlayCall call,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(call.Input);
        ArgumentNullException.ThrowIfNull(call.Request);
        ArgumentNullException.ThrowIfNull(call.Request.Overlay);

        var overlayParams = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [call.OverlayKey] = HonuaLayerDestination.SerializeString(call.Request.Overlay.ToOverlayUri())
        };
        var inputs = MergeInputs(call.Input.ToInputs(), overlayParams);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(call.ProcessId, inputs, call.Request.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    private static async Task<HonuaProcessJobStatus> ResolveTerminalJobAsync(
        IHonuaProcessesClient client,
        HonuaProcessJobStatus submitted,
        HonuaGeoprocessingExecutionOptions options,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(submitted.JobId))
        {
            throw new HonuaProcessesException(HttpStatusCode.BadGateway, "Process submission returned a job without a jobID.");
        }

        if (string.Equals(submitted.Status, "successful", StringComparison.Ordinal))
        {
            return submitted;
        }

        if (submitted.Status is "failed" or "dismissed")
        {
            throw new HonuaProcessesException(
                HttpStatusCode.UnprocessableEntity,
                $"Process job '{submitted.JobId}' {submitted.Status}: {submitted.Message}")
            {
                JobId = submitted.JobId
            };
        }

        return await client.WaitForTerminalAsync(
            submitted.JobId,
            options.Timeout,
            options.PollingInterval,
            cancellationToken).ConfigureAwait(false);
    }

    private static string FormatFiniteNumber(double value, string paramName)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"{paramName} must be a finite number.");
        }

        return value.ToString("G17", CultureInfo.InvariantCulture);
    }

    private readonly record struct OverlayCall(
        HonuaLayerReference Input,
        string ProcessId,
        string OverlayKey,
        HonuaOverlayRequest Request);
}
