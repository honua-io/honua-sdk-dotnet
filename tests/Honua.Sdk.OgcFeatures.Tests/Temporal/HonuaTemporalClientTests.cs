// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Temporal.Extensions;
using Honua.Sdk.OgcFeatures.Temporal.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Tests.Temporal;

public sealed class HonuaTemporalClientTests
{
    [Fact]
    public async Task GetCapabilitiesAsync_HitsExactRouteAndDeserializesResponse()
    {
        HttpRequestMessage? captured = null;
        var client = CreateClient((req, _) =>
        {
            captured = req;
            return Task.FromResult(JsonResponse("""
                {
                  "serviceId": "city/parcels",
                  "layerId": 0,
                  "layerName": "Parcels",
                  "supportsHistory": true,
                  "supportsAsOf": true,
                  "temporalColumn": "updated_at",
                  "cursorKind": "Generation",
                  "currentGeneration": 42,
                  "deferred": {
                    "supportsDiff": true,
                    "supportsTimeline": true,
                    "supportsAttribution": true,
                    "supportsRollback": true
                  }
                }
                """));
        });

        var caps = await client.GetCapabilitiesAsync("city/parcels", 0);

        Assert.Equal(HttpMethod.Get, captured?.Method);
        Assert.Equal("/api/v1/temporal/services/city%2Fparcels/layers/0/capabilities", captured?.RequestUri?.AbsolutePath);
        Assert.True(caps.SupportsHistory);
        Assert.True(caps.SupportsAsOf);
        Assert.Equal("Generation", caps.CursorKind);
        Assert.Equal(42, caps.CurrentGeneration);
        Assert.True(caps.Deferred.SupportsDiff);
        Assert.True(caps.Deferred.SupportsRollback);
    }

    [Fact]
    public async Task QueryAsOfAsync_SendsGenerationTimestampAndLimitAndDeserializesFeatures()
    {
        Uri? capturedUri = null;
        var client = CreateClient((req, _) =>
        {
            capturedUri = req.RequestUri;
            return Task.FromResult(JsonResponse("""
                {
                  "serviceId": "parcels",
                  "layerId": 3,
                  "requestedCursorKind": "Generation",
                  "resolvedGeneration": 15,
                  "currentGeneration": 42,
                  "features": [
                    {
                      "objectId": 101,
                      "operation": "Update",
                      "changedAt": "2026-05-01T10:00:00.000Z",
                      "attributes": { "owner": "Honua", "acres": 12.5 }
                    }
                  ]
                }
                """));
        });

        var result = await client.QueryAsOfAsync("parcels", 3, new TemporalAsOfRequest
        {
            Generation = 15,
            Timestamp = new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero),
            Limit = 50,
        });

        Assert.Equal("/api/v1/temporal/services/parcels/layers/3/as-of", capturedUri?.AbsolutePath);
        Assert.Contains("generation=15", capturedUri?.Query, StringComparison.Ordinal);
        Assert.Contains("timestamp=2026-05-01T10%3A00%3A00.0000000%2B00%3A00", capturedUri?.Query, StringComparison.Ordinal);
        Assert.Contains("limit=50", capturedUri?.Query, StringComparison.Ordinal);
        Assert.Equal(15, result.ResolvedGeneration);
        Assert.Equal(42, result.CurrentGeneration);
        var feature = Assert.Single(result.Features);
        Assert.Equal(101, feature.ObjectId);
        Assert.Equal("Honua", feature.Attributes?["owner"].GetString());
        Assert.Equal(12.5, feature.Attributes?["acres"].GetDouble());
    }

    [Theory]
    [InlineData(2, 2, true)]
    [InlineData(3, 2, false)]
    [InlineData(null, 999, false)]
    [InlineData(null, 1000, true)]
    [InlineData(50_000, 10_000, true)]
    public async Task QueryAsOfAsync_SaysWhetherTheLimitMayHaveCutTheResult(int? limit, int returned, bool mayBeIncomplete)
    {
        var features = string.Join(",", Enumerable.Range(1, returned).Select(id => $$"""{"objectId":{{id}}}"""));
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse($$"""{"features":[{{features}}]}""")));

        var result = await client.QueryAsOfAsync("parcels", 3, new TemporalAsOfRequest { Limit = limit });

        Assert.Equal((returned, mayBeIncomplete), (result.Features.Count, result.MayBeIncomplete));
    }

    [Fact]
    public async Task DiffAsync_SerializesCheckpointsAndDeserializesClassifiedChanges()
    {
        Uri? capturedUri = null;
        var client = CreateClient((req, _) =>
        {
            capturedUri = req.RequestUri;
            return Task.FromResult(JsonResponse("""
                {
                  "serviceId": "parcels",
                  "layerId": 1,
                  "from": { "kind": "Generation", "generation": 10 },
                  "to": { "kind": "Named", "value": "release-2", "generation": 20 },
                  "summary": { "added": 1, "removed": 0, "attributeChanged": 1, "geometryChanged": 0, "total": 2 },
                  "changes": [
                    {
                      "objectId": 7,
                      "primaryClass": "AttributeChanged",
                      "classes": ["AttributeChanged"],
                      "geometryChanged": false,
                      "fieldChanges": [
                        { "field": "zoning", "oldValue": "R1", "newValue": "R2", "masked": false }
                      ],
                      "attribution": { "actor": "analyst", "source": "EditSession", "operation": "update", "sourceId": "s-1" }
                    }
                  ],
                  "nextCursor": "cur-2"
                }
                """));
        });

        var diff = await client.DiffAsync("parcels", 1, new TemporalDiffRequest
        {
            From = TemporalCheckpoint.ForGeneration(10),
            To = TemporalCheckpoint.ForNamed("release-2"),
            Limit = 25,
            Cursor = "cur-1",
        });

        Assert.Equal("/api/v1/temporal/services/parcels/layers/1/diff", capturedUri?.AbsolutePath);
        Assert.Contains("from=10", capturedUri?.Query, StringComparison.Ordinal);
        Assert.Contains("to=named%3Arelease-2", capturedUri?.Query, StringComparison.Ordinal);
        Assert.Contains("limit=25", capturedUri?.Query, StringComparison.Ordinal);
        Assert.Contains("cursor=cur-1", capturedUri?.Query, StringComparison.Ordinal);
        Assert.Equal(2, diff.Summary.Total);
        Assert.Equal("cur-2", diff.NextCursor);
        var change = Assert.Single(diff.Changes);
        Assert.Equal("AttributeChanged", change.PrimaryClass);
        Assert.Equal("R1", change.FieldChanges[0].OldValue?.GetString());
        Assert.Equal("R2", change.FieldChanges[0].NewValue?.GetString());
        Assert.Equal("analyst", change.Attribution?.Actor);
    }

    [Fact]
    public async Task GetFeatureTimelineAsync_HitsFeatureTimelineRouteAndDeserializesRevisions()
    {
        Uri? capturedUri = null;
        var client = CreateClient((req, _) =>
        {
            capturedUri = req.RequestUri;
            return Task.FromResult(JsonResponse("""
                {
                  "serviceId": "parcels",
                  "layerId": 0,
                  "objectId": 555,
                  "currentGeneration": 80,
                  "revisions": [
                    {
                      "generation": 75,
                      "operation": "Insert",
                      "changedAt": "2026-04-30T08:00:00.000Z",
                      "attribution": { "actor": "importer", "source": "Import", "sourceId": "job-9" }
                    }
                  ],
                  "nextCursor": null
                }
                """));
        });

        var timeline = await client.GetFeatureTimelineAsync("parcels", 0, new TemporalTimelineRequest
        {
            FeatureId = 555,
            Limit = 10,
            Cursor = "c-0",
        });

        Assert.Equal("/api/v1/temporal/services/parcels/layers/0/features/555/timeline", capturedUri?.AbsolutePath);
        Assert.Contains("limit=10", capturedUri?.Query, StringComparison.Ordinal);
        Assert.Contains("cursor=c-0", capturedUri?.Query, StringComparison.Ordinal);
        Assert.Equal(555, timeline.ObjectId);
        var rev = Assert.Single(timeline.Revisions);
        Assert.Equal(75, rev.Generation);
        Assert.Equal("Import", rev.Attribution?.Source);
    }

    [Fact]
    public async Task PlanRollbackAsync_PostsCheckpointBodyAndDeserializesPlan()
    {
        string? capturedBody = null;
        HttpRequestMessage? captured = null;
        var client = CreateClient(async (req, ct) =>
        {
            captured = req;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return JsonResponse("""
                {
                  "serviceId": "parcels",
                  "layerId": 0,
                  "targetCheckpoint": { "kind": "Generation", "generation": 12 },
                  "currentGeneration": 40,
                  "state": "Supported",
                  "affectedFeatureCount": 4,
                  "validationFindings": [
                    { "code": "v-1", "severity": "Info", "message": "Ready" }
                  ],
                  "compatibilityFindings": [],
                  "requiresApproval": true
                }
                """);
        });

        var plan = await client.PlanRollbackAsync("parcels", 0, new TemporalRollbackPlanRequest
        {
            Checkpoint = TemporalCheckpoint.ForGeneration(12),
        });

        Assert.Equal(HttpMethod.Post, captured?.Method);
        Assert.Equal("/api/v1/temporal/services/parcels/layers/0/rollback/plan", captured?.RequestUri?.AbsolutePath);
        using var bodyDoc = JsonDocument.Parse(capturedBody!);
        Assert.Equal("Generation", bodyDoc.RootElement.GetProperty("checkpoint").GetProperty("kind").GetString());
        Assert.Equal(12, bodyDoc.RootElement.GetProperty("checkpoint").GetProperty("generation").GetInt64());
        Assert.Equal("Supported", plan.State);
        Assert.Equal(4, plan.AffectedFeatureCount);
        Assert.True(plan.RequiresApproval);
        Assert.Equal("v-1", Assert.Single(plan.ValidationFindings).Code);
    }

    [Fact]
    public async Task ExecuteRollbackAsync_PostsApprovalAndHandles202Accepted()
    {
        string? capturedBody = null;
        HttpRequestMessage? captured = null;
        var client = CreateClient(async (req, ct) =>
        {
            captured = req;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return JsonResponse(
                """
                {
                  "jobId": "job-rb-1",
                  "serviceId": "parcels",
                  "layerId": 0,
                  "targetCheckpoint": { "kind": "Job", "value": "import-7", "generation": 12 },
                  "status": "Accepted"
                }
                """,
                HttpStatusCode.Accepted);
        });

        var job = await client.ExecuteRollbackAsync("parcels", 0, new TemporalRollbackExecuteRequest
        {
            Checkpoint = TemporalCheckpoint.ForJob("import-7"),
            Approved = true,
            Reason = "Revert bad import",
        });

        Assert.Equal(HttpMethod.Post, captured?.Method);
        Assert.Equal("/api/v1/temporal/services/parcels/layers/0/rollback", captured?.RequestUri?.AbsolutePath);
        using var bodyDoc = JsonDocument.Parse(capturedBody!);
        Assert.True(bodyDoc.RootElement.GetProperty("approved").GetBoolean());
        Assert.Equal("Revert bad import", bodyDoc.RootElement.GetProperty("reason").GetString());
        Assert.Equal("Job", bodyDoc.RootElement.GetProperty("checkpoint").GetProperty("kind").GetString());
        Assert.Equal("import-7", bodyDoc.RootElement.GetProperty("checkpoint").GetProperty("value").GetString());
        Assert.Equal("job-rb-1", job.JobId);
        Assert.Equal("Accepted", job.Status);
    }

    [Fact]
    public async Task NonSuccessResponse_ThrowsHonuaHttpExceptionWithProblemDetailsAndReceipt()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse(
            """
            {
              "type": "https://honua.io/problems/temporal-conflict",
              "title": "Conflict",
              "status": 409,
              "detail": "Rollback is blocked by schema incompatibility."
            }
            """,
            HttpStatusCode.Conflict,
            "application/problem+json")));

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() =>
            client.GetCapabilitiesAsync("parcels", 0));

        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
        Assert.Equal(409, ex.HttpStatus);
        Assert.Equal("Conflict", ex.ProblemDetails?.Title);
        Assert.Equal("Rollback is blocked by schema incompatibility.", ex.ProblemDetails?.Detail);
        Assert.Equal(HonuaFailureKind.Conflict, ex.FailureReceipt?.Kind);
    }

    [Fact]
    public async Task AddHonuaTemporal_RegistersClientWithAuthHeadersAndValidatesOptions()
    {
        string? apiKeyHeader = null;
        var services = new ServiceCollection();
        services.AddHonuaTemporal(o =>
        {
            o.BaseAddress = new Uri("https://maps.honua.test/");
            o.ApiKey = "temporal-key";
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => new DelegateHttpHandler((req, _) =>
            {
                apiKeyHeader = req.Headers.TryGetValues("X-API-Key", out var vals) ? vals.FirstOrDefault() : null;
                return Task.FromResult(JsonResponse("""
                    {
                      "serviceId": "svc",
                      "layerId": 0,
                      "supportsHistory": false,
                      "supportsAsOf": false,
                      "cursorKind": "Generation",
                      "deferred": { "supportsDiff": false, "supportsTimeline": false, "supportsAttribution": false, "supportsRollback": false }
                    }
                    """));
            });
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaTemporalClient>();
        var caps = await client.GetCapabilitiesAsync("svc", 0);

        Assert.Equal("temporal-key", apiKeyHeader);
        Assert.False(caps.SupportsHistory);

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() =>
            invalid.AddHonuaTemporal(o => o.BaseAddress = null));
    }

    [Fact]
    public async Task AddHonuaTemporal_SupportsConfigurePostConfigureAndValidateOnStart()
    {
        var services = new ServiceCollection();
        services.AddHonuaTemporal(new Uri("https://maps.honua.test/"), o =>
        {
            o.ApiKey = "initial";
            o.EnableRetry = false;
        });
        services.Configure<HonuaTemporalClientOptions>(o => o.Timeout = TimeSpan.FromSeconds(45));
        services.PostConfigure<HonuaTemporalClientOptions>(o => o.ApiKey = "post-configured");

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<HonuaTemporalClientOptions>>().Value;
        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);

        Assert.Equal("post-configured", options.ApiKey);
        Assert.Equal(TimeSpan.FromSeconds(45), options.Timeout);
        Assert.NotNull(provider.GetRequiredService<IHonuaTemporalClient>());

        var invalidServices = new ServiceCollection();
        invalidServices.AddHonuaTemporal(new Uri("https://maps.honua.test/"), o => o.EnableRetry = false);
        invalidServices.PostConfigure<HonuaTemporalClientOptions>(o => o.BaseAddress = null);
        using var invalidProvider = invalidServices.BuildServiceProvider();
        await Assert.ThrowsAsync<OptionsValidationException>(
            () => invalidProvider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Validation_RejectsInvalidArguments()
    {
        var client = CreateClient((_, _) => throw new InvalidOperationException("Should not execute."));

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCapabilitiesAsync(" ", 0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetCapabilitiesAsync("svc", -1));
        await Assert.ThrowsAsync<ArgumentException>(() => client.DiffAsync("svc", 0, new TemporalDiffRequest
        {
            From = new TemporalCheckpoint { Kind = TemporalCheckpointKind.Named },
        }));
    }

    private static HonuaTemporalClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        var http = new HttpClient(new DelegateHttpHandler(handler))
        {
            BaseAddress = new Uri("https://maps.honua.test/"),
        };
        return new HonuaTemporalClient(http);
    }

    private static HttpResponseMessage JsonResponse(
        string json,
        HttpStatusCode statusCode = HttpStatusCode.OK,
        string mediaType = "application/json")
        => new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, mediaType),
        };

    private sealed class DelegateHttpHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> callback) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => callback(request, cancellationToken);
    }
}
