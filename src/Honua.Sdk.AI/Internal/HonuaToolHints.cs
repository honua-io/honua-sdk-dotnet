// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.AI.Models;
using Honua.Sdk.AI.Safety;

namespace Honua.Sdk.AI.Internal;

internal sealed record HonuaToolHints(string Title, HonuaToolEffect Effect, bool IsDestructive)
{
    private const string TitleKey = "title";
    private const string ReadOnlyKey = "readOnlyHint";
    private const string DestructiveKey = "destructiveHint";

    internal static HonuaToolHints FromSpec(HonuaToolSpec spec)
        => new(spec.Title, spec.Effect, spec.IsMutating);

    internal static HonuaToolHints FromMcpTool(McpToolDefinition tool)
    {
        var annotations = tool.Annotations is { ValueKind: JsonValueKind.Object } declared
            ? declared.EnumerateObject().ToLookup(property => property.Name, property => (object?)property.Value, StringComparer.Ordinal)
            : null;
        var hints = annotations?.ToDictionary(values => values.Key, values => values.Last(), StringComparer.Ordinal) ?? [];
        var parsed = FromDeclaredHints(hints, tool.Name);
        return string.IsNullOrWhiteSpace(tool.Title) ? parsed : parsed with { Title = tool.Title };
    }

    // A tool is a read only when it says so without also claiming to be destructive.
    internal static HonuaToolHints FromDeclaredHints(
        IReadOnlyDictionary<string, object?> hints,
        string fallbackTitle)
    {
        var destructive = ReadFlag(hints, DestructiveKey);
        var isRead = ReadFlag(hints, ReadOnlyKey) == true && destructive != true;
        return new HonuaToolHints(
            ReadText(hints, TitleKey) ?? fallbackTitle,
            isRead ? HonuaToolEffect.Read : HonuaToolEffect.Mutation,
            !isRead && destructive != false);
    }

    internal IReadOnlyDictionary<string, object?> ToAdditionalProperties()
        => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [TitleKey] = Title,
            [ReadOnlyKey] = !IsDestructive && Effect == HonuaToolEffect.Read,
            [DestructiveKey] = IsDestructive,
            ["effect"] = Effect switch
            {
                HonuaToolEffect.Mutation => "mutation",
                HonuaToolEffect.Job => "job",
                _ => "read",
            },
        };

    private static bool? ReadFlag(IReadOnlyDictionary<string, object?> hints, string key)
        => hints.GetValueOrDefault(key) switch
        {
            bool flag => flag,
            JsonElement { ValueKind: JsonValueKind.True } => true,
            JsonElement { ValueKind: JsonValueKind.False } => false,
            _ => null,
        };

    private static string? ReadText(IReadOnlyDictionary<string, object?> hints, string key)
        => hints.GetValueOrDefault(key) switch
        {
            string text => text,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null,
        };
}
