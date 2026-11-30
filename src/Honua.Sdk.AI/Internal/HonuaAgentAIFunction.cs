// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.AI.Models;
using Honua.Sdk.AI.Safety;
using Microsoft.Extensions.AI;

namespace Honua.Sdk.AI.Internal;

internal sealed class HonuaAgentAIFunction : AIFunction
{
    private readonly HonuaAgentToolkit _toolkit;
    private readonly HonuaToolSpec _spec;
    private readonly IReadOnlyDictionary<string, object?> _additionalProperties;

    internal HonuaAgentAIFunction(HonuaAgentToolkit toolkit, HonuaToolSpec spec)
    {
        _toolkit = toolkit;
        _spec = spec;
        _additionalProperties = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["title"] = spec.Title,
            ["readOnlyHint"] = !spec.IsMutating && spec.Effect == HonuaToolEffect.Read,
            ["destructiveHint"] = spec.IsMutating,
            ["effect"] = spec.Effect switch
            {
                HonuaToolEffect.Read => "read",
                HonuaToolEffect.Mutation => "mutation",
                HonuaToolEffect.Job => "job",
                _ => "read",
            },
        };
    }

    public override string Name => _spec.Name;

    public override string Description => _spec.Description;

    public override JsonElement JsonSchema => _spec.InputSchema;

    public override IReadOnlyDictionary<string, object?> AdditionalProperties => _additionalProperties;

    protected override async ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments,
        CancellationToken cancellationToken)
    {
        var converted = ConvertArguments(arguments);
        var result = await _toolkit.InvokeAsync(_spec.Name, converted, cancellationToken).ConfigureAwait(false);
        return result.ToJsonElement();
    }

    private static Dictionary<string, JsonElement> ConvertArguments(AIFunctionArguments? arguments)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (arguments is null)
        {
            return result;
        }

        foreach (var (key, value) in arguments)
        {
            result[key] = ConvertValueToJsonElement(value);
        }

        return result;
    }

    private static JsonElement ConvertValueToJsonElement(object? value)
    {
        if (value is JsonElement element)
        {
            return element.Clone();
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteValue(writer, value);
        }

        using var doc = JsonDocument.Parse(stream.ToArray());
        return doc.RootElement.Clone();
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null: writer.WriteNullValue(); break;
            case JsonElement el: el.WriteTo(writer); break;
            case string s: writer.WriteStringValue(s); break;
            case bool b: writer.WriteBooleanValue(b); break;
            case int i: writer.WriteNumberValue(i); break;
            case long l: writer.WriteNumberValue(l); break;
            case double d: writer.WriteNumberValue(d); break;
            case float f: writer.WriteNumberValue(f); break;
            case decimal m: writer.WriteNumberValue(m); break;
            case IEnumerable<KeyValuePair<string, object?>> map: WriteObjectValue(writer, map); break;
            case System.Collections.IEnumerable seq: WriteSequenceValue(writer, seq); break;
            default: writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
        }
    }

    private static void WriteObjectValue(Utf8JsonWriter writer, IEnumerable<KeyValuePair<string, object?>> map)
    {
        writer.WriteStartObject();
        foreach (var (k, v) in map)
        {
            writer.WritePropertyName(k);
            WriteValue(writer, v);
        }

        writer.WriteEndObject();
    }

    private static void WriteSequenceValue(Utf8JsonWriter writer, System.Collections.IEnumerable seq)
    {
        writer.WriteStartArray();
        foreach (var item in seq)
        {
            WriteValue(writer, item);
        }

        writer.WriteEndArray();
    }
}
