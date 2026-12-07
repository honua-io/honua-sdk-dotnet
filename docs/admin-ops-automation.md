---
type: guide
title: "Automate Admin alerts, webhook channels, schedules, and dataset import/export"
description: "Manage alert zones, rules, and observability incidents, control webhook delivery channels and dead-letter redrive, publish cron workflow schedules, and import or export datasets with Honua.Sdk.Admin."
tags: [admin, alerts, webhooks, schedules, import, export]
---
# Admin Operations: Alerts, Webhook Channels, Schedules, and Import/Export

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes.

`Honua.Sdk.Admin` exposes focused operational interfaces implemented by `HonuaAdminClient` and
registered automatically by `AddHonuaAdmin` (or `AddHonua` with `UseAdmin = true`):

- `IHonuaAdminAlertsClient`: alert zones, alert rules (CRUD, dry-run test, enable/disable, health,
  trigger events), and observability alert incident lifecycle (list, acknowledge, suppress, resolve).
- `IHonuaAdminWebhookChannelsClient`: delivery channel state inspection, pause/resume, and
  dead-letter dispatch redrive.
- `IHonuaAdminSchedulesClient`: scheduled workflow publications (list, publish with cron expression,
  pause/resume, ad-hoc run with idempotency key, delete).
- `IHonuaAdminImportClient`: supported formats, server limits, streaming/file/URL dataset import
  (`ImportDatasetAsync`) with automatic background job polling, and cancellation.
- `IHonuaAdminExportClient`: filtered layer export (`ExportLayerAsync`) returning a bounded stream
  for both synchronous downloads and queued `202 Accepted` background exports.

## Install and Register

```bash
dotnet add package Honua.Sdk.Admin
```

```csharp
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Extensions;

builder.Services.AddHonuaAdmin(options =>
{
    options.BaseAddress = new Uri("https://your-honua-server.example");
    options.ApiKey = apiKey;
});
```

Resolve either `IHonuaAdminClient` or any narrow facet interface (`IHonuaAdminAlertsClient`,
`IHonuaAdminWebhookChannelsClient`, `IHonuaAdminSchedulesClient`, `IHonuaAdminImportClient`,
`IHonuaAdminExportClient`) directly from DI.

## Alert Rules and Observability Incidents (`IHonuaAdminAlertsClient`)

Validate rule drafts before saving, inspect rule delivery health, and drive incident acknowledgement,
suppression, and resolution with idempotency keys:

```csharp
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Models;

var test = await alertsClient.TestAlertRuleAsync(
    new AlertRuleTestRequest
    {
        Rule = new AlertRuleRequest
        {
            ServiceId = "fleet",
            LayerId = 0,
            RuleName = "Port Geofence",
            TriggerType = "enter",
            Channels = [AlertChannelIdentifiers.Webhook],
        },
    },
    cancellationToken);

var health = await alertsClient.GetAlertRuleHealthAsync(ruleId: 44, cancellationToken);
await alertsClient.SetAlertRuleEnabledAsync(44, new AlertRuleEnabledRequest { Enabled = true }, cancellationToken);

var incidents = await alertsClient.ListObservabilityAlertsAsync(
    new ObservabilityAlertsQuery { ServiceId = "fleet", Severities = ["critical", "warning"], PageSize = 20 },
    cancellationToken);

if (incidents.Items.Count > 0)
{
    var eventId = incidents.Items[0].EventId;
    await alertsClient.AcknowledgeObservabilityAlertAsync(
        eventId,
        new ObservabilityAlertActionRequest { Note = "Investigating", IdempotencyKey = $"ack-{eventId}" },
        cancellationToken);
    await alertsClient.ResolveObservabilityAlertAsync(
        eventId,
        new ObservabilityAlertActionRequest { Note = "Resolved", IdempotencyKey = $"res-{eventId}" },
        cancellationToken);
}
```

## Webhook Channels and Dead-Letter Redrive (`IHonuaAdminWebhookChannelsClient`)

Pause a degraded downstream channel during maintenance, resume delivery once healthy, and redrive
dead-lettered dispatches:

```csharp
var channels = await webhookClient.ListAlertChannelsAsync(cancellationToken);
await webhookClient.PauseAlertChannelAsync(AlertChannelIdentifiers.Webhook, cancellationToken);
await webhookClient.ResumeAlertChannelAsync(AlertChannelIdentifiers.Webhook, cancellationToken);

var redrive = await webhookClient.RedriveAlertDeadLettersAsync(maxCount: 50, cancellationToken);
Console.WriteLine($"Re-queued {redrive.Redriven} dead-letter dispatches.");
```

## Scheduled Workflow Publications (`IHonuaAdminSchedulesClient`)

Publish recurring cron workflows, pause or resume them, trigger immediate ad-hoc runs, and delete
retired schedules:

```csharp
var published = await schedulesClient.PublishScheduledWorkflowAsync(
    new PublishWorkflowScheduleRequest
    {
        PackageId = "pkg-etl",
        PackageVersion = 2,
        PublicationId = "pub-nightly",
        Schedule = new WorkflowSchedule
        {
            CronExpression = "0 2 * * *",
            TimeZone = "UTC",
            Enabled = true,
        },
    },
    cancellationToken);

await schedulesClient.PauseWorkflowPublicationAsync(published.PublicationId, cancellationToken);
await schedulesClient.ResumeWorkflowPublicationAsync(published.PublicationId, cancellationToken);

var run = await schedulesClient.RunWorkflowPublicationAsync(
    published.PublicationId,
    new RunWorkflowPublicationRequest
    {
        IdempotencyKey = "manual-run-1",
        Parameters = new Dictionary<string, string> { ["region"] = "west" },
    },
    cancellationToken);

Console.WriteLine($"Triggered job {run.JobId} (workflowRunId={run.WorkflowRunId})");
```

## Dataset Import and Layer Export (`ImportDatasetAsync` / `ExportLayerAsync`)

`ImportDatasetAsync` accepts a `Stream`, local file path, or remote URL and handles both immediate
synchronous imports and background job polling:

```csharp
var formats = await importClient.GetSupportedImportFormatsAsync(cancellationToken);
var limits = await importClient.GetImportLimitsAsync(cancellationToken);

await using var payload = File.OpenRead("parcels.geojson");
var importOutcome = await importClient.ImportDatasetAsync(
    new DatasetImportRequest
    {
        TableName = "parcels",
        Content = payload,
        FileName = "parcels.geojson",
        ContentType = "application/geo+json",
        SourceSrid = 4326,
        TargetSrid = 3857,
        LoadMode = DatasetImportLoadMode.Replace,
    },
    cancellationToken);

Console.WriteLine($"Imported {importOutcome.Result?.FeatureCount} features into {importOutcome.Result?.PhysicalTableName}");
```

`ExportLayerAsync` returns an `IAsyncDisposable` `LayerExportResult` holding a bounded stream,
automatically polling `202 Accepted` background exports when configured with `PollOptions`:

```csharp
await using var export = await exportClient.ExportLayerAsync(
    new LayerExportRequest
    {
        ServiceName = "parcels",
        LayerId = 0,
        Format = LayerExportFormats.GeoParquet,
        Where = "status = 'open'",
        OutFields = ["id", "name"],
        OutputSrid = 4326,
    },
    cancellationToken);

await using var output = File.Create(export.FileName ?? "parcels.parquet");
await export.Content!.CopyToAsync(output, cancellationToken);
```

## Runnable Sample

Run the self-contained Admin Ops + MCP console walkthrough in
[examples/AdminOpsAndMcpConsole](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/AdminOpsAndMcpConsole):

```bash
dotnet run --project examples/AdminOpsAndMcpConsole/AdminOpsAndMcpConsole.csproj
```
