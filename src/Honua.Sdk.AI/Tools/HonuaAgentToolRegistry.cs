// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.AI.Models;
using Honua.Sdk.AI.Safety;

namespace Honua.Sdk.AI.Tools;

/// <summary>Ordered registry of canonical Honua agent tool definitions with MCP, OpenAI, and Anthropic exporters.</summary>
public sealed class HonuaAgentToolRegistry
{
    private readonly Dictionary<string, HonuaToolSpec> _specs = new(StringComparer.Ordinal);
    private readonly List<string> _order = [];

    /// <summary>Initializes an empty <see cref="HonuaAgentToolRegistry"/>.</summary>
    public HonuaAgentToolRegistry()
    {
    }

    /// <summary>Initializes a <see cref="HonuaAgentToolRegistry"/> populated with the given tool specifications.</summary>
    public HonuaAgentToolRegistry(IEnumerable<HonuaToolSpec> specs)
    {
        ArgumentNullException.ThrowIfNull(specs);
        RegisterRange(specs);
    }

    /// <summary>Creates a registry populated with the built-in Honua agent tools.</summary>
    public static HonuaAgentToolRegistry CreateDefault() =>
        new(CreateBuiltInSpecs().Select(static spec => spec with { RequiredClients = HonuaToolClients.NamesFor(spec.Name) }));

    /// <summary>Registers or replaces a tool specification by name.</summary>
    public void Register(HonuaToolSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Name);
        if (!_specs.ContainsKey(spec.Name))
        {
            _order.Add(spec.Name);
        }

        _specs[spec.Name] = spec;
    }

    /// <summary>Registers every tool specification in the sequence.</summary>
    public void RegisterRange(IEnumerable<HonuaToolSpec> specs)
    {
        ArgumentNullException.ThrowIfNull(specs);
        foreach (var spec in specs)
        {
            Register(spec);
        }
    }

    /// <summary>Returns whether a tool with the specified canonical name is registered.</summary>
    public bool Contains(string name) => _specs.ContainsKey(name);

    /// <summary>Returns the registered <see cref="HonuaToolSpec"/> for the specified name or throws <see cref="KeyNotFoundException"/>.</summary>
    public HonuaToolSpec Get(string name)
        => _specs.TryGetValue(name, out var spec)
            ? spec
            : throw new KeyNotFoundException($"Unknown tool: {name}");

    /// <summary>Returns all registered tools permitted by the supplied policy (or all tools when omitted).</summary>
    public IReadOnlyList<HonuaToolSpec> ListTools(HonuaAgentSafetyPolicy? policy = null)
        => _order
            .Select(name => _specs[name])
            .Where(spec => policy is null || policy.IsToolPermitted(spec))
            .ToArray();

    /// <summary>Exports policy-permitted tools in Model Context Protocol (MCP) JSON format.</summary>
    public IReadOnlyList<JsonElement> ToMcpTools(HonuaAgentSafetyPolicy? policy = null)
        => ListTools(policy).Select(static s => s.ToMcpTool()).ToArray();

    /// <summary>Exports policy-permitted tools in OpenAI function-calling JSON format.</summary>
    public IReadOnlyList<JsonElement> ToOpenAiTools(HonuaAgentSafetyPolicy? policy = null)
        => ListTools(policy).Select(static s => s.ToOpenAiTool()).ToArray();

    /// <summary>Exports policy-permitted tools in Anthropic tool-use JSON format.</summary>
    public IReadOnlyList<JsonElement> ToAnthropicTools(HonuaAgentSafetyPolicy? policy = null)
        => ListTools(policy).Select(static s => s.ToAnthropicTool()).ToArray();

    private static HonuaToolSpec[] CreateBuiltInSpecs()
    {
        var parity = HonuaParityToolSpecs.CreateAll();
        return
        [
            CreateQueryFeaturesSpec(),
            CreateDescribeLayerSpec(),
            parity[0],
            parity[1],
            parity[2],
            parity[3],
            CreateListScenesSpec(),
            CreateResolveSceneSpec(),
            CreatePortalSearchSpec(),
            CreateListProcessesSpec(),
            CreateExecuteProcessSpec(),
            parity[4],
            CreateAdminDiagnosticsSpec(),
        ];
    }

    private static HonuaToolSpec CreateQueryFeaturesSpec() => new()
    {
        Name = "honua_query_features",
        Title = "Query features",
        Description = "Query features from a Honua feature layer with SQL WHERE filtering and bounded limits.",
        Effect = HonuaToolEffect.Read,
        Tags = ["data", "features"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["service_id", "layer_id"],
          "properties": {
            "service_id": { "type": "string", "description": "Feature service identifier." },
            "layer_id": { "type": "integer", "minimum": 0, "maximum": 2147483647, "description": "Zero-based numeric layer index within the service." },
            "where": { "type": "string", "description": "SQL WHERE predicate (defaults to '1=1')." },
            "fields": { "type": "array", "items": { "type": "string" }, "description": "Field names to return (defaults to ['*'])." },
            "include_geometry": { "type": "boolean", "description": "Include feature geometries in the response (defaults to false)." },
            "limit": { "type": "integer", "minimum": 1, "description": "Maximum features to return (defaults to policy MaxFeatures; pass an explicit limit for smaller pages)." },
            "offset": { "type": "integer", "minimum": 0, "maximum": 2147483647, "description": "Zero-based record offset for pagination." },
            "output_crs": { "type": "string", "description": "Optional output coordinate reference system (for example 'EPSG:4326', or the WKID as text: '4326')." }
          }
        }
        """),
    };

    private static HonuaToolSpec CreateDescribeLayerSpec() => new()
    {
        Name = "honua_describe_layer",
        Title = "Describe layer",
        Description = "Inspect a FeatureServer layer's metadata, fields, geometry type, spatial reference, and capabilities.",
        Effect = HonuaToolEffect.Read,
        Tags = ["data", "geoservices", "metadata"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["service_id", "layer_id"],
          "properties": {
            "service_id": { "type": "string", "description": "FeatureServer service identifier." },
            "layer_id": { "type": "integer", "minimum": 0, "maximum": 2147483647, "description": "Zero-based numeric layer index within the service." }
          }
        }
        """),
    };

    private static HonuaToolSpec CreateListScenesSpec() => new()
    {
        Name = "honua_list_scenes",
        Title = "List 3D scenes",
        Description = "List published 3D scenes and advertised capabilities from the Honua scene catalog.",
        Effect = HonuaToolEffect.Read,
        Tags = ["scenes", "3d"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "capabilities": { "type": "array", "items": { "type": "string" }, "description": "Optional capability filter such as ['3d-tiles', 'terrain']." }
          }
        }
        """),
    };

    private static HonuaToolSpec CreateResolveSceneSpec() => new()
    {
        Name = "honua_resolve_scene",
        Title = "Resolve 3D scene",
        Description = "Resolve render-ready 3D tileset and terrain endpoints for a Honua scene.",
        Effect = HonuaToolEffect.Read,
        Tags = ["scenes", "3d"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["scene_id"],
          "properties": {
            "scene_id": { "type": "string", "description": "Scene identifier to resolve." },
            "required_capabilities": { "type": "array", "items": { "type": "string" }, "description": "Capabilities the resolved scene must advertise." },
            "include_terrain": { "type": "boolean", "description": "Include terrain endpoint metadata when available (defaults to true)." }
          }
        }
        """),
    };

    private static HonuaToolSpec CreatePortalSearchSpec() => new()
    {
        Name = "honua_portal_search",
        Title = "Search sharing catalog",
        Description = "Search the Honua catalog (/sharing/rest or native catalog discovery) using a query string and bounded pagination.",
        Effect = HonuaToolEffect.Read,
        Tags = ["catalog", "sharing"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["query"],
          "properties": {
            "query": { "type": "string", "description": "Search query expression." },
            "start": { "type": "integer", "minimum": 1, "maximum": 2147483647, "description": "1-based start index for pagination." },
            "num": { "type": "integer", "minimum": 1, "description": "Maximum results per page; capped by policy MaxFeatures." }
          }
        }
        """),
    };

    private static HonuaToolSpec CreateListProcessesSpec() => new()
    {
        Name = "honua_gp_list_processes",
        Title = "List geoprocessing processes",
        Description = "List available server-side OGC API Processes geoprocessing tools.",
        Effect = HonuaToolEffect.Read,
        Tags = ["geoprocessing", "ogc"],
        InputSchema = ParseSchema("""{"type":"object","additionalProperties":false,"properties":{}}"""),
    };

    private static HonuaToolSpec CreateExecuteProcessSpec() => new()
    {
        Name = "honua_gp_execute",
        Title = "Execute geoprocessing process",
        Description = "Submit a server-side OGC API Processes job, wait for completion, and return outputs. Requires AllowMutations = true.",
        Effect = HonuaToolEffect.Job,
        IsMutating = true,
        Tags = ["geoprocessing", "ogc"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["process_id", "inputs"],
          "properties": {
            "process_id": { "type": "string", "description": "Namespaced server process identifier (for example 'geometry.buffer')." },
            "inputs": { "type": "object", "additionalProperties": true, "description": "Process input arguments matching the process description." },
            "timeout_seconds": { "type": "number", "minimum": 0.1, "maximum": 86400, "description": "Maximum seconds to wait for job completion (defaults to 120)." },
            "confirmation_token": { "type": "string", "description": "Token that the host issued for this one call, when its confirmation asks for one." }
          }
        }
        """),
    };

    private static HonuaToolSpec CreateAdminDiagnosticsSpec() => new()
    {
        Name = "honua_admin_diagnostics",
        Title = "Read-only admin diagnostics",
        Description = "Inspect read-only Honua Server operational status, health posture, active findings, and recent errors.",
        Effect = HonuaToolEffect.Read,
        Tags = ["admin", "diagnostics", "ops"],
        InputSchema = ParseSchema("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "limit": { "type": "integer", "minimum": 1, "description": "Maximum recent errors to include (defaults to 25; capped by policy MaxFeatures). Findings are capped separately by policy MaxFeatures; check metadata.appliedLimits for which list(s) were truncated." }
          }
        }
        """),
    };

    private static JsonElement ParseSchema(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }
}
