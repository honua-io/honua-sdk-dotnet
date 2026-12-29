// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections;
using Honua.Sdk.AI.Models;

namespace Honua.Sdk.AI.Tools;

/// <summary>The tools a <see cref="HonuaAgentToolkit"/> can run, with the reason for each registered tool it leaves out.</summary>
public sealed class HonuaToolCollection : IReadOnlyList<HonuaToolSpec>
{
    private readonly IReadOnlyList<HonuaToolSpec> _tools;

    internal HonuaToolCollection(IReadOnlyList<HonuaToolSpec> tools, IReadOnlyList<HonuaOmittedTool> omitted, string? emptyReason)
    {
        _tools = tools;
        Omitted = omitted;
        EmptyReason = emptyReason;
    }

    /// <summary>Registered tools that cannot run, each with the reason.</summary>
    public IReadOnlyList<HonuaOmittedTool> Omitted { get; }

    /// <summary>Says why the list is empty; null when it holds a tool.</summary>
    public string? EmptyReason { get; }

    /// <summary>Number of tools that can run.</summary>
    public int Count => _tools.Count;

    /// <summary>Returns the tool at a position of the list.</summary>
    public HonuaToolSpec this[int index] => _tools[index];

    /// <summary>Enumerates the tools that can run.</summary>
    public IEnumerator<HonuaToolSpec> GetEnumerator() => _tools.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>A registered tool that the toolkit does not list, and why.</summary>
public sealed record HonuaOmittedTool
{
    /// <summary>Canonical tool name.</summary>
    public required string Name { get; init; }

    /// <summary>Why the tool cannot run.</summary>
    public required string Reason { get; init; }
}
