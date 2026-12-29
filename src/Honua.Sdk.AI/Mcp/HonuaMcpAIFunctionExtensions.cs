// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.AI.Models;
using Honua.Sdk.AI.Safety;
using Microsoft.Extensions.AI;

namespace Honua.Sdk.AI.Mcp;

/// <summary>Bridges remote MCP tools discovered via <see cref="IHonuaMcpClient"/> into <c>Microsoft.Extensions.AI</c> <see cref="AIFunction"/> instances.</summary>
public static class HonuaMcpAIFunctionExtensions
{
    /// <summary>Lists every MCP server tool as an <see cref="AIFunction"/> guarded by a safety policy that is read-only by default, or throws when the list has no end.</summary>
    public static async Task<IReadOnlyList<AIFunction>> AsAIFunctionsAsync(
        this IHonuaMcpClient client,
        HonuaAgentSafetyPolicy? policy = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        var functions = new List<AIFunction>();
        await foreach (var page in LinkPager.ReadPagesAsync<McpListToolsResult, PageToken>(
            new PageToken(Value: null), ReadPageAsync, maxPages: null, cancellationToken).ConfigureAwait(false))
        {
            functions.AddRange(page.Tools.Select(tool => client.ToAIFunction(tool, policy)));
        }

        return functions;

        async Task<LinkedPage<McpListToolsResult, PageToken>> ReadPageAsync(PageToken cursor, CancellationToken token)
        {
            var page = await client.ListToolsAsync(cursor.Value, token).ConfigureAwait(false);
            return new(page, page.Tools.Count, PageToken.Following(page.NextCursor))
            {
                MayBeEmpty = true,
                CreateIncompleteFailure = IncompleteToolList,
            };
        }

        static HonuaMcpException IncompleteToolList(string message) => new(
            $"The server's tools/list cannot be read to its end. No partial tool list is returned. {message}", HonuaHttpFailure.InvalidResponse());
    }

    /// <summary>Adapts one MCP server tool into an <see cref="AIFunction"/> guarded by a safety policy that is read-only by default.</summary>
    public static AIFunction ToAIFunction(
        this IHonuaMcpClient client,
        McpToolDefinition tool,
        HonuaAgentSafetyPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(tool);
        return new ArgumentCheckedAIFunction(new HonuaMcpAIFunction(client, tool), policy ?? new HonuaAgentSafetyPolicy());
    }

    private sealed class ArgumentCheckedAIFunction(AIFunction function, HonuaAgentSafetyPolicy policy)
        : DelegatingAIFunction(function.WithSafetyPolicy(policy))
    {
        private readonly HonuaToolSpec _spec = HonuaSafetyPolicyAIFunctionExtensions.Describe(function);

        protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            policy.RequirePermitted(_spec);
            HonuaToolArgumentValidator.Require(Name, JsonSchema, HonuaAIFunctionArgumentWriter.ToJsonElements(arguments));
            return base.InvokeCoreAsync(arguments, cancellationToken);
        }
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
            AdditionalProperties = HonuaToolHints.FromMcpTool(tool).ToAdditionalProperties();
        }

        public override string Name => _tool.Name;

        public override string Description => _tool.Description ?? string.Empty;

        public override JsonElement JsonSchema => _schema;

        public override IReadOnlyDictionary<string, object?> AdditionalProperties { get; }

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var argElement = HonuaAIFunctionArgumentWriter.ToJsonObject(arguments);
            var result = await _client.CallToolAsync(_tool.Name, argElement, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.SerializeToElement(
                result.IsError ? WithoutCredentials(result) : result,
                McpJsonContext.Default.McpCallToolResult);
        }

        private static McpCallToolResult WithoutCredentials(McpCallToolResult failure) => failure with
        {
            Content = failure.Content
                .Select(static block => block with
                {
                    Text = HonuaJsonSanitizer.ScrubStringValue(block.Text),
                    Resource = Sanitize(block.Resource),
                    Name = HonuaJsonSanitizer.ScrubStringValue(block.Name),
                    Title = HonuaJsonSanitizer.ScrubStringValue(block.Title),
                    Uri = HonuaJsonSanitizer.ScrubStringValue(block.Uri),
                    Description = HonuaJsonSanitizer.ScrubStringValue(block.Description),
                })
                .ToArray(),
            StructuredContent = Sanitize(failure.StructuredContent),
        };

        private static JsonElement? Sanitize(JsonElement? value)
            => value is { } present ? HonuaJsonSanitizer.SanitizeElement(present) : null;

        private static JsonElement CreateDefaultSchema()
        {
            using var doc = JsonDocument.Parse("{\"type\":\"object\",\"properties\":{}}");
            return doc.RootElement.Clone();
        }
    }
}
