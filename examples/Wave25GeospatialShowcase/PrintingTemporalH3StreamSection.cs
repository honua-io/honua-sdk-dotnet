// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Temporal.Models;

namespace Wave25GeospatialShowcase;

internal static class PrintingTemporalH3StreamSection
{
    public static async Task<(string PrintOutputUrl, int H3CellCount, int StreamAccepted)> RunAsync(
        TextWriter output,
        CancellationToken cancellationToken)
    {
        var printUrl = await RunPrintingAsync(output, cancellationToken);
        await RunStaticMapAsync(output, cancellationToken);
        await RunTemporalAsync(output, cancellationToken);
        var h3Cells = await RunH3Async(output, cancellationToken);
        var streamAccepted = await RunStreamSetupAsync(output, cancellationToken);
        return (printUrl, h3Cells, streamAccepted);
    }

    private static async Task<string> RunPrintingAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var printHttp = InProcessMockHandler.CreateClient(_ => InProcessMockHandler.Json(
            """{"results":[{"paramName":"Output_File","dataType":"GPDataFile","value":{"url":"/rest/services/Utilities/PrintingTools/temp/parcels.pdf"}}],"messages":[]}"""));
        IHonuaPrintingClient printing = new HonuaPrintingClient(printHttp);

        var printResult = await printing.ExportMapAsync(
            new PrintMapRequest
            {
                Map = new PrintMapDefinition
                {
                    MapOptions = new PrintMapOptions
                    {
                        Extent = new PrintMapExtent
                        {
                            Xmin = -122.5,
                            Ymin = 37.7,
                            Xmax = -122.3,
                            Ymax = 37.9,
                            SpatialReference = new PrintSpatialReference { Wkid = 4326 },
                        },
                    },
                    ExportOptions = new PrintExportOptions { Dpi = 150, OutputSize = [800, 600] },
                },
                Format = PrintOutputFormat.Pdf,
                LayoutTemplate = PrintLayoutTemplates.LetterAnsiALandscape,
            },
            cancellationToken);

        await output.WriteLineAsync($"[Printing] pdf={printResult.OutputUrl}", cancellationToken);
        return printResult.OutputUrl ?? string.Empty;
    }

    private static async Task RunStaticMapAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var staticHttp = InProcessMockHandler.CreateClient(_ => InProcessMockHandler.Binary([0x89, 0x50, 0x4E, 0x47], "image/png"));
        IHonuaStaticMapClient staticMap = new HonuaStaticMapClient(staticHttp);
        var staticRequest = new StaticMapRequest
        {
            ServiceId = "parcels",
            Center = new StaticMapCenter(-122.4194, 37.7749, 12),
            Width = 600,
            Height = 400,
            Format = StaticMapFormat.Png,
        };
        var staticUrl = staticMap.BuildUrl(staticRequest);
        using var staticImage = await staticMap.GetMapAsync(staticRequest, cancellationToken);

        await output.WriteLineAsync(
            $"[StaticMap] url={staticUrl.AbsolutePath} pngBytes={staticImage.Bytes.Length}",
            cancellationToken);
    }

    private static async Task RunTemporalAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var http = InProcessMockHandler.CreateClient(RouteTemporalRequest);
        IHonuaTemporalClient client = new HonuaTemporalClient(http);

        var caps = await client.GetCapabilitiesAsync("parcels", 0, cancellationToken);
        var snapshot = await client.QueryAsOfAsync("parcels", 0, new TemporalAsOfRequest { Generation = 15, Limit = 10 }, cancellationToken);
        var diff = await client.DiffAsync(
            "parcels",
            0,
            new TemporalDiffRequest { From = TemporalCheckpoint.ForGeneration(10), To = TemporalCheckpoint.ForNamed("release-2") },
            cancellationToken);
        var plan = await client.PlanRollbackAsync(
            "parcels",
            0,
            new TemporalRollbackPlanRequest { Checkpoint = TemporalCheckpoint.ForGeneration(12) },
            cancellationToken);
        var job = await client.ExecuteRollbackAsync(
            "parcels",
            0,
            new TemporalRollbackExecuteRequest { Checkpoint = TemporalCheckpoint.ForGeneration(12), Approved = true, Reason = "Restore snapshot" },
            cancellationToken);

        await output.WriteLineAsync(
            $"[Temporal] history={caps.SupportsHistory} asOfGen={snapshot.ResolvedGeneration} diffTotal={diff.Summary.Total} rollbackPlan={plan.State} job={job.JobId}",
            cancellationToken);
    }

    private static async Task<int> RunH3Async(TextWriter output, CancellationToken cancellationToken)
    {
        using var ogcHttp = InProcessMockHandler.CreateClient(_ => InProcessMockHandler.Json(
            """{"type":"FeatureCollection","numberReturned":1,"features":[{"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[-157.86,21.31],[-157.85,21.31],[-157.85,21.32],[-157.86,21.31]]]},"properties":{"cellIndex":"872830828ffffff","count":42}}]}"""));
        IHonuaOgcFeaturesClient ogcClient = new HonuaOgcFeaturesClient(ogcHttp);
        var ogcH3 = await ogcClient.QueryH3Async("parcels", resolution: 7, cancellationToken);

        using var fsHttp = InProcessMockHandler.CreateClient(_ => InProcessMockHandler.Json(
            """{"features":[{"attributes":{"cellIndex":"86283082fffffff","count":19},"geometry":{"rings":[[[-157.86,21.31],[-157.85,21.31],[-157.85,21.32],[-157.86,21.31]]],"spatialReference":{"wkid":4326}}}]}"""));
        IHonuaFeatureServerClient fsClient = new HonuaFeatureServerClient(fsHttp);
        var fsH3 = await fsClient.QueryH3Async("parcels", 0, new FeatureServerH3Params { Resolution = 6, KRingDistance = 1 }, cancellationToken);

        var total = (ogcH3.Features?.Count ?? 0) + (fsH3.Features?.Count ?? 0);
        await output.WriteLineAsync(
            $"[H3] ogcCells={ogcH3.Features?.Count ?? 0} featureServerCells={fsH3.Features?.Count ?? 0}",
            cancellationToken);

        return total;
    }

    private static async Task<int> RunStreamSetupAsync(TextWriter output, CancellationToken cancellationToken)
    {
        await using var streamClient = new HonuaFeatureStreamClient(new HonuaFeatureStreamClientOptions
        {
            BaseAddress = new Uri("https://honua.example"),
            ApiKey = "demo-key",
        });

        using var buffer = new FeatureStreamEventBuffer(
            new FeatureStreamBackpressureOptions { Capacity = 8, Mode = FeatureStreamBackpressureMode.Reject },
            new FeatureStreamEventProcessor());

        var first = CreateStreamEvent("parcel-1", 1);
        var second = CreateStreamEvent("parcel-2", 2);
        var accepted = (buffer.TryWrite(first).Accepted ? 1 : 0) + (buffer.TryWrite(second).Accepted ? 1 : 0);
        buffer.Complete();

        await output.WriteLineAsync(
            $"[FeatureStream] provider={streamClient.ProviderName} resumeTokens={streamClient.StreamCapabilities.SupportsResumeTokens} buffered={accepted}",
            cancellationToken);

        return accepted;
    }

    private static FeatureStreamEvent CreateStreamEvent(string featureId, long sequence) => new()
    {
        SubscriptionId = "open-parcels",
        Kind = FeatureStreamEventKind.Update,
        FeatureId = featureId,
        SequenceNumber = sequence,
        ResumeToken = $"resume-{sequence}",
        Timestamp = new DateTimeOffset(2026, 11, 1, 12, 0, (int)sequence, TimeSpan.Zero),
    };

    private static HttpResponseMessage RouteTemporalRequest(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/capabilities", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"serviceId":"parcels","layerId":0,"layerName":"Parcels","supportsHistory":true,"supportsAsOf":true,"cursorKind":"Generation","currentGeneration":42,"deferred":{"supportsDiff":true,"supportsTimeline":true,"supportsAttribution":true,"supportsRollback":true}}""");
        }

        if (path.EndsWith("/as-of", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"serviceId":"parcels","layerId":0,"requestedCursorKind":"Generation","resolvedGeneration":15,"currentGeneration":42,"features":[{"objectId":101,"operation":"Update","changedAt":"2026-05-01T10:00:00Z","attributes":{"owner":"Honua"}}]}""");
        }

        if (path.EndsWith("/diff", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"serviceId":"parcels","layerId":0,"from":{"kind":"Generation","generation":10},"to":{"kind":"Named","value":"release-2","generation":20},"summary":{"added":1,"removed":0,"attributeChanged":1,"geometryChanged":0,"total":2},"changes":[]}""");
        }

        if (path.EndsWith("/rollback/plan", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"serviceId":"parcels","layerId":0,"targetCheckpoint":{"kind":"Generation","generation":12},"currentGeneration":42,"state":"Supported","affectedFeatureCount":4,"validationFindings":[],"compatibilityFindings":[],"requiresApproval":true}""");
        }

        return InProcessMockHandler.Json(
            """{"jobId":"job-rb-1","serviceId":"parcels","layerId":0,"targetCheckpoint":{"kind":"Generation","generation":12},"status":"Accepted"}""",
            HttpStatusCode.Accepted);
    }
}
