// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;

namespace Honua.Sdk.Admin.Tests;

public sealed class HonuaAdminOpsProposalsEventsTests
{
    [Fact]
    public async Task ListAndGetProposalsAsync_FormatsQueryAndReadsDetails()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            return req.RequestUri!.PathAndQuery switch
            {
                "/api/v1/admin/proposals?status=PendingApproval&kind=AlertControl&requestedBy=operator%40honua.io" =>
                    Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalListJson)),
                "/api/v1/admin/proposals/prop-42" =>
                    Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalDetailJson)),
                _ => Task.FromResult(TestHelpers.CreateErrorResponse(HttpStatusCode.NotFound, req.RequestUri.PathAndQuery))
            };
        });

        var list = await client.ListProposalsAsync(new OpsProposalListQuery
        {
            Status = "PendingApproval",
            Kind = "AlertControl",
            RequestedBy = "operator@honua.io"
        });
        var detail = await client.GetProposalAsync("prop-42");

        Assert.Equal("prop-42", Assert.Single(list.Proposals).ProposalId);
        Assert.Equal("sha256:plan123", detail.PlanHash);
        Assert.Equal(3, detail.Version);
        Assert.Equal("exec-99", detail.ExecutionOperationId);
        Assert.False(string.IsNullOrEmpty(detail.ExecutionPayload));
    }

    [Fact]
    public async Task ProposalReviewApproveAndReject_ForwardCapabilityHeaderAndReason()
    {
        string? observedCapability = null;
        string? observedRejectBody = null;
        var client = TestHelpers.CreateClient(async req =>
        {
            var key = $"{req.Method.Method} {req.RequestUri!.PathAndQuery}";
            if (req.Headers.TryGetValues("X-Honua-Approval-Capability", out var values))
            {
                observedCapability = values.Single();
            }

            if (key == "POST /api/v1/admin/proposals/prop-42/reject")
            {
                observedRejectBody = await req.Content!.ReadAsStringAsync();
            }

            return key switch
            {
                "GET /api/v1/admin/proposals/prop-42/approval-review" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalHumanReviewJson),
                "POST /api/v1/admin/proposals/prop-42/approve" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalDetailJson),
                "POST /api/v1/admin/proposals/prop-42/reject" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalDetailJson),
                _ => TestHelpers.CreateErrorResponse(HttpStatusCode.NotFound, key)
            };
        });

        var review = await client.GetProposalApprovalReviewAsync("prop-42");
        var approved = await client.ApproveProposalAsync("prop-42", review.Review.Capability);
        var rejected = await client.RejectProposalAsync("prop-42", new OpsProposalRejectRequest { Reason = "Superseded" });

        Assert.Equal("default", review.Review.ScopeId);
        Assert.Equal("cap-transient-token", observedCapability);
        Assert.Equal("Approved", approved.Status);
        Assert.Equal("prop-42", rejected.ProposalId);
        Assert.Contains("\"reason\":\"Superseded\"", observedRejectBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListOperateEventsAsync_SerializesAllFiltersAndReadsPage()
    {
        var from = DateTimeOffset.Parse("2026-11-29T10:00:00Z");
        var to = DateTimeOffset.Parse("2026-11-29T12:00:00Z");
        string? observedPath = null;
        var client = TestHelpers.CreateClient(req =>
        {
            observedPath = req.RequestUri!.PathAndQuery;
            return Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OperateEventPageJson));
        });

        var page = await client.ListOperateEventsAsync(new OperateEventQuery
        {
            Kind = "Deploy,Audit",
            MinSeverity = "Warning",
            CorrelationId = "corr-1",
            TraceId = "trace-1",
            RequestId = "req-1",
            ServiceId = "parcels",
            LayerId = 2,
            ResourceRef = "proposal:prop-42",
            Actor = "approver@honua.io",
            OperationId = "exec-99",
            ReleaseId = "rel-2026-1",
            ChangeSetId = "cs-7",
            From = from,
            To = to,
            PageSize = 25
        });

        Assert.NotNull(observedPath);
        Assert.StartsWith("/api/v1/admin/observability/events?", observedPath, StringComparison.Ordinal);
        Assert.Contains("kind=Deploy%2CAudit", observedPath, StringComparison.Ordinal);
        Assert.Contains("layerId=2", observedPath, StringComparison.Ordinal);
        Assert.Contains("pageSize=25", observedPath, StringComparison.Ordinal);
        Assert.True(page.PartialResult);
        Assert.Equal("timeout", page.SourceErrors?["audit"]);
        var item = Assert.Single(page.Items);
        Assert.Equal("evt-1", item.EventId);
        Assert.Equal("grafana", Assert.Single(item.ProviderLinks!).Provider);
    }

    [Fact]
    public async Task StreamOperateEventsAsync_ReadsEveryEventOnce()
    {
        var start = DateTimeOffset.Parse("2026-11-29T10:00:00Z", CultureInfo.InvariantCulture);
        var stored = Enumerable.Range(0, 450).Select(i => (Id: $"evt-{i}", At: start.AddSeconds(-(i / 3)))).ToList();
        var requests = 0;
        var client = TestHelpers.CreateClient(request =>
        {
            requests++;
            return Task.FromResult(OpsTestPayloads.RawJson(TimelinePage(stored, request.RequestUri!)));
        });

        var ids = new List<string>();
        await foreach (var item in client.StreamOperateEventsAsync(new OperateEventQuery { ServiceId = "parcels", PageSize = 5 }))
        {
            ids.Add(item.EventId);
        }

        Assert.Equal(stored.Select(item => item.Id), ids);
        Assert.Equal(3, requests);
    }

    [Fact]
    public async Task StreamOperateEventsAsync_MoreEventsAtOneInstantThanAPage_Throws()
    {
        var instant = DateTimeOffset.Parse("2026-11-29T10:00:00Z", CultureInfo.InvariantCulture);
        var stored = Enumerable.Range(0, 201).Select(i => (Id: $"evt-{i}", At: instant)).ToList();
        var client = TestHelpers.CreateClient(request => Task.FromResult(OpsTestPayloads.RawJson(TimelinePage(stored, request.RequestUri!))));

        await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.StreamOperateEventsAsync().ToListAsync().AsTask());
    }

    [Fact]
    public async Task StreamOperateEventsAsync_IncompleteTimeline_Throws()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OperateEventPageJson)));

        var failure = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.StreamOperateEventsAsync().ToListAsync().AsTask());

        Assert.Contains("audit: timeout", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"release":"release events cover only this server process since it started"}""", null)]
    [InlineData("""{"release":"release events cover only this server process since it started","job":"job source unavailable"}""", "job: job source unavailable")]
    [InlineData("{}", "the server gave no reason")]
    public async Task StreamOperateEventsAsync_AcceptsOnlyTheGapThatEveryServerReports(string sourceErrors, string? expectedFailure)
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(OpsTestPayloads.RawJson(
            $$"""{"items":[{"eventId":"evt-1","occurredAt":"2026-11-29T10:00:00Z"}],"partialResult":true,"sourceErrors":{{sourceErrors}}}""")));
        var ids = new List<string>();

        var failure = await Record.ExceptionAsync(async () =>
        {
            await foreach (var item in client.StreamOperateEventsAsync())
            {
                ids.Add(item.EventId);
            }
        });

        Assert.Equal(expectedFailure is null ? ["evt-1"] : [], ids);
        Assert.Equal(expectedFailure is null ? null : $"The timeline is incomplete ({expectedFailure}).", failure?.Message);
    }

    private static string TimelinePage(IEnumerable<(string Id, DateTimeOffset At)> stored, Uri request)
    {
        var query = System.Web.HttpUtility.ParseQueryString(request.Query);
        var to = query["to"] is { } end ? DateTimeOffset.Parse(end, CultureInfo.InvariantCulture) : DateTimeOffset.MaxValue;
        var matches = stored.Where(item => item.At < to).ToList();
        var size = int.Parse(query["pageSize"]!, CultureInfo.InvariantCulture);
        var hasMore = matches.Count > size;
        return JsonSerializer.Serialize(new
        {
            evidencePosture = new { sources = new[] { new { sourceId = "operate-events", coverage = new { hasMore, truncated = hasMore } } } },
            items = matches.Take(size).Select(item => new { eventId = item.Id, occurredAt = item.At }),
        });
    }

    [Fact]
    public async Task OpsMethods_PropagateHttpErrorsAsHonuaAdminApiException()
    {
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateProblemResponse(
                HttpStatusCode.ServiceUnavailable,
                "Service Unavailable",
                "The durable control plane is unavailable.")));

        var ex = await Assert.ThrowsAsync<HonuaAdminApiException>(() => client.GetAutonomySettingsAsync());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
        Assert.Contains("durable control plane", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpsMethods_NullJsonPayload_ThrowsHonuaAdminOperationException()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(OpsTestPayloads.RawJson("null")));

        var ex = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.GetOperateStatusAsync());
        Assert.Equal("GetOperateStatus", ex.Operation);
    }

    [Fact]
    public async Task OpsMethods_ValidateRequiredArgumentsAndRejectPathTraversal()
    {
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateErrorResponse(HttpStatusCode.InternalServerError, "Should not send")));

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetFindingAsync(" "));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ProposeFindingActionAsync(".."));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetAutonomyPolicyAsync(" "));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.PutAutonomyPolicyAsync("rule", null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.PutAutonomySettingsAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetProposalAsync(" "));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetProposalApprovalReviewAsync(".."));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ApproveProposalAsync(" "));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.RejectProposalAsync("p-1", null!));
        await Assert.ThrowsAsync<ArgumentException>(() => client.RejectProposalAsync("p-1", new OpsProposalRejectRequest { Reason = " " }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ListOperateEventsAsync(new OperateEventQuery { PageSize = 0 }));
    }

    [Fact]
    public async Task OpsMethods_HonourCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var client = TestHelpers.CreateClient(_ => Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OperateStatusJson)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetOperateStatusAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ApproveProposalAsync("prop-42", "cap", cts.Token));
    }
}
