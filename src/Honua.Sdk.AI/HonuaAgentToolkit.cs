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
    /// <summary>Origin that hand-built clients connect to; clients registered with an <c>AddHonua*</c> method use their own origin instead.</summary>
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

    internal HonuaAgentClientOrigins Origins { get; init; } = new();
}

/// <summary>Configuration options for <see cref="HonuaAgentToolkit"/>.</summary>
public sealed class HonuaAgentToolkitOptions
{
    /// <summary>Safety policy enforced on tool advertisement, origin validation, arguments, and responses.</summary>
    public HonuaAgentSafetyPolicy Policy { get; set; } = new();

    /// <summary>Optional custom tool registry; defaults to <see cref="HonuaAgentToolRegistry.CreateDefault"/>.</summary>
    public HonuaAgentToolRegistry? Registry { get; set; }

    /// <summary>Origin that clients without a registered origin connect to; it never replaces the origin of a registered client.</summary>
    public Uri? TargetOrigin { get; set; }
}

/// <summary>AOT-safe agent toolkit exposing <see cref="AIFunction"/> and MCP tools over Honua SDK clients.</summary>
public sealed class HonuaAgentToolkit
{
    private readonly HonuaAgentClients _clients;

    /// <summary>Initializes a new <see cref="HonuaAgentToolkit"/> with Honua clients and optional safety/registry options.</summary>
    public HonuaAgentToolkit(HonuaAgentClients clients, HonuaAgentToolkitOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(clients);
        var cfg = options ?? new HonuaAgentToolkitOptions();
        _clients = clients with
        {
            TargetOrigin = clients.TargetOrigin ?? cfg.TargetOrigin,
            FeatureQueryClient = HonuaToolClients.CanAddressLayers(clients.FeatureQueryClient?.ProviderName) ? clients.FeatureQueryClient : null,
            FeatureDescriptorClient = HonuaToolClients.CanAddressLayers(clients.FeatureDescriptorClient?.ProviderName) ? clients.FeatureDescriptorClient : null,
        };
        Policy = cfg.Policy ?? new HonuaAgentSafetyPolicy();
        Registry = cfg.Registry ?? HonuaAgentToolRegistry.CreateDefault();
    }

    /// <summary>Active safety policy enforced on every tool call.</summary>
    public HonuaAgentSafetyPolicy Policy { get; }

    /// <summary>Active tool specification registry.</summary>
    public HonuaAgentToolRegistry Registry { get; }

    /// <summary>Declared origin of the clients that have no registered origin of their own.</summary>
    public Uri? TargetOrigin => _clients.TargetOrigin;

    /// <summary>Returns the registered tools that <see cref="Policy"/> permits and a configured client can serve, and says why each other tool is left out.</summary>
    public HonuaToolCollection ListTools()
    {
        var available = new List<HonuaToolSpec>();
        var omitted = new List<HonuaOmittedTool>();
        foreach (var spec in Registry.ListTools())
        {
            if (FindOmissionReason(spec) is { } reason)
            {
                omitted.Add(new HonuaOmittedTool { Name = spec.Name, Reason = reason });
            }
            else
            {
                available.Add(spec);
            }
        }

        return new HonuaToolCollection(available, omitted, available.Count == 0 ? DescribeEmptyList(omitted) : null);
    }

    /// <summary>Returns AOT-safe <see cref="AIFunction"/> instances for every tool in <see cref="ListTools"/>.</summary>
    public IReadOnlyList<AIFunction> GetAIFunctions()
        => ListTools().Select(spec => (AIFunction)new HonuaAgentAIFunction(this, spec)).ToArray();

    /// <summary>Returns the toolkit's functions followed by each bridged function whose name is not taken yet, so every name occurs once.</summary>
    public IReadOnlyList<AIFunction> GetAIFunctions(IEnumerable<AIFunction> bridgedFunctions)
    {
        ArgumentNullException.ThrowIfNull(bridgedFunctions);
        return GetAIFunctions().Concat(bridgedFunctions).DistinctBy(static function => function.Name, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Exports the tools in <see cref="ListTools"/> in Model Context Protocol (MCP) JSON format.</summary>
    public IReadOnlyList<JsonElement> ToMcpTools() => ListTools().Select(static spec => spec.ToMcpTool()).ToArray();

    /// <summary>Exports the tools in <see cref="ListTools"/> in OpenAI function-calling JSON format.</summary>
    public IReadOnlyList<JsonElement> ToOpenAiTools() => ListTools().Select(static spec => spec.ToOpenAiTool()).ToArray();

    /// <summary>Exports the tools in <see cref="ListTools"/> in Anthropic tool-use JSON format.</summary>
    public IReadOnlyList<JsonElement> ToAnthropicTools() => ListTools().Select(static spec => spec.ToAnthropicTool()).ToArray();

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
            or ArgumentException or ArithmeticException or InvalidOperationException or NotSupportedException or HttpRequestException)
        {
            return new HonuaToolResult
            {
                Tool = toolName,
                Ok = false,
                Error = HonuaToolErrorSerializer.Serialize(ex),
            };
        }
    }

    private string? FindOmissionReason(HonuaToolSpec spec)
    {
        if (!Policy.IsToolPermitted(spec))
        {
            return "HonuaAgentSafetyPolicy does not permit this tool.";
        }

        try
        {
            Policy.ValidateOrigin(HonuaToolClients.RequireOrigin(_clients, spec.Name), spec.Name);
            return null;
        }
        catch (Exception ex) when (ex is HonuaAgentSafetyViolation or InvalidOperationException or NotSupportedException)
        {
            return HonuaToolErrorSerializer.Serialize(ex).Message;
        }
    }

    private string DescribeEmptyList(List<HonuaOmittedTool> omitted)
        => HonuaToolClients.AnyConfigured(_clients)
            ? string.Join(' ', omitted.Select(static tool => tool.Reason).Distinct(StringComparer.Ordinal).DefaultIfEmpty("No tool is registered."))
            : "No Honua client is configured, so no tool can run. Register one with an AddHonua* method, or set one on HonuaAgentClients.";

    private async Task<HonuaToolResult> ExecuteAuthorizedAsync(
        string toolName,
        IReadOnlyDictionary<string, JsonElement>? arguments,
        CancellationToken cancellationToken)
    {
        var spec = Registry.Get(toolName);
        var origin = HonuaToolClients.RequireOrigin(_clients, toolName);
        await Policy.ValidateOriginAsync(origin, toolName, cancellationToken).ConfigureAwait(false);

        var requested = arguments ?? new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        Policy.RequirePermitted(spec);
        HonuaToolArgumentValidator.Require(toolName, spec.InputSchema, requested);
        var boundedArgs = await Policy.AuthorizeAsync(spec, requested, cancellationToken).ConfigureAwait(false);
        var outcome = await HonuaToolDispatch
            .DispatchAsync(new DispatchContext(_clients, Policy.MaxFeatures), (toolName, boundedArgs), cancellationToken)
            .ConfigureAwait(false);

        var isTruncated = outcome.Truncated || Policy.FindLoweredLimit(spec, requested) is not null;
        var data = Policy.ReplaceOversizedAnswer(spec, outcome.Data) ?? outcome.Data;
        return new HonuaToolResult
        {
            Tool = toolName,
            Ok = true,
            Data = data,
            Metadata = new HonuaToolResultMetadata
            {
                ResponseBytes = HonuaJsonSanitizer.MeasureJsonBytes(data),
                Truncated = isTruncated ? true : null,
                AppliedLimit = isTruncated ? outcome.AppliedLimit : null,
                AppliedLimits = outcome.AppliedLimits,
            },
        };
    }
}
