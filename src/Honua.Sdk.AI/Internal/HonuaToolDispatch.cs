// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Portal.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.AI.Internal;

internal readonly record struct DispatchOutcome
{
    public required JsonElement Data { get; init; }

    public bool Truncated { get; init; }

    public int? AppliedLimit { get; init; }

    public IReadOnlyDictionary<string, int>? AppliedLimits { get; init; }
}

internal sealed record DispatchContext(HonuaAgentClients Clients, int MaxFeatures);

internal static class HonuaToolDispatch
{
    private const int DefaultErrorCount = 25;
    private const double DefaultGpTimeoutSeconds = 120.0;
    private const double MaxGpTimeoutSeconds = 86400.0;

    internal static Task<DispatchOutcome> DispatchAsync(
        DispatchContext ctx,
        (string ToolName, IReadOnlyDictionary<string, JsonElement> Arguments) call,
        CancellationToken cancellationToken) => call.ToolName switch
        {
            "honua_query_features" => QueryFeaturesAsync(ctx, call.Arguments, cancellationToken),
            "honua_describe_layer" => DescribeLayerAsync(ctx, call.Arguments, cancellationToken),
            "honua_list_services" => HonuaParityToolDispatch.ListServicesAsync(ctx, call.Arguments, cancellationToken),
            "honua_list_layers" => HonuaParityToolDispatch.ListLayersAsync(ctx, call.Arguments, cancellationToken),
            "honua_layer_count" => HonuaParityToolDispatch.LayerCountAsync(ctx, call.Arguments, cancellationToken),
            "honua_layer_statistics" => HonuaParityToolDispatch.LayerStatisticsAsync(ctx, call.Arguments, cancellationToken),
            "honua_list_scenes" => ListScenesAsync(ctx, call.Arguments, cancellationToken),
            "honua_resolve_scene" => ResolveSceneAsync(ctx, call.Arguments, cancellationToken),
            "honua_portal_search" => PortalSearchAsync(ctx, call.Arguments, cancellationToken),
            "honua_gp_list_processes" => ListProcessesAsync(ctx, cancellationToken),
            "honua_gp_execute" => ExecuteProcessAsync(ctx, call.Arguments, cancellationToken),
            "honua_gp_get_job" => HonuaParityToolDispatch.GetJobAsync(ctx, call.Arguments, cancellationToken),
            "honua_admin_diagnostics" => AdminDiagnosticsAsync(ctx, call.Arguments, cancellationToken),
            _ => throw new KeyNotFoundException($"Unknown tool: {call.ToolName}"),
        };

    private static async Task<DispatchOutcome> QueryFeaturesAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var serviceId = HonuaToolArgParser.RequireString(args, "service_id");
        var layerId = HonuaToolArgParser.RequireNonNegativeInt(args, "layer_id");
        var input = new NativeToolInput(args, ctx.MaxFeatures);
        if (ctx.Clients.SourceFactory is { } sourceFactory)
        {
            return await HonuaNativeToolDispatch.QueryViaSourceAsync(
                sourceFactory.Layer(serviceId, layerId), input, cancellationToken).ConfigureAwait(false);
        }

        if (ctx.Clients.FeatureQueryClient is { } queryClient)
        {
            return await HonuaNativeToolDispatch.QueryViaClientAsync(
                queryClient, input, cancellationToken).ConfigureAwait(false);
        }

        return await QueryViaFeatureServerAsync(ctx, new(serviceId, layerId, args), cancellationToken).ConfigureAwait(false);
    }

    private readonly record struct LayerToolArgs(string ServiceId, int LayerId, IReadOnlyDictionary<string, JsonElement> Arguments);

    private static async Task<DispatchOutcome> QueryViaFeatureServerAsync(
        DispatchContext ctx,
        LayerToolArgs layerArgs,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.FeatureServerClient
            ?? throw new InvalidOperationException("No feature query client is configured on HonuaAgentClients.");
        var limit = HonuaNativeToolDispatch.ReadQueryLimit(layerArgs.Arguments, ctx.MaxFeatures);
        var response = await client.QueryAsync(
            layerArgs.ServiceId,
            layerArgs.LayerId,
            BuildQueryParams(layerArgs.Arguments, limit.Applied),
            cancellationToken).ConfigureAwait(false);
        return HonuaNativeToolDispatch.BuildFeatureOutcome(
            new QueryFeaturesPayload
            {
                ObjectIdFieldName = response.ObjectIdFieldName,
                ExceededTransferLimit = response.ExceededTransferLimit,
                Features = (response.Features ?? [])
                    .Select(static f => new FeatureItemPayload { Attributes = f.Attributes, Geometry = f.Geometry })
                    .ToArray(),
            },
            limit,
            HonuaToolArgParser.OptionalNonNegativeInt(layerArgs.Arguments, "offset") ?? 0);
    }

    private static FeatureServerQueryParams BuildQueryParams(IReadOnlyDictionary<string, JsonElement> args, int limit)
    {
        var fields = HonuaToolArgParser.OptionalStringList(args, "fields");
        var outputCrs = HonuaToolArgParser.OptionalOutputCrs(args);
        if (outputCrs is { EpsgOrEsriCode: null } or { VcsWkid: not null })
        {
            throw new ArgumentException(
                $"FeatureServer fallback does not support output_crs '{outputCrs.CrsText}'; supply an EPSG WKID (for example 'EPSG:4326' or '4326').");
        }

        return new FeatureServerQueryParams
        {
            Where = HonuaToolArgParser.OptionalString(args, "where") ?? "1=1",
            OutFields = fields is { Count: > 0 } ? string.Join(",", fields) : "*",
            ReturnGeometry = HonuaToolArgParser.OptionalBool(args, "include_geometry") ?? false,
            ResultRecordCount = limit,
            ResultOffset = HonuaToolArgParser.OptionalNonNegativeInt(args, "offset"),
            OutSR = outputCrs?.EpsgOrEsriCode,
        };
    }

    private static async Task<DispatchOutcome> DescribeLayerAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var serviceId = HonuaToolArgParser.RequireString(args, "service_id");
        var layerId = HonuaToolArgParser.RequireNonNegativeInt(args, "layer_id");
        if (ctx.Clients.SourceFactory is { } sourceFactory)
        {
            var descriptor = await sourceFactory.Layer(serviceId, layerId).GetDescriptorAsync(cancellationToken).ConfigureAwait(false);
            return HonuaNativeToolDispatch.DescribeViaDescriptor(descriptor, layerId);
        }

        if (ctx.Clients.FeatureDescriptorClient is { } descriptorClient)
        {
            var descriptor = await descriptorClient.GetDescriptorAsync(
                BuildLayerDescriptor(serviceId, layerId),
                cancellationToken).ConfigureAwait(false);
            return HonuaNativeToolDispatch.DescribeViaDescriptor(descriptor, layerId);
        }

        return await DescribeViaFeatureServerAsync(ctx, new(serviceId, layerId, args), cancellationToken).ConfigureAwait(false);
    }

    private static SourceDescriptor BuildLayerDescriptor(string serviceId, int layerId) => new()
    {
        Id = $"{serviceId}/{layerId}",
        Protocol = FeatureProtocolIds.Grpc,
        Locator = new SourceLocator { ServiceId = serviceId, LayerId = layerId },
    };

    private static async Task<DispatchOutcome> DescribeViaFeatureServerAsync(
        DispatchContext ctx,
        LayerToolArgs layerArgs,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.FeatureServerClient
            ?? throw new InvalidOperationException("No feature descriptor client is configured on HonuaAgentClients.");
        var info = await client.GetLayerInfoAsync(layerArgs.ServiceId, layerArgs.LayerId, cancellationToken).ConfigureAwait(false);
        var payload = new LayerInfoPayload
        {
            Id = info.Id,
            Name = info.Name,
            Description = info.Description,
            GeometryType = info.GeometryType,
            ObjectIdField = info.ObjectIdField,
            MaxRecordCount = info.MaxRecordCount > 0 ? info.MaxRecordCount : null,
            SpatialReference = LabelOf(info.SpatialReference ?? info.Extent?.SpatialReference),
            Capabilities = info.Capabilities,
            Fields = (info.Fields ?? []).Select(static f => new LayerFieldPayload
            {
                Name = f.Name,
                Type = f.Type,
                Alias = f.Alias,
                Nullable = f.Nullable,
            }).ToArray(),
        };
        return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.LayerInfoPayload) };
    }

    private static string? LabelOf(FeatureServerSpatialReference? reference)
        => reference is { Wkid: > 0 } or { LatestWkid: > 0 }
            ? HonuaSpatialReference.LabelFor(reference.Wkid, reference.LatestWkid)
            : reference?.LatestWkt ?? reference?.Wkt;

    private static async Task<DispatchOutcome> ListScenesAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.SceneClient
            ?? throw new InvalidOperationException("SceneClient is not configured on HonuaAgentClients.");
        var scenes = await client.ListScenesAsync(
            new HonuaSceneListRequest { Capabilities = HonuaToolArgParser.OptionalStringList(args, "capabilities") },
            cancellationToken).ConfigureAwait(false);

        var payload = new SceneListPayload
        {
            Scenes = scenes.Select(static s => new SceneSummaryPayload
            {
                Id = s.Id,
                Name = s.Name,
                Description = s.Description,
                Capabilities = s.Capabilities,
                Attribution = s.Attribution,
                UpdatedAt = s.UpdatedAt,
            }).ToArray(),
        };
        return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.SceneListPayload) };
    }

    private static async Task<DispatchOutcome> ResolveSceneAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.SceneClient
            ?? throw new InvalidOperationException("SceneClient is not configured on HonuaAgentClients.");
        var resolution = await client.ResolveSceneAsync(
            HonuaToolArgParser.RequireString(args, "scene_id"),
            new HonuaSceneResolveRequest
            {
                RequiredCapabilities = HonuaToolArgParser.OptionalStringList(args, "required_capabilities"),
                IncludeTerrain = HonuaToolArgParser.OptionalBool(args, "include_terrain") ?? true,
            },
            cancellationToken).ConfigureAwait(false);

        var payload = new SceneResolutionPayload
        {
            SceneId = resolution.SceneId,
            TilesetUrl = HonuaJsonSanitizer.ScrubStringValue(resolution.TilesetUrl?.AbsoluteUri),
            TerrainUrl = HonuaJsonSanitizer.ScrubStringValue(resolution.TerrainUrl?.AbsoluteUri),
            Capabilities = resolution.Capabilities,
            Endpoints = resolution.Endpoints.Select(static ep => new SceneEndpointPayload
            {
                Kind = ep.Kind,
                Format = ep.Format,
                Url = HonuaJsonSanitizer.ScrubStringValue(ep.Url?.AbsoluteUri),
                MediaType = ep.MediaType,
                RequiresAuthentication = ep.RequiresAuthentication,
            }).ToArray(),
        };
        return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.SceneResolutionPayload) };
    }

    private static async Task<DispatchOutcome> PortalSearchAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        if (ctx.Clients.PortalClient is null && ctx.Clients.CatalogClient is { } catalogClient)
        {
            return await HonuaNativeToolDispatch.SearchViaCatalogAsync(
                catalogClient, new NativeToolInput(args, ctx.MaxFeatures), cancellationToken).ConfigureAwait(false);
        }

        var client = ctx.Clients.PortalClient
            ?? throw new InvalidOperationException("PortalClient or CatalogClient is not configured on HonuaAgentClients.");
        var start = HonuaToolArgParser.OptionalPositiveInt(args, "start", 1);
        var limit = HonuaNativeToolDispatch.ReadSearchLimit(args, ctx.MaxFeatures);
        var page = await client.SearchAsync(
            new PortalSearchRequest { Query = HonuaToolArgParser.RequireString(args, "query"), Start = start, Num = limit.Applied },
            cancellationToken).ConfigureAwait(false);

        var bounded = page.Results.Take(limit.Applied).Select(static item => new PortalSearchEntryPayload
        {
            Id = item.Id,
            Title = item.Title,
            Type = item.Type,
            Owner = item.Owner,
            Access = item.Access,
            Url = HonuaJsonSanitizer.ScrubStringValue(item.Url),
            Snippet = item.Snippet,
            Tags = item.Tags,
        }).ToArray();

        var payload = new PortalSearchPayload
        {
            Query = page.Query,
            Total = page.Total,
            Start = page.Start,
            Num = bounded.Length,
            NextStart = page.NextStart,
            Results = bounded,
        };
        return new DispatchOutcome
        {
            Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.PortalSearchPayload),
            Truncated = page.NextStart > 0 ? limit.ShortensWhenMoreExist(page.Results.Count) : limit.ShortensReceived(page.Results.Count),
            AppliedLimit = limit.Applied,
        };
    }

    private static async Task<DispatchOutcome> ListProcessesAsync(
        DispatchContext ctx,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.ProcessesClient
            ?? throw new InvalidOperationException("ProcessesClient is not configured on HonuaAgentClients.");
        var list = await client.ListProcessesAsync(cancellationToken).ConfigureAwait(false);
        var payload = new ProcessListPayload
        {
            Processes = list.Processes.Select(static p => new ProcessSummaryPayload
            {
                Id = p.Id,
                Title = p.Title,
                Description = p.Description,
                Version = p.Version,
            }).ToArray(),
        };
        return new DispatchOutcome
        {
            Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.ProcessListPayload),
            Truncated = list.Links.Any(static link => string.Equals(link.Rel, "next", StringComparison.OrdinalIgnoreCase)),
        };
    }

    private static async Task<DispatchOutcome> ExecuteProcessAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.ProcessesClient
            ?? throw new InvalidOperationException("ProcessesClient is not configured on HonuaAgentClients.");
        var processId = HonuaToolArgParser.RequireString(args, "process_id");
        var inputs = HonuaToolArgParser.RequireObjectMap(args, "inputs");
        var timeoutSeconds = HonuaToolArgParser.OptionalPositiveDouble(args, "timeout_seconds", DefaultGpTimeoutSeconds);
        if (timeoutSeconds > MaxGpTimeoutSeconds)
        {
            throw new ArgumentException($"Argument 'timeout_seconds' must be at most {MaxGpTimeoutSeconds}.");
        }

        var result = await client
            .ExecuteSyncAsync(processId, inputs, TimeSpan.FromSeconds(timeoutSeconds), null, cancellationToken)
            .ConfigureAwait(false);

        var payload = new ProcessExecutePayload
        {
            ProcessId = result.Job?.ProcessId ?? processId,
            JobId = result.Job?.JobId,
            Status = result.Job?.Status ?? "successful",
            MediaType = result.MediaType,
            Outputs = result.Document?.Outputs,
            RawContentBytes = result.RawContent.IsEmpty ? null : result.RawContent.Length,
        };
        return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.ProcessExecutePayload) };
    }

    private static async Task<DispatchOutcome> AdminDiagnosticsAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        if (ctx.Clients.AdminOpsClient is null && ctx.Clients.AdminObservabilityClient is null)
        {
            throw new InvalidOperationException("AdminOpsClient or AdminObservabilityClient must be configured on HonuaAgentClients.");
        }

        var opsSummary = ctx.Clients.AdminOpsClient is { } ops
            ? await ReadAdminOpsAsync(ops, ctx.MaxFeatures, cancellationToken).ConfigureAwait(false)
            : null;
        var errorLimit = HonuaResultLimit.Read(args, "limit", (DefaultErrorCount, ctx.MaxFeatures));
        var receivedErrors = ctx.Clients.AdminObservabilityClient is { } obs
            ? await obs.GetRecentErrorsAsync(cancellationToken).ConfigureAwait(false)
            : null;

        var payload = new AdminDiagnosticsPayload
        {
            OperateStatus = opsSummary?.OperateStatus,
            OperateReasons = opsSummary?.OperateReasons,
            OverallHealthStatus = opsSummary?.OverallHealth,
            ActiveFindingsCount = opsSummary?.FindingsCount,
            Findings = opsSummary?.Findings,
            RecentErrors = receivedErrors?.Take(errorLimit.Applied).Select(Summarize).ToArray(),
        };
        var diagnostics = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.AdminDiagnosticsPayload);
        var appliedLimits = new Dictionary<string, int>(StringComparer.Ordinal);
        if (opsSummary is not null && opsSummary.FindingsCount > opsSummary.Findings.Length)
        {
            appliedLimits["findings"] = ctx.MaxFeatures;
        }

        if (receivedErrors?.Count > errorLimit.Applied)
        {
            appliedLimits["recentErrors"] = errorLimit.Applied;
        }

        return new DispatchOutcome
        {
            Data = HonuaJsonSanitizer.SanitizeElement(diagnostics),
            Truncated = appliedLimits.Count > 0,
            AppliedLimit = appliedLimits.TryGetValue("findings", out var findingLimit) ? findingLimit : errorLimit.Applied,
            AppliedLimits = appliedLimits.Count > 0 ? appliedLimits : null,
        };
    }

    private sealed record AdminOpsSummary
    {
        public required string OperateStatus { get; init; }

        public required IReadOnlyList<string> OperateReasons { get; init; }

        public required string OverallHealth { get; init; }

        public required int FindingsCount { get; init; }

        public required AdminFindingSummaryPayload[] Findings { get; init; }
    }

    private static async Task<AdminOpsSummary> ReadAdminOpsAsync(
        Admin.IHonuaAdminOpsClient ops,
        int maxFeatures,
        CancellationToken cancellationToken)
    {
        var status = await ops.GetOperateStatusAsync(cancellationToken).ConfigureAwait(false);
        var health = await ops.GetOpsHealthAsync(cancellationToken).ConfigureAwait(false);
        var findingList = await ops.ListFindingsAsync(cancellationToken).ConfigureAwait(false);
        var findings = findingList.Findings.Take(maxFeatures).Select(static f => new AdminFindingSummaryPayload
        {
            Id = f.Id,
            Rule = f.Rule,
            Severity = f.Severity,
            Title = f.Title,
        }).ToArray();
        return new AdminOpsSummary
        {
            OperateStatus = status.Status,
            OperateReasons = status.Reasons,
            OverallHealth = health.OverallStatus,
            FindingsCount = findingList.Findings.Count,
            Findings = findings,
        };
    }

    private static AdminRecentErrorPayload Summarize(Admin.Models.RecentError error) => new()
    {
        Timestamp = error.Timestamp,
        CorrelationId = error.CorrelationId,
        Path = error.Path,
        StatusCode = error.StatusCode,
    };
}
