// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Models;

namespace AdminOpsAndMcpConsole;

internal static class AdminOpsSection
{
    public static async Task<(int Redriven, string RunJobId, int ImportedCount, int ExportedBytes)> RunAsync(
        TextWriter output,
        CancellationToken cancellationToken)
    {
        using var http = new HttpClient(new McpBridgeSection.AsyncMockHandler(RouteAdminRequestAsync))
        {
            BaseAddress = new Uri("https://honua.example"),
        };
        var admin = new HonuaAdminClient(http);

        await RunAlertsAsync(admin, output, cancellationToken);
        var redriven = await RunWebhookChannelsAsync(admin, output, cancellationToken);
        var runJobId = await RunSchedulesAsync(admin, output, cancellationToken);
        var (imported, exported) = await RunImportExportAsync(admin, output, cancellationToken);
        return (redriven, runJobId, imported, exported);
    }

    private static async Task RunAlertsAsync(
        IHonuaAdminAlertsClient alerts,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        var test = await alerts.TestAlertRuleAsync(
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
        var health = await alerts.GetAlertRuleHealthAsync(44, cancellationToken);
        var incidents = await alerts.ListObservabilityAlertsAsync(
            new ObservabilityAlertsQuery { ServiceId = "fleet", Severities = ["critical"], PageSize = 10 },
            cancellationToken);
        var ack = await alerts.AcknowledgeObservabilityAlertAsync(
            incidents.Items[0].EventId,
            new ObservabilityAlertActionRequest { Note = "Investigating", IdempotencyKey = "ack-901" },
            cancellationToken);

        await output.WriteLineAsync(
            $"[Admin Alerts] ruleValid={test.IsValid} activeIncidents={health.ActiveIncidentCount} ackEvent={ack.EventId} status={ack.LifecycleStatus}",
            cancellationToken);
    }

    private static async Task<int> RunWebhookChannelsAsync(
        IHonuaAdminWebhookChannelsClient channels,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        var list = await channels.ListAlertChannelsAsync(cancellationToken);
        var paused = await channels.PauseAlertChannelAsync(AlertChannelIdentifiers.Webhook, cancellationToken);
        var resumed = await channels.ResumeAlertChannelAsync(AlertChannelIdentifiers.Webhook, cancellationToken);
        var redrive = await channels.RedriveAlertDeadLettersAsync(maxCount: 50, cancellationToken);

        await output.WriteLineAsync(
            $"[Admin Webhooks] channels={list.Count} paused={paused.Paused} resumedPaused={resumed.Paused} redriven={redrive.Redriven}",
            cancellationToken);

        return redrive.Redriven;
    }

    private static async Task<string> RunSchedulesAsync(
        IHonuaAdminSchedulesClient schedules,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        var published = await schedules.PublishScheduledWorkflowAsync(
            new PublishWorkflowScheduleRequest
            {
                PackageId = "pkg-etl",
                PackageVersion = 2,
                PublicationId = "pub-nightly",
                Schedule = new WorkflowSchedule { CronExpression = "0 2 * * *", TimeZone = "UTC", Enabled = true },
            },
            cancellationToken);
        await schedules.PauseWorkflowPublicationAsync(published.PublicationId, cancellationToken);
        await schedules.ResumeWorkflowPublicationAsync(published.PublicationId, cancellationToken);
        var run = await schedules.RunWorkflowPublicationAsync(
            published.PublicationId,
            new RunWorkflowPublicationRequest { IdempotencyKey = "run-key-1" },
            cancellationToken);

        await output.WriteLineAsync(
            $"[Admin Schedules] publication={published.PublicationId} target={published.Target} runJob={run.JobId}",
            cancellationToken);

        return run.JobId ?? string.Empty;
    }

    private static async Task<(int ImportedCount, int ExportedBytes)> RunImportExportAsync(
        HonuaAdminClient admin,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        IHonuaAdminImportClient importer = admin;
        IHonuaAdminExportClient exporter = admin;

        await using var upload = new MemoryStream(Encoding.UTF8.GetBytes("""{"type":"FeatureCollection","features":[]}"""));
        var imported = await importer.ImportDatasetAsync(
            new DatasetImportRequest
            {
                TableName = "parcels",
                Content = upload,
                FileName = "parcels.geojson",
                ContentType = "application/geo+json",
            },
            cancellationToken);

        await using var exported = await exporter.ExportLayerAsync(
            new LayerExportRequest { ServiceName = "parcels", LayerId = 0, Format = LayerExportFormats.Csv },
            cancellationToken);
        using var reader = new StreamReader(exported.Content!, leaveOpen: true);
        var csv = await reader.ReadToEndAsync(cancellationToken);

        var count = imported.Result?.FeatureCount ?? 0;
        await output.WriteLineAsync(
            $"[Admin Import/Export] imported={count} exportFile={exported.FileName} exportBytes={csv.Length}",
            cancellationToken);

        return (count, csv.Length);
    }

    private static Task<HttpResponseMessage> RouteAdminRequestAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/export", StringComparison.Ordinal))
        {
            var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("id,name\n1,Parcel-A\n", Encoding.UTF8, "text/csv") };
            resp.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "\"parcels.csv\"" };
            return Task.FromResult(resp);
        }

        return Task.FromResult(JsonResponse(RouteAdminJson(path)));
    }

    private static string RouteAdminJson(string path) => path switch
    {
        "/api/v1/admin/alerts/rules/test" => """{"success":true,"data":{"isValid":true,"errors":[],"warnings":[],"deliveryChannels":[{"channel":"webhook","status":"configured","isAllowed":true,"isConfigured":true,"message":"Ready"}],"evaluatedAt":"2026-11-01T00:00:00Z"}}""",
        "/api/v1/admin/alerts/rules/44/health" => """{"success":true,"data":{"ruleId":44,"activeIncidentCount":2,"recentTriggerCount":5,"coolingDownFeatureCount":0,"deliveryFailureCount":0,"deadLetterCount":1,"linkedEventIds":[901],"deliveryChannels":[],"recentTriggers":[]}}""",
        "/api/v1/admin/observability/alerts" => """{"items":[{"eventId":901,"ruleId":44,"serviceId":"fleet","layerId":0,"objectId":5,"triggerType":"enter","severity":"critical","occurredAt":"2026-11-01T00:00:00Z","incidentStatus":"active","incidentDurationMs":1200,"lifecycleStatus":"open","resourceRef":"fleet/0/5"}]}""",
        "/api/v1/admin/observability/alerts/901/acknowledge" => """{"eventId":901,"ruleId":44,"serviceId":"fleet","layerId":0,"objectId":5,"triggerType":"enter","severity":"critical","occurredAt":"2026-11-01T00:00:00Z","incidentStatus":"active","incidentDurationMs":1200,"lifecycleStatus":"acknowledged","acknowledgedBy":"operator","resourceRef":"fleet/0/5"}""",
        "/api/v1/admin/alerts/channels" => """{"success":true,"data":[{"channel":"webhook","paused":false},{"channel":"email","paused":false}]}""",
        "/api/v1/admin/alerts/channels/webhook/pause" => """{"success":true,"data":{"channel":"webhook","paused":true}}""",
        "/api/v1/admin/alerts/channels/webhook/resume" => """{"success":true,"data":{"channel":"webhook","paused":false}}""",
        "/api/v1/admin/alerts/dispatch/redrive" => """{"success":true,"data":{"redriven":7}}""",
        "/api/v1/console/workflow-publications/pub-nightly/runs" => """{"success":true,"data":{"publicationId":"pub-nightly","packageId":"pkg-etl","packageVersion":2,"target":"Schedule","jobId":"job-42","workflowRunId":"run-99","provenance":{}}}""",
        "/api/v1/admin/import/upload" => """{"success":true,"featureCount":42,"tableName":"parcels","physicalTableName":"imported_parcels","schema":"public","sourceKind":"file","format":"GeoJSON","detectedSrid":4326,"storedSrid":4326,"reprojected":false,"repairedGeometryCount":0,"typedColumns":[],"validationErrors":[]}""",
        _ => """{"success":true,"data":{"publicationId":"pub-nightly","packageId":"pkg-etl","packageVersion":2,"packageHash":"abc","target":"Schedule","status":"Active","schedule":{"cronExpression":"0 2 * * *","timeZone":"UTC","enabled":true},"eligibility":{"isValid":true,"failures":[],"warnings":[]},"createdAt":"2026-11-01T00:00:00Z","provenance":{}}}""",
    };

    private static HttpResponseMessage JsonResponse(string json)
        => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
