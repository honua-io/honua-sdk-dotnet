// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Frozen;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

internal sealed class DeclaredInputs
{
    private static readonly string[] StoredLayerInputs =
        ["layerId", "where", "objectIds", "geometry", "geometryType", "inSR", "spatialRel"];

    private readonly FrozenSet<string> _names;

    private DeclaredInputs(string processId, IEnumerable<string> names)
    {
        ProcessId = processId;
        _names = names.ToFrozenSet(StringComparer.Ordinal);
    }

    public static DeclaredInputs AnyLayer { get; } = new("A layer process", [.. StoredLayerInputs, "input"]);

    public string ProcessId { get; }

    public static DeclaredInputs ForKey(string key) => new("A layer process", [key]);

    public static DeclaredInputs StoredLayer(string processId) => new(processId, StoredLayerInputs);

    public static DeclaredInputs Features(string processId) => new(processId, ["input"]);

    public static DeclaredInputs FeaturesWithSourceCrs(string processId) => new(processId, ["input", "sourceCrs"]);

    public static DeclaredInputs Of(HonuaProcessDescription process) => new(process.Id, process.Inputs.Keys);

    public bool Contains(string name) => _names.Contains(name);

    public void Require(string name, string setting)
    {
        if (!Contains(name))
        {
            throw new NotSupportedException(
                $"{ProcessId} does not accept {setting}: it declares no '{name}' input. " +
                $"Declared inputs: {string.Join(", ", _names.Order(StringComparer.Ordinal))}.");
        }
    }
}
