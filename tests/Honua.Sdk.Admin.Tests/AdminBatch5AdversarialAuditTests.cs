// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;
using Xunit;

namespace Honua.Sdk.Admin.Tests;

public sealed class AdminBatch5AdversarialAuditTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task WaitForGeoservicesImportJobAsync_RejectsNonPositivePollInterval(int ms)
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.WaitForGeoservicesImportJobAsync("job-1", pollInterval: TimeSpan.FromMilliseconds(ms)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task WaitForGeoservicesImportJobAsync_RejectsNonPositiveTimeout(int ms)
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.WaitForGeoservicesImportJobAsync("job-1", timeout: TimeSpan.FromMilliseconds(ms)));
    }

    [Fact]
    public async Task WaitForGeoservicesImportJobAsync_RejectsTimeoutAboveTimerMax()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.WaitForGeoservicesImportJobAsync("job-1", timeout: TimeSpan.FromDays(60)));
    }

    [Fact]
    public async Task AcknowledgeObservabilityAlertAsync_InvalidIdempotencyKeyHeader_ThrowsInsteadOfDropping()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.AcknowledgeObservabilityAlertAsync(
                1L,
                new ObservabilityAlertActionRequest { IdempotencyKey = "bad\r\nkey" }));
    }

    [Fact]
    public async Task ApproveProposalAsync_InvalidApprovalCapabilityHeader_ThrowsInsteadOfDropping()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.ApproveProposalAsync("prop-1", approvalCapability: "bad\r\ntoken"));
    }

    [Fact]
    public async Task MoveServiceAsync_InvalidIfMatchHeader_ThrowsInsteadOfDropping()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.MoveServiceAsync(
                "parcels",
                new MoveServiceRequest { FolderId = "folder-1" },
                new FolderMutationOptions { IfMatch = "bad\r\netag" }));
    }
}
