// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;

namespace Honua.Sdk.Admin.Tests;

public sealed class DatasetImportJobTests
{
    private static readonly DatasetJobPollOptions FastPoll = new()
    {
        PollInterval = TimeSpan.FromMilliseconds(5),
        Timeout = TimeSpan.FromSeconds(5),
    };

    [Fact]
    public async Task ImportDatasetAsync_Accepted202_PollsUntilCompletedWhenWaitForCompletionTrue()
    {
        var pollCount = 0;
        var client = TestHelpers.CreateClient(request => RouteAcceptedImportPoll(request, ref pollCount));

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("zip-bytes"));
        var outcome = await client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "big_parcels",
            Content = stream,
            FileName = "big.zip",
            ForceBackground = true,
            PollOptions = FastPoll,
        });

        Assert.True(outcome.IsBackgroundJob);
        Assert.True(outcome.Succeeded);
        Assert.Equal("job-42", outcome.AcceptedJob!.JobId);
        Assert.Equal(DatasetImportStatus.Completed, outcome.JobProgress!.Status);
        Assert.Equal(1200, outcome.JobProgress.FeaturesProcessed);
        Assert.Equal(3, pollCount);
    }

    private static Task<HttpResponseMessage> RouteAcceptedImportPoll(HttpRequestMessage request, ref int pollCount)
    {
        if (request.Method == HttpMethod.Post)
        {
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "job-42",
                message = "File queued for background processing",
                statusUrl = "/api/v1/admin/import/jobs/job-42",
                cancelUrl = "/api/v1/admin/import/jobs/job-42/cancel",
                uploadId = "up-42",
            }, HttpStatusCode.Accepted));
        }

        Assert.Equal("/api/v1/admin/import/jobs/job-42", request.RequestUri!.AbsolutePath);
        var status = pollCount++ switch { 0 => 0, 1 => 1, _ => 2 };
        return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
        {
            jobId = "job-42",
            status,
            featuresProcessed = status == 2 ? 1200 : 300,
            tableName = "big_parcels",
            physicalTableName = status == 2 ? "imported_big_parcels" : null,
            format = "Shapefile",
        }));
    }

    [Fact]
    public async Task ImportDatasetAsync_Accepted202_ReturnsImmediatelyWhenWaitForCompletionFalse()
    {
        var calls = 0;
        var client = TestHelpers.CreateClient(_ =>
        {
            calls++;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "job-async",
                message = "Queued",
                statusUrl = "/api/v1/admin/import/jobs/job-async",
                cancelUrl = "/api/v1/admin/import/jobs/job-async/cancel",
            }, HttpStatusCode.Accepted));
        });

        var outcome = await client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "async_tbl",
            SourceUrl = new Uri("https://data.example/a.geojson"),
            ForceBackground = true,
            WaitForCompletion = false,
        });

        Assert.Equal(1, calls);
        Assert.True(outcome.IsBackgroundJob);
        Assert.False(outcome.Succeeded);
        Assert.Null(outcome.JobProgress);
        Assert.Equal("job-async", outcome.AcceptedJob!.JobId);
    }

    [Theory]
    [InlineData(DatasetImportStatus.Failed, "Geometry column could not be created.")]
    [InlineData(DatasetImportStatus.Failed, null)]
    [InlineData(DatasetImportStatus.Cancelled, null)]
    public async Task ImportDatasetAsync_WaitForCompletion_ThrowsWhenBackgroundJobDoesNotComplete(
        DatasetImportStatus terminalStatus,
        string? errorMessage)
    {
        var client = TestHelpers.CreateClient(request => Task.FromResult(request.Method == HttpMethod.Post
            ? TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "job-fail",
                message = "Queued",
                statusUrl = "/api/v1/admin/import/jobs/job-fail",
                cancelUrl = "/api/v1/admin/import/jobs/job-fail/cancel",
            }, HttpStatusCode.Accepted)
            : TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "job-fail",
                status = (int)terminalStatus,
                tableName = "bad_parcels",
                format = "GeoJson",
                errorMessage,
            })));

        var error = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "bad_parcels",
            SourceUrl = new Uri("https://data.example/bad.geojson"),
            ForceBackground = true,
            WaitForCompletion = true,
            PollOptions = FastPoll,
        }));

        Assert.Equal("ImportDataset", error.Operation);
        Assert.Contains(errorMessage ?? terminalStatus.ToString(), error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportDatasetAsync_WaitForCompletion_ThrowsTargetExistsWhenBackgroundJobReportsTargetExists()
    {
        var client = TestHelpers.CreateClient(request => Task.FromResult(request.Method == HttpMethod.Post
            ? TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "job-exists",
                message = "Queued",
                statusUrl = "/api/v1/admin/import/jobs/job-exists",
                cancelUrl = "/api/v1/admin/import/jobs/job-exists/cancel",
            }, HttpStatusCode.Accepted)
            : TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "job-exists",
                status = (int)DatasetImportStatus.Failed,
                tableName = "existing_parcels",
                format = "GeoJson",
                errorCode = "import.target_exists",
                errorMessage = "Table 'existing_parcels' already exists.",
            })));

        var error = await Assert.ThrowsAsync<DatasetImportTargetExistsException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "existing_parcels",
            SourceUrl = new Uri("https://data.example/existing.geojson"),
            ForceBackground = true,
            WaitForCompletion = true,
            PollOptions = FastPoll,
        }));

        Assert.Null(error.StatusCode);
        Assert.Equal(HonuaFailureKind.Conflict, error.FailureKind);
        Assert.Equal("existing_parcels", error.TableName);
        Assert.Equal("import.target_exists", error.FailureReceipt!.Code);
    }

    [Fact]
    public async Task ImportDatasetAsync_RejectsCrossOriginStatusUrl()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
        {
            jobId = "job-evil",
            message = "Queued",
            statusUrl = "https://evil.example/steal",
            cancelUrl = "/api/v1/admin/import/jobs/job-evil/cancel",
        }, HttpStatusCode.Accepted)));

        await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "tbl",
            SourceUrl = new Uri("https://data.example/a.geojson"),
            PollOptions = FastPoll,
        }));
    }

    [Fact]
    public async Task ListGetWaitCancelImportJobs_UseExpectedRoutesAndEscaping()
    {
        var client = TestHelpers.CreateClient(RouteImportJobRequest);

        var jobs = await client.ListImportJobsAsync();
        Assert.Equal(DatasetImportStatus.Processing, Assert.Single(jobs).Status);

        var progress = await client.WaitForImportJobAsync("j 1", FastPoll);
        Assert.Equal(DatasetImportStatus.Failed, progress.Status);
        Assert.Equal("Corrupt geometry", progress.ErrorMessage);

        var cancel = await client.CancelImportJobAsync("j 1");
        Assert.Equal("j 1", cancel.JobId);
    }

    [Fact]
    public async Task WaitForImportJobAsync_ThrowsTimeoutWhenNeverTerminal()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(new
        {
            jobId = "stuck",
            status = 1,
            tableName = "t1",
            format = "GeoJson",
        })));

        var error = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.WaitForImportJobAsync(
            "stuck",
            new DatasetJobPollOptions { PollInterval = TimeSpan.FromMilliseconds(5), Timeout = TimeSpan.FromMilliseconds(40) }));

        Assert.Equal(HonuaFailureKind.Timeout, error.FailureKind);
        Assert.True(error.WriteMayHaveCommitted);
    }

    private static Task<HttpResponseMessage> RouteImportJobRequest(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (request.Method == HttpMethod.Get && path == "/api/v1/admin/import/jobs")
        {
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                jobs = new[] { new { jobId = "j-1", status = "Processing", tableName = "t1", format = "Csv" } },
            }));
        }

        if (request.Method == HttpMethod.Get && path == "/api/v1/admin/import/jobs/j%201")
        {
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "j 1",
                status = 3,
                tableName = "t1",
                format = "Csv",
                errorMessage = "Corrupt geometry",
            }));
        }

        if (request.Method == HttpMethod.Post && path == "/api/v1/admin/import/jobs/j%201/cancel")
        {
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                jobId = "j 1",
                message = "Import job cancellation requested",
            }));
        }

        throw new InvalidOperationException($"Unexpected request: {request.Method} {path}");
    }
}
