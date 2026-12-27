// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.AI.Safety;

namespace Honua.Sdk.AI.Internal;

internal sealed record HonuaToolClient(
    string Name,
    Func<HonuaAgentClients, object?> Read,
    Func<HonuaAgentClientOrigins, Uri?> ReadOrigin);

internal static class HonuaToolClients
{
    private static readonly HonuaToolClient SourceFactory =
        new(nameof(HonuaAgentClients.SourceFactory), static clients => clients.SourceFactory, static origins => origins.SourceFactory);

    private static readonly HonuaToolClient FeatureQuery =
        new(nameof(HonuaAgentClients.FeatureQueryClient), static clients => clients.FeatureQueryClient, static origins => origins.FeatureQuery);

    private static readonly HonuaToolClient FeatureDescriptor =
        new(nameof(HonuaAgentClients.FeatureDescriptorClient), static clients => clients.FeatureDescriptorClient, static origins => origins.FeatureDescriptor);

    private static readonly HonuaToolClient FeatureServer =
        new(nameof(HonuaAgentClients.FeatureServerClient), static clients => clients.FeatureServerClient, static origins => origins.FeatureServer);

    private static readonly HonuaToolClient Scenes =
        new(nameof(HonuaAgentClients.SceneClient), static clients => clients.SceneClient, static origins => origins.Scenes);

    private static readonly HonuaToolClient Portal =
        new(nameof(HonuaAgentClients.PortalClient), static clients => clients.PortalClient, static origins => origins.Portal);

    private static readonly HonuaToolClient Catalog =
        new(nameof(HonuaAgentClients.CatalogClient), static clients => clients.CatalogClient, static origins => origins.Catalog);

    private static readonly HonuaToolClient Processes =
        new(nameof(HonuaAgentClients.ProcessesClient), static clients => clients.ProcessesClient, static origins => origins.Processes);

    private static readonly HonuaToolClient AdminOps =
        new(nameof(HonuaAgentClients.AdminOpsClient), static clients => clients.AdminOpsClient, static origins => origins.Admin);

    private static readonly HonuaToolClient AdminObservability =
        new(nameof(HonuaAgentClients.AdminObservabilityClient), static clients => clients.AdminObservabilityClient, static origins => origins.Admin);

    // The first configured client of a tool serves its calls.
    private static readonly Dictionary<string, HonuaToolClient[]> ByTool = new(StringComparer.Ordinal)
    {
        ["honua_query_features"] = [SourceFactory, FeatureQuery, FeatureServer],
        ["honua_describe_layer"] = [SourceFactory, FeatureDescriptor, FeatureServer],
        ["honua_list_services"] = [FeatureServer, Catalog],
        ["honua_list_layers"] = [FeatureServer],
        ["honua_layer_count"] = [FeatureServer],
        ["honua_layer_statistics"] = [FeatureServer],
        ["honua_list_scenes"] = [Scenes],
        ["honua_resolve_scene"] = [Scenes],
        ["honua_portal_search"] = [Portal, Catalog],
        ["honua_gp_list_processes"] = [Processes],
        ["honua_gp_execute"] = [Processes],
        ["honua_gp_get_job"] = [Processes],
        ["honua_admin_diagnostics"] = [AdminOps, AdminObservability],
    };

    internal static IReadOnlyList<string> NamesFor(string toolName)
        => ByTool.TryGetValue(toolName, out var clients) ? clients.Select(static client => client.Name).ToArray() : [];

    internal static bool AnyConfigured(HonuaAgentClients clients)
        => ByTool.Values.Any(candidates => candidates.Any(client => client.Read(clients) is not null));

    internal static Uri RequireOrigin(HonuaAgentClients clients, string toolName)
    {
        if (!ByTool.TryGetValue(toolName, out var candidates))
        {
            throw new NotSupportedException($"HonuaAgentToolkit cannot run '{toolName}'. Only the built-in tool names have an implementation.");
        }

        var client = candidates.FirstOrDefault(candidate => candidate.Read(clients) is not null)
            ?? throw new InvalidOperationException(
                $"'{toolName}' needs {string.Join(" or ", NamesFor(toolName))} on HonuaAgentClients, and none is configured.");

        return client.ReadOrigin(clients.Origins) ?? clients.TargetOrigin ?? throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
        {
            ViolationCode = HonuaSafetyViolationCode.OriginNotAllowed,
            ToolName = toolName,
            Message = $"The origin of the client behind '{toolName}' is unknown, so HonuaAgentSafetyPolicy cannot validate it.",
            Guidance = "Register the client with its AddHonua* method, or set TargetOrigin to the origin a hand-built client connects to.",
        });
    }

    // The layer tools take a service and a layer index, which these protocols cannot address.
    internal static bool CanAddressLayers(string? providerName)
        => string.IsNullOrWhiteSpace(providerName)
            || !(FeatureProtocolIds.Matches(providerName, FeatureProtocolIds.OgcFeatures)
                || FeatureProtocolIds.Matches(providerName, FeatureProtocolIds.Wfs));
}
