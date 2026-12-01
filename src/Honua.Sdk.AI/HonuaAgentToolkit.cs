// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.AI.Models;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.AI.Tools;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Processes;
using Microsoft.Extensions.AI;

namespace Honua.Sdk.AI;

/// <summary>Honua SDK client dependencies supplied to <see cref="HonuaAgentToolkit"/>.</summary>
public sealed record HonuaAgentClients
{
    /// <summary>Optional target server origin validated against <see cref="HonuaAgentSafetyPolicy"/> SSRF and allowlist rules.</summary>
    public Uri? TargetOrigin { get; init; }

    /// <summary>Optional protocol-neutral source factory powering gRPC-first <c>honua_query_features</c> and <c>honua_describe_layer</c>.</summary>
    public IHonuaSourceFactory? SourceFactory { get; init; }

    /// <summary>Optional provider-neutral feature query client powering <c>honua_query_features</c>.</summary>
    public IHonuaFeatureQueryClient? FeatureQueryClient { get; init; }

    /// <summary>Optional provider-neutral feature descriptor client powering <c>honua_describe_layer</c>.</summary>
    public IHonuaFeatureDescriptorClient? FeatureDescriptorClient { get; init; }

    /// <summary>Optional native catalog discovery client powering <c>honua_portal_search</c> when Portal is not configured.</summary>
    public IHonuaCatalogClient? CatalogClient { get; init; }

    /// <summary>Optional FeatureServer client powering <c>honua_query_features</c> and <c>honua_describe_layer</c>.</summary>
    public IHonuaFeatureServerClient? FeatureServerClient { get; init; }

    /// <summary>Optional 3D Scene client powering <c>honua_list_scenes</c> and <c>honua_resolve_scene</c>.</summary>
    public IHonuaSceneClient? SceneClient { get; init; }

    /// <summary>Optional sharing facade client powering <c>honua_portal_search</c>.</summary>
    public IHonuaPortalClient? PortalClient { get; init; }

    /// <summary>Optional OGC Processes client powering <c>honua_gp_list_processes</c> and <c>honua_gp_execute</c>.</summary>
    public IHonuaProcessesClient? ProcessesClient { get; init; }

    /// <summary>Optional read-only Admin Ops client powering <c>honua_admin_diagnostics</c>.</summary>
    public IHonuaAdminOpsClient? AdminOpsClient { get; init; }

    /// <summary>Optional read-only Admin Observability client powering <c>honua_admin_diagnostics</c>.</summary>
    public IHonuaAdminObservabilityClient? AdminObservabilityClient { get; init; }
}

/// <summary>Configuration options for <see cref="HonuaAgentToolkit"/>.</summary>
public sealed class HonuaAgentToolkitOptions
{
    /// <summary>Safety policy enforced on tool advertisement, origin validation, arguments, and responses.</summary>
    public HonuaAgentSafetyPolicy Policy { get; set; } = new();

    /// <summary>Optional custom tool registry; defaults to <see cref="HonuaAgentToolRegistry.CreateDefault"/>.</summary>
    public HonuaAgentToolRegistry? Registry { get; set; }

    /// <summary>Optional target Honua origin validated before each tool call.</summary>
    public Uri? TargetOrigin { get; set; }
}

/// <summary>AOT-safe agent toolkit exposing <see cref="AIFunction"/> and MCP tools over Honua SDK clients.</summary>
public sealed class HonuaAgentToolkit
{
    private readonly HonuaAgentClients _clients;

    /// <summary>Initializes a new <see cref="HonuaAgentToolkit"/> with Honua clients and optional safety/registry options.</summary>
    public HonuaAgentToolkit(HonuaAgentClients clients, HonuaAgentToolkitOptions? options = null)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        var cfg = options ?? new HonuaAgentToolkitOptions();
        Policy = cfg.Policy ?? new HonuaAgentSafetyPolicy();
        Registry = cfg.Registry ?? HonuaAgentToolRegistry.CreateDefault();
        TargetOrigin = clients.TargetOrigin ?? cfg.TargetOrigin;
    }

    /// <summary>Active safety policy enforced on every tool call.</summary>
    public HonuaAgentSafetyPolicy Policy { get; }

    /// <summary>Active tool specification registry.</summary>
    public HonuaAgentToolRegistry Registry { get; }

    /// <summary>Optional target Honua origin validated before tool execution.</summary>
    public Uri? TargetOrigin { get; }

    /// <summary>Returns all registered tools permitted by <see cref="Policy"/>.</summary>
    public IReadOnlyList<HonuaToolSpec> ListTools() => Registry.ListTools(Policy);

    /// <summary>Returns AOT-safe <see cref="AIFunction"/> instances for every tool permitted by <see cref="Policy"/>.</summary>
    public IReadOnlyList<AIFunction> GetAIFunctions()
        => ListTools().Select(spec => (AIFunction)new HonuaAgentAIFunction(this, spec)).ToArray();

    /// <summary>Exports policy-permitted tools in Model Context Protocol (MCP) JSON format.</summary>
    public IReadOnlyList<JsonElement> ToMcpTools() => Registry.ToMcpTools(Policy);

    /// <summary>Exports policy-permitted tools in OpenAI function-calling JSON format.</summary>
    public IReadOnlyList<JsonElement> ToOpenAiTools() => Registry.ToOpenAiTools(Policy);

    /// <summary>Exports policy-permitted tools in Anthropic tool-use JSON format.</summary>
    public IReadOnlyList<JsonElement> ToAnthropicTools() => Registry.ToAnthropicTools(Policy);

    /// <summary>Executes a registered Honua tool under <see cref="Policy"/> and returns a deterministic <see cref="HonuaToolResult"/> envelope.</summary>
    public async Task<HonuaToolResult> InvokeAsync(
        string toolName,
        IReadOnlyDictionary<string, JsonElement>? arguments = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await ExecuteAuthorizedAsync(toolName, arguments, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HonuaException or TimeoutException or KeyNotFoundException
            or ArgumentException or InvalidOperationException or NotSupportedException or HttpRequestException)
        {
            return new HonuaToolResult
            {
                Tool = toolName,
                Ok = false,
                Error = HonuaToolErrorSerializer.Serialize(ex),
            };
        }
    }

    private async Task<HonuaToolResult> ExecuteAuthorizedAsync(
        string toolName,
        IReadOnlyDictionary<string, JsonElement>? arguments,
        CancellationToken cancellationToken)
    {
        var spec = Registry.Get(toolName);
        var targetOrigin = RequireTargetOrigin(toolName);
        await Policy.ValidateOriginAsync(targetOrigin, toolName, cancellationToken).ConfigureAwait(false);

        var boundedArgs = await Policy
            .AuthorizeAsync(spec, arguments ?? new Dictionary<string, JsonElement>(StringComparer.Ordinal), cancellationToken)
            .ConfigureAwait(false);
        var outcome = await HonuaToolDispatch
            .DispatchAsync(new DispatchContext(_clients, Policy.MaxFeatures), (toolName, boundedArgs), cancellationToken)
            .ConfigureAwait(false);

        var sanitized = HonuaAgentSafetyPolicy.SanitizeJsonElement(outcome.Data);
        var responseBytes = Policy.EnforceResponseBudget(toolName, sanitized);
        return new HonuaToolResult
        {
            Tool = toolName,
            Ok = true,
            Data = sanitized,
            Metadata = new HonuaToolResultMetadata
            {
                ResponseBytes = responseBytes,
                Truncated = outcome.Truncated ? true : null,
            },
        };
    }

    private Uri RequireTargetOrigin(string toolName)
        => TargetOrigin ?? throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
        {
            ViolationCode = HonuaSafetyViolationCode.OriginNotAllowed,
            ToolName = toolName,
            Message = "TargetOrigin is required by HonuaAgentSafetyPolicy before invoking tools.",
            Guidance = "Set TargetOrigin on HonuaAgentClients or HonuaAgentToolkitOptions (or register a single-origin Honua client in DI) and ensure AllowAutoRedirect = false.",
        });
}
