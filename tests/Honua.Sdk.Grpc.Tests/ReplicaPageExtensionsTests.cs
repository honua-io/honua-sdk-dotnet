// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Grpc.Core;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Grpc.Models;
using Honua.Sdk.Processes.Models;
using Honua.Sdk.Testing;

namespace Honua.Sdk.Grpc.Tests;

public sealed class ReplicaPageExtensionsTests
{
    [Fact]
    public async Task DownloadReplicaPagesAsync_StreamsAllPagesUntilNextPageTokenIsEmpty()
    {
        var requests = new List<DownloadReplicaPageRequest>();
        var responses = new Queue<DownloadReplicaPageResponse>(
        [
            new DownloadReplicaPageResponse
            {
                Upserts = [new Feature { Id = 1 }],
                NextPageToken = "page-2"
            },
            new DownloadReplicaPageResponse
            {
                Upserts = [new Feature { Id = 2 }],
                DeletedObjectIds = [9],
                Checkpoint = "cp-final"
            }
        ]);

        var client = new StubReplicaClient(request =>
        {
            requests.Add(request);
            return responses.Dequeue();
        });

        var pages = new List<DownloadReplicaPageResponse>();
        await foreach (var page in client.DownloadReplicaPagesAsync(new DownloadReplicaPageRequest
        {
            ServiceId = "parcels",
            LayerId = 0,
            Checkpoint = "cp-0",
            PageSize = 100
        }))
        {
            pages.Add(page);
        }

        Assert.Equal(2, pages.Count);
        Assert.Equal("cp-final", pages[1].Checkpoint);
        Assert.Null(requests[0].PageToken);
        Assert.Equal("page-2", requests[1].PageToken);
        Assert.Equal(100, requests[1].PageSize);
    }

    [Fact]
    public async Task DownloadReplicaPagesAsync_ReadTwice_CountsThePagesOfEachRead()
    {
        var client = new StubReplicaClient(request => new DownloadReplicaPageResponse { NextPageToken = request.PageToken is null ? "page-2" : null });
        var pages = client.DownloadReplicaPagesAsync(new DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0, MaxPages = 2 });

        Assert.Equal(2, await pages.CountAsync());
        Assert.Equal(2, await pages.CountAsync());
    }

    [Fact]
    public async Task DownloadReplicaPagesAsync_HundredAndFiftyPages_ReturnsEveryRow()
    {
        var client = new StubReplicaClient(request =>
        {
            var page = request.PageToken is { } token ? int.Parse(token, CultureInfo.InvariantCulture) : 1;
            return new DownloadReplicaPageResponse
            {
                Upserts = [new Feature { Id = page }],
                NextPageToken = page < 150 ? $"{page + 1}" : null,
            };
        });

        var ids = await client.DownloadReplicaPagesAsync(new DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0 })
            .SelectMany(page => page.Upserts).Select(row => row.Id).ToListAsync();

        Assert.Equal(Enumerable.Range(1, 150).Select(id => (long)id), ids);
    }

    [Fact]
    public Task DownloadReplicaPagesAsync_FromACheckpoint_ContinuesWithThePageTokenAlone()
        => ExpectedFailure.WaitingOnAsync("#811", "Actual:   \"cp-0\"", async () =>
        {
            var requests = new List<DownloadReplicaPageRequest>();
            var client = new StubReplicaClient(request =>
            {
                requests.Add(request);
                return new DownloadReplicaPageResponse { NextPageToken = requests.Count == 1 ? "page-2" : null };
            });

            var firstRequest = new DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0, Checkpoint = "cp-0" };
            await client.DownloadReplicaPagesAsync(firstRequest).CountAsync();

            Assert.Equal("page-2", requests[1].PageToken);
            Assert.Null(requests[1].Checkpoint);
        });

    [Fact]
    public async Task DownloadReplicaPagesAsync_ThrowsOnRepeatedPageToken()
    {
        var client = new StubReplicaClient(_ => new DownloadReplicaPageResponse
        {
            NextPageToken = "stuck-token"
        });

        var count = 0;
        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(async () =>
        {
            await foreach (var _ in client.DownloadReplicaPagesAsync(new DownloadReplicaPageRequest
            {
                ServiceId = "parcels",
                LayerId = 0
            }))
            {
                count++;
            }
        });

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task DownloadReplicaPagesAsync_ExceedingMaxPages_ThrowsInvalidOperationException()
    {
        var next = 0;
        var client = new StubReplicaClient(_ => new DownloadReplicaPageResponse
        {
            NextPageToken = $"page-{++next}"
        });

        var count = 0;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in client.DownloadReplicaPagesAsync(
                new DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0, MaxPages = 3 }))
            {
                count++;
            }
        });

        Assert.Equal(3, count);
        Assert.Contains("maximum page limit of 3", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DownloadReplicaPagesAsync_ExactMaxPagesCompleting_Succeeds()
    {
        var next = 0;
        var client = new StubReplicaClient(_ => new DownloadReplicaPageResponse
        {
            NextPageToken = ++next < 2 ? $"page-{next}" : string.Empty
        });

        var pages = new List<DownloadReplicaPageResponse>();
        await foreach (var page in client.DownloadReplicaPagesAsync(
            new DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0, MaxPages = 2 }))
        {
            pages.Add(page);
        }

        Assert.Equal(2, pages.Count);
    }

    [Fact]
    public void DownloadReplicaPagesAsync_NonPositiveMaxPages_ThrowsArgumentOutOfRangeException()
    {
        var client = new StubReplicaClient(_ => new DownloadReplicaPageResponse());
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            client.DownloadReplicaPagesAsync(new DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0, MaxPages = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            client.DownloadReplicaPagesAsync(new DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0, MaxPages = -5 }));
    }

    [Fact]
    public async Task WaitForTerminalAsync_PollsUntilSuccessful()
    {
        var states = new Queue<HonuaProcessJobStatus>(
        [
            new HonuaProcessJobStatus { JobId = "job-1", Status = "accepted" },
            new HonuaProcessJobStatus { JobId = "job-1", Status = "running", Progress = 50 },
            new HonuaProcessJobStatus { JobId = "job-1", Status = "successful", Progress = 100 }
        ]);
        var client = new StubProcessGrpcClient(_ => states.Dequeue());

        var terminal = await client.WaitForTerminalAsync(
            "job-1",
            new HonuaProcessWaitOptions
            {
                Timeout = TimeSpan.FromSeconds(5),
                PollingInterval = TimeSpan.FromMilliseconds(5)
            });

        Assert.Equal("successful", terminal.Status);
        Assert.Equal(100, terminal.Progress);
    }

    [Theory]
    [InlineData("another-job", "running")]
    [InlineData("job-1", "sleeping")]
    public async Task WaitForTerminalAsync_AnswerThatBreaksTheContract_IsAnInvalidResponse(string jobId, string status)
    {
        var client = new StubProcessGrpcClient(_ => new HonuaProcessJobStatus { JobId = jobId, Status = status });

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => client.WaitForTerminalAsync("job-1", TimeSpan.FromSeconds(5)));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureReceipt!.Kind);
        Assert.False(failure.FailureReceipt.Retryable);
    }

    [Fact]
    public async Task WaitForTerminalAsync_ThrowsHonuaGrpcException_OnFailedOrTimedOutJob()
    {
        var failingClient = new StubProcessGrpcClient(_ => new HonuaProcessJobStatus
        {
            JobId = "job-fail",
            Status = "failed",
            Message = "geometry invalid"
        });

        var failedEx = await Assert.ThrowsAsync<HonuaGrpcException>(
            () => failingClient.WaitForTerminalAsync("job-fail", TimeSpan.FromSeconds(5)));
        Assert.Equal(StatusCode.FailedPrecondition, failedEx.StatusCode);
        Assert.Contains("geometry invalid", failedEx.Message, StringComparison.Ordinal);

        var slowClient = new StubProcessGrpcClient(_ => new HonuaProcessJobStatus
        {
            JobId = "job-slow",
            Status = "running"
        });

        var timeoutEx = await Assert.ThrowsAsync<HonuaGrpcException>(
            () => slowClient.WaitForTerminalAsync(
                "job-slow",
                new HonuaProcessWaitOptions
                {
                    Timeout = TimeSpan.FromMilliseconds(40),
                    PollingInterval = TimeSpan.FromMilliseconds(15)
                }));
        Assert.Equal(StatusCode.DeadlineExceeded, timeoutEx.StatusCode);
        Assert.True(timeoutEx.FailureReceipt!.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task WaitForTerminalAsync_NormalizesInFlightGrpcCancelledOnDeadline_AndPreservesCallerCancellation()
    {
        var deadlineClient = new CancellingProcessGrpcClient();
        var deadlineEx = await Assert.ThrowsAsync<HonuaGrpcException>(
            () => deadlineClient.WaitForTerminalAsync(
                "job-inflight",
                new HonuaProcessWaitOptions
                {
                    Timeout = TimeSpan.FromMilliseconds(35),
                    PollingInterval = TimeSpan.FromMilliseconds(10)
                }));
        Assert.Equal(StatusCode.DeadlineExceeded, deadlineEx.StatusCode);

        using var callerCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(35));
        var callerEx = await Assert.ThrowsAsync<HonuaGrpcException>(
            () => deadlineClient.WaitForTerminalAsync(
                "job-caller",
                new HonuaProcessWaitOptions
                {
                    Timeout = TimeSpan.FromSeconds(5),
                    PollingInterval = TimeSpan.FromMilliseconds(10)
                },
                callerCts.Token));
        Assert.Equal(StatusCode.Cancelled, callerEx.StatusCode);
    }

    private sealed class CancellingProcessGrpcClient : IHonuaProcessGrpcClient
    {
        public Task<HonuaProcessPlanValidationResult> ValidatePlanAsync(HonuaAnalysisPlan plan, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HonuaProcessDryRunResult> DryRunPlanAsync(HonuaAnalysisPlan plan, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HonuaProcessExecutionOutcome> ExecutePlanAsync(HonuaAnalysisPlan plan, HonuaProcessExecutionContext? context = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public IAsyncEnumerable<HonuaProcessExecutionEvent> ExecutePlanStreamAsync(HonuaAnalysisPlan plan, HonuaProcessExecutionContext? context = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HonuaProcessJobStatus> SubmitJobAsync(HonuaAnalysisPlan plan, HonuaProcessExecutionContext? context = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async Task<HonuaProcessJobStatus> GetJobAsync(string jobId, CancellationToken cancellationToken = default)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new InvalidOperationException("Unreachable");
            }
            catch (OperationCanceledException ex)
            {
                throw new HonuaGrpcException(StatusCode.Cancelled, "Call cancelled", ex);
            }
        }

        public Task<HonuaProcessExecutionOutcome> GetJobResultAsync(string jobId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HonuaProcessJobStatus> CancelJobAsync(string jobId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    private sealed class StubReplicaClient(
        Func<DownloadReplicaPageRequest, DownloadReplicaPageResponse> responder) : IFeatureReplicaPageClient
    {
        public Task<DownloadReplicaPageResponse> DownloadReplicaPageAsync(
            DownloadReplicaPageRequest request,
            CancellationToken cancellationToken = default)
            => Task.FromResult(responder(request));
    }

    private sealed class StubProcessGrpcClient(
        Func<string, HonuaProcessJobStatus> responder) : IHonuaProcessGrpcClient
    {
        public Task<HonuaProcessPlanValidationResult> ValidatePlanAsync(HonuaAnalysisPlan plan, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HonuaProcessDryRunResult> DryRunPlanAsync(HonuaAnalysisPlan plan, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HonuaProcessExecutionOutcome> ExecutePlanAsync(HonuaAnalysisPlan plan, HonuaProcessExecutionContext? context = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public IAsyncEnumerable<HonuaProcessExecutionEvent> ExecutePlanStreamAsync(HonuaAnalysisPlan plan, HonuaProcessExecutionContext? context = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HonuaProcessJobStatus> SubmitJobAsync(HonuaAnalysisPlan plan, HonuaProcessExecutionContext? context = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HonuaProcessJobStatus> GetJobAsync(string jobId, CancellationToken cancellationToken = default)
            => Task.FromResult(responder(jobId));

        public Task<HonuaProcessExecutionOutcome> GetJobResultAsync(string jobId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HonuaProcessJobStatus> CancelJobAsync(string jobId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
