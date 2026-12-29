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

            var declared = DeclaredInputs.Of(description);
            EnsureParametersAreDeclared(step, declared);
            if (steps.Count > 0 && !SuppliesLayer(step))
            {
                declared.Require(ResultInputKey, "the result of the step before it");
            }

            steps.Add(step with { Description = description });
        }

        return steps;
    }

    private Task<HonuaProcessDescription> DescribeAsync(PlannedStep step, CancellationToken cancellationToken)
        => step.Dispatch == StepDispatchKind.Persist
            ? HonuaGeoprocessingFluentExtensions.DescribePersistAsync(_client, cancellationToken)
            : _client.GetProcessAsync(step.ProcessId!, cancellationToken);

    private static void EnsureParametersAreDeclared(PlannedStep step, DeclaredInputs declared)
    {
        foreach (var name in step.Parameters.Keys)
        {
            declared.Require(name, $"the step input '{name}'");
        }
    }

    private static Dictionary<string, JsonElement> ResolveCustomInputs(HonuaLayerReference currentLayer, PlannedStep step)
    {
        if (SuppliesLayer(step) || RunsWithoutLayer(currentLayer, step))
        {
            return new Dictionary<string, JsonElement>(step.Parameters, StringComparer.Ordinal);
        }

        var layerInputs = currentLayer.ToInputs(step.Description!);
        return layerInputs.Keys.FirstOrDefault(step.Parameters.ContainsKey) is { } repeated
            ? throw new ArgumentException($"Both the layer and the step '{step.ProcessId}' set the input '{repeated}'. Set it once.")
            : HonuaGeoprocessingFluentExtensions.MergeInputs(layerInputs, step.Parameters);
    }

    private static bool SuppliesLayer(PlannedStep step)
        => step.Parameters.ContainsKey(ResultInputKey) || step.Parameters.ContainsKey("layerId");

    // A process without a layer input, such as data-management.copy-features, runs on what the caller supplies.
    private static bool RunsWithoutLayer(HonuaLayerReference layer, PlannedStep step)
    {
        var declared = DeclaredInputs.Of(step.Description!);
        return step.Parameters.Count > 0 &&
            new[] { layer.WireKey, ResultInputKey, "layerId" }.All(key => !declared.Contains(key));
    }
}
