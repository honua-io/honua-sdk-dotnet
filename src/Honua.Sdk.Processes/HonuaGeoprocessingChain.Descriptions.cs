// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public sealed partial class HonuaGeoprocessingChain
{
    private async Task<List<PlannedStep>> DescribeStepsAsync(CancellationToken cancellationToken)
    {
        var descriptions = new Dictionary<string, HonuaProcessDescription>(StringComparer.Ordinal);
        var steps = new List<PlannedStep>(_state.Steps.Count);
        foreach (var step in _state.Steps)
        {
            if (step.Dispatch is not (StepDispatchKind.Persist or StepDispatchKind.Custom))
            {
                steps.Add(step);
                continue;
            }

            if (!descriptions.TryGetValue(step.ProcessId!, out var description))
            {
                description = await DescribeAsync(step, cancellationToken).ConfigureAwait(false);
                descriptions.Add(step.ProcessId!, description);
            }

            EnsureStepFits(step, description, isFirst: steps.Count == 0);
            steps.Add(step with { Description = description });
        }

        return steps;
    }

    private Task<HonuaProcessDescription> DescribeAsync(PlannedStep step, CancellationToken cancellationToken)
        => step.Dispatch == StepDispatchKind.Persist
            ? HonuaGeoprocessingFluentExtensions.DescribePersistAsync(_client, cancellationToken)
            : _client.GetProcessAsync(step.ProcessId!, cancellationToken);

    private static void EnsureStepFits(PlannedStep step, HonuaProcessDescription description, bool isFirst)
    {
        var declared = DeclaredInputs.Of(description);
        foreach (var name in step.Parameters.Keys)
        {
            declared.Require(name, $"the step input '{name}'");
        }

        if (!isFirst && !SuppliesLayer(step, declared))
        {
            declared.Require(ResultInputKey, "the result of the step before it");
        }
    }

    private static Dictionary<string, JsonElement> ResolveCustomInputs(HonuaLayerReference currentLayer, PlannedStep step)
        => SuppliesLayer(step, DeclaredInputs.Of(step.Description!))
            ? new Dictionary<string, JsonElement>(step.Parameters, StringComparer.Ordinal)
            : HonuaGeoprocessingFluentExtensions.MergeInputs(currentLayer.ToInputs(step.Description!), step.Parameters);

    // A process without a layer input, such as data-management.copy-features, runs on what the caller supplies.
    private static bool SuppliesLayer(PlannedStep step, DeclaredInputs declared)
        => step.Parameters.ContainsKey(ResultInputKey) || step.Parameters.ContainsKey("layerId") ||
            (step.Parameters.Count > 0 && !declared.Contains(ResultInputKey) && !declared.Contains("layerId"));
}
