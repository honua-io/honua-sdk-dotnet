// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaParityToolDispatch
{
    private const double DefaultGpTimeoutSeconds = 120.0;
    private const double MaxGpTimeoutSeconds = 86400.0;

    internal static async Task<DispatchOutcome> ListServicesAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var folder = HonuaToolArgParser.OptionalString(args, "folder_name");
        if (ctx.Clients.FeatureServerClient is { } featureServer)
        {
            var directory = await featureServer.ListServicesAsync(folder, cancellationToken).ConfigureAwait(false);
            var payload = new ServiceListPayload
            {
                Services = (directory.Services ?? [])
                    .Select(static s => new ServiceEntryPayload { Name = s.Name, Type = s.Type })
                    .ToArray(),
                Folders = directory.Folders,
            };
            return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.ServiceListPayload) };
        }

        if (ctx.Clients.CatalogClient is { } catalog)
        {
            var services = await catalog.ListServicesAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            var filtered = string.IsNullOrWhiteSpace(folder)
                ? services
                : services.Where(s => s.Name.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)).ToArray();
            var payload = new ServiceListPayload
            {
                Services = filtered
                    .Select(static s => new ServiceEntryPayload
                    {
                        Name = s.Name,
                        Type = s.ServiceTypes.Count > 0 ? s.ServiceTypes[0] : "FeatureServer",
                    })
                    .ToArray(),
            };
            return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.ServiceListPayload) };
        }

        throw new InvalidOperationException("FeatureServerClient or CatalogClient must be configured on HonuaAgentClients.");
    }

    internal static async Task<DispatchOutcome> ListLayersAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.FeatureServerClient
            ?? throw new InvalidOperationException("FeatureServerClient is not configured on HonuaAgentClients.");
        var serviceId = HonuaToolArgParser.RequireString(args, "service_id");
        var info = await client.GetServiceInfoAsync(serviceId, cancellationToken).ConfigureAwait(false);
        var payload = new LayerListPayload
        {
            ServiceId = serviceId,
            Layers = (info.Layers ?? [])
                .Select(static l => new LayerSummaryEntryPayload { Id = l.Id, Name = l.Name })
                .ToArray(),
            Tables = (info.Tables ?? [])
                .Select(static t => new LayerSummaryEntryPayload { Id = t.Id, Name = t.Name })
                .ToArray(),
        };
        return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.LayerListPayload) };
    }

    internal static async Task<DispatchOutcome> LayerCountAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.FeatureServerClient
            ?? throw new InvalidOperationException("FeatureServerClient is not configured on HonuaAgentClients.");
        var serviceId = HonuaToolArgParser.RequireString(args, "service_id");
        var layerId = HonuaToolArgParser.RequireNonNegativeInt(args, "layer_id");
        var (filter, inSr) = OptionalBboxFilter(args);
        var count = await client.QueryCountAsync(
            serviceId,
            layerId,
            new FeatureServerQueryParams
            {
                Where = HonuaToolArgParser.OptionalString(args, "where") ?? "1=1",
                SpatialFilter = filter,
                InSR = inSr,
            },
            cancellationToken).ConfigureAwait(false);
        var payload = new LayerCountPayload { ServiceId = serviceId, LayerId = layerId, Count = count };
        return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.LayerCountPayload) };
    }

    internal static async Task<DispatchOutcome> LayerStatisticsAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.FeatureServerClient
            ?? throw new InvalidOperationException("FeatureServerClient is not configured on HonuaAgentClients.");
        var serviceId = HonuaToolArgParser.RequireString(args, "service_id");
        var layerId = HonuaToolArgParser.RequireNonNegativeInt(args, "layer_id");
        var outStatsJson = ParseOutStatisticsJson(args);
        var groupBy = HonuaToolArgParser.OptionalStringList(args, "group_by");
        var groupByParam = groupBy is { Count: > 0 } ? string.Join(",", groupBy) : null;
        var where = HonuaToolArgParser.OptionalString(args, "where") ?? "1=1";
        var (filter, inSr) = OptionalBboxFilter(args);

        var response = filter is not null
            ? await client.QueryAsync(
                serviceId,
                layerId,
                new FeatureServerQueryParams
                {
                    Where = where,
                    OutStatistics = outStatsJson,
                    GroupByFieldsForStatistics = groupByParam,
                    SpatialFilter = filter,
                    InSR = inSr,
                    ReturnGeometry = false,
                },
                cancellationToken).ConfigureAwait(false)
            : await client.QueryStatisticsAsync(
                serviceId,
                layerId,
                new FeatureServerStatisticsParams
                {
                    Where = where,
                    OutStatistics = outStatsJson,
                    GroupByFieldsForStatistics = groupByParam,
                },
                cancellationToken).ConfigureAwait(false);

        var payload = new LayerStatisticsPayload
        {
            ServiceId = serviceId,
            LayerId = layerId,
            Rows = (response.Features ?? []).Select(static f => f.Attributes).ToArray(),
        };
        return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.LayerStatisticsPayload) };
    }

    internal static async Task<DispatchOutcome> GetJobAsync(
        DispatchContext ctx,
        IReadOnlyDictionary<string, JsonElement> args,
        CancellationToken cancellationToken)
    {
        var client = ctx.Clients.ProcessesClient
            ?? throw new InvalidOperationException("ProcessesClient is not configured on HonuaAgentClients.");
        var jobId = HonuaToolArgParser.RequireString(args, "job_id");
        var timeoutSeconds = HonuaToolArgParser.OptionalPositiveDouble(args, "timeout_seconds", DefaultGpTimeoutSeconds);
        if (timeoutSeconds > MaxGpTimeoutSeconds)
        {
            throw new ArgumentException($"Argument 'timeout_seconds' must be at most {MaxGpTimeoutSeconds}.");
        }

        var job = await client.GetJobAsync(jobId, cancellationToken).ConfigureAwait(false);
        if (!IsTerminalStatus(job.Status))
        {
            try
            {
                job = await client.WaitForTerminalAsync(jobId, TimeSpan.FromSeconds(timeoutSeconds), null, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                return BuildUnfinishedJobOutcome(job, ex.Message);
            }
        }

        if (string.Equals(job.Status, "successful", StringComparison.OrdinalIgnoreCase))
        {
            var results = await client.GetJobResultsAsync(jobId, cancellationToken).ConfigureAwait(false);
            var done = new ProcessJobPayload
            {
                JobId = string.IsNullOrEmpty(job.JobId) ? jobId : job.JobId,
                ProcessId = job.ProcessId,
                Status = job.Status,
                Outputs = results.Outputs,
            };
            return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(done, HonuaAgentJsonContext.Default.ProcessJobPayload) };
        }

        var terminal = new ProcessJobPayload
        {
            JobId = string.IsNullOrEmpty(job.JobId) ? jobId : job.JobId,
            ProcessId = job.ProcessId,
            Status = job.Status,
            Detail = HonuaJsonSanitizer.ScrubStringValue(job.Message),
        };
        return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(terminal, HonuaAgentJsonContext.Default.ProcessJobPayload) };
    }

    private static bool IsTerminalStatus(string? status)
        => string.Equals(status, "successful", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "dismissed", StringComparison.OrdinalIgnoreCase);

    private static DispatchOutcome BuildUnfinishedJobOutcome(HonuaProcessJobStatus job, string reason)
    {
        var payload = new ProcessJobPayload
        {
            JobId = job.JobId,
            ProcessId = job.ProcessId,
            Status = string.IsNullOrEmpty(job.Status) ? "running" : job.Status,
            Detail = HonuaJsonSanitizer.ScrubStringValue(reason),
            NextStep = $"Call honua_gp_get_job with job_id '{job.JobId}' to check this job again. Do not submit it a second time.",
        };
        return new DispatchOutcome { Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.ProcessJobPayload) };
    }

    private static string ParseOutStatisticsJson(IReadOnlyDictionary<string, JsonElement> args)
    {
        if (!args.TryGetValue("stats", out var elem) || elem.ValueKind != JsonValueKind.Array || elem.GetArrayLength() == 0)
        {
            throw new ArgumentException("Argument 'stats' must be a non-empty array of statistic specs.");
        }

        var list = new List<OutStatisticWireModel>(elem.GetArrayLength());
        foreach (var item in elem.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Each entry in 'stats' must be an object.");
            }

            if (!item.TryGetProperty("field", out var fieldEl) || fieldEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(fieldEl.GetString())
                || !item.TryGetProperty("statistic_type", out var typeEl) || typeEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(typeEl.GetString()))
            {
                throw new ArgumentException("Each statistic spec requires non-empty string 'field' and 'statistic_type'.");
            }

            var field = fieldEl.GetString()!;
            var statType = typeEl.GetString()!;
            var outField = item.TryGetProperty("out_field", out var outEl) && outEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(outEl.GetString())
                ? outEl.GetString()!
                : $"{statType}_{field}";
            list.Add(new OutStatisticWireModel
            {
                StatisticType = statType,
                OnStatisticField = field,
                OutStatisticFieldName = outField,
            });
        }

        return JsonSerializer.Serialize(list.ToArray(), HonuaAgentJsonContext.Default.OutStatisticWireModelArray);
    }

    private static (FeatureServerSpatialFilter? Filter, int? InSr) OptionalBboxFilter(IReadOnlyDictionary<string, JsonElement> args)
    {
        if (!args.TryGetValue("bbox", out var elem) || elem.ValueKind == JsonValueKind.Null)
        {
            return (null, null);
        }

        if (elem.ValueKind != JsonValueKind.Array || elem.GetArrayLength() != 4)
        {
            throw new ArgumentException("Argument 'bbox' must be an array of 4 finite numbers [min_x, min_y, max_x, max_y].");
        }

        var coords = new double[4];
        var index = 0;
        foreach (var item in elem.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetDouble(out var number) || !double.IsFinite(number))
            {
                throw new ArgumentException("Argument 'bbox' must be an array of 4 finite numbers [min_x, min_y, max_x, max_y].");
            }

            coords[index++] = number;
        }

        var envelope = string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"xmin\":{coords[0]},\"ymin\":{coords[1]},\"xmax\":{coords[2]},\"ymax\":{coords[3]},\"spatialReference\":{{\"wkid\":4326}}}}");
        return (
            new FeatureServerSpatialFilter
            {
                Geometry = envelope,
                GeometryType = "esriGeometryEnvelope",
                SpatialRel = SpatialRelationship.Intersects,
            },
            4326);
    }
}
