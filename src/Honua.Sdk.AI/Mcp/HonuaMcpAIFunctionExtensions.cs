// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Honua.Sdk.AI.Mcp;

/// <summary>Bridges remote MCP tools discovered via <see cref="IHonuaMcpClient"/> into <c>Microsoft.Extensions.AI</c> <see cref="AIFunction"/> instances.</summary>
public static class HonuaMcpAIFunctionExtensions
{
    private const int MaxToolListPages = 50;

    /// <summary>Lists all tools from an MCP server and adapts each tool into an AOT-safe <see cref="AIFunction"/>.</summary>
    public static async Task<IReadOnlyList<AIFunction>> AsAIFunctionsAsync(
        this IHonuaMcpClient client,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        var functions = new List<AIFunction>();
        string? cursor = null;
        for (var page = 0; page < MaxToolListPages; page++)
        {
            var listed = await client.ListToolsAsync(cursor, cancellationToken).ConfigureAwait(false);
            foreach (var tool in listed.Tools)
            {
                functions.Add(client.ToAIFunction(tool));
            }

            if (string.IsNullOrWhiteSpace(listed.NextCursor))
            {
                break;
            }

            cursor = listed.NextCursor;
        }

        return functions;
    }

    /// <summary>Adapts a single <see cref="McpToolDefinition"/> into an AOT-safe <see cref="AIFunction"/> invoking <see cref="IHonuaMcpClient.CallToolAsync"/>.</summary>
    public static AIFunction ToAIFunction(this IHonuaMcpClient client, McpToolDefinition tool)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(tool);
        return new HonuaMcpAIFunction(client, tool);
    }

    private sealed class HonuaMcpAIFunction : AIFunction
    {
        private readonly IHonuaMcpClient _client;
        private readonly McpToolDefinition _tool;
        private readonly JsonElement _schema;

        internal HonuaMcpAIFunction(IHonuaMcpClient client, McpToolDefinition tool)
        {
            _client = client;
            _tool = tool;
            _schema = tool.InputSchema ?? CreateDefaultSchema();
        }

        public override string Name => _tool.Name;

        public override string Description => _tool.Description ?? string.Empty;

        public override JsonElement JsonSchema => _schema;

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var argElement = SerializeArguments(arguments);
            var result = await _client.CallToolAsync(_tool.Name, argElement, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.SerializeToElement(result, McpJsonContext.Default.McpCallToolResult);
        }

        private static JsonElement SerializeArguments(AIFunctionArguments? arguments)
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                if (arguments is not null)
                {
                    foreach (var (key, value) in arguments)
                    {
                        writer.WritePropertyName(key);
                        WriteValue(writer, value);
                    }
                }

                writer.WriteEndObject();
            }

            using var doc = JsonDocument.Parse(stream.GetBuffer().AsMemory(0, (int)stream.Length));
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
                case IEnumerable<KeyValuePair<string, object?>> map:
                    writer.WriteStartObject();
                    foreach (var (k, v) in map)
                    {
                        writer.WritePropertyName(k);
                        WriteValue(writer, v);
                    }

                    writer.WriteEndObject();
                    break;
                case System.Collections.IEnumerable seq:
                    writer.WriteStartArray();
                    foreach (var item in seq)
                    {
                        WriteValue(writer, item);
                    }

                    writer.WriteEndArray();
                    break;
                default:
                    writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
                    break;
            }
        }

        private static JsonElement CreateDefaultSchema()
        {
            using var doc = JsonDocument.Parse("{\"type\":\"object\",\"properties\":{}}");
            return doc.RootElement.Clone();
        }
    }
}
