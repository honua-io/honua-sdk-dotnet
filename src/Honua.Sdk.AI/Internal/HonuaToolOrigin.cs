// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.AI.Safety;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaToolOrigin
{
    internal static Uri Require(HonuaAgentClients clients, string toolName)
    {
        var origins = clients.Origins;
        var clientOrigin = toolName switch
        {
            "honua_query_features" => clients switch
            {
                { SourceFactory: not null } => origins.SourceFactory,
                { FeatureQueryClient: not null } => origins.FeatureQuery,
                _ => origins.FeatureServer,
            },
            "honua_describe_layer" => clients switch
            {
                { SourceFactory: not null } => origins.SourceFactory,
                { FeatureDescriptorClient: not null } => origins.FeatureDescriptor,
                _ => origins.FeatureServer,
            },
            "honua_list_scenes" or "honua_resolve_scene" => origins.Scenes,
            "honua_portal_search" => clients is { PortalClient: null, CatalogClient: not null } ? origins.Catalog : origins.Portal,
            "honua_gp_list_processes" or "honua_gp_execute" => origins.Processes,
            "honua_admin_diagnostics" => origins.Admin,
            _ => null,
        };

        return clientOrigin ?? clients.TargetOrigin ?? throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
        {
            ViolationCode = HonuaSafetyViolationCode.OriginNotAllowed,
            ToolName = toolName,
            Message = $"The origin of the client behind '{toolName}' is unknown, so HonuaAgentSafetyPolicy cannot validate it.",
            Guidance = "Register the client with its AddHonua* method, or set TargetOrigin to the origin a hand-built client connects to.",
        });
    }
}
