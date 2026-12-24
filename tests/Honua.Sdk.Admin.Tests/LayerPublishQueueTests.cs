// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;

namespace Honua.Sdk.Admin.Tests;

public sealed class LayerPublishQueueTests
{
    private const string ConnectionId = "11111111-1111-1111-1111-111111111111";
    private const string LayersPath = $"/api/v1/admin/connections/{ConnectionId}/layers/";
    private const string JobPath = $"/api/v1/admin/connections/{ConnectionId}/layers/jobs/job-1";

    private static readonly PublishLayerRequest LargeTable = new()
    {
        Schema = "public",
        Table = "parcels",
        LayerName = "parcels",
        ServiceName = "county",
        PollOptions = new DatasetJobPollOptions { PollInterval = TimeSpan.FromMilliseconds(1), Timeout = TimeSpan.FromSeconds(10) },
    };

    [Fact]
    public async Task PublishLayerAsync_QueuedJobCompletes_ReturnsPublishedLayerByStorageId()
    {
        var jobReads = 0;
        var client = TestHelpers.CreateClient(request => Task.FromResult(request.Method == HttpMethod.Post
            ? Accepted(JobPath)
            : request.RequestUri!.AbsolutePath switch
            {
                JobPath => Interlocked.Increment(ref jobReads) == 1
                    ? Job("Processing")
                    : Job("Completed", storageLayerId: 7),
                LayersPath => LayerPage(Layer(storageLayerId: 3, serviceLayerIndex: 1), Layer(storageLayerId: 7, serviceLayerIndex: 0)),
                _ => TestHelpers.CreateErrorResponse(HttpStatusCode.NotFound, request.RequestUri.PathAndQuery),
            }));

        var layer = await client.PublishLayerAsync(ConnectionId, LargeTable);

        Assert.Equal(7, layer.LayerId);
        Assert.Equal(0, layer.ServiceLayerIndex);
        Assert.Equal("parcels", layer.LayerName);
        Assert.Equal(2, jobReads);
    }

    [Theory]
    [InlineData("Failed")]
    [InlineData("Cancelled")]
    public async Task PublishLayerAsync_QueuedJobDoesNotComplete_Throws(string status)
    {
        var client = TestHelpers.CreateClient(request => Task.FromResult(request.Method == HttpMethod.Post
            ? Accepted(JobPath)
            : Job(status, errorMessage: status == "Failed" ? "Geometry column is missing." : null)));

        var error = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.PublishLayerAsync(ConnectionId, LargeTable));

        Assert.Contains(status == "Failed" ? "Geometry column is missing." : "Cancelled", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PublishLayerAsync_CrossOriginStatusUrl_ThrowsWithoutPolling()
    {
        var requests = 0;
        var client = TestHelpers.CreateClient(_ =>
        {
            Interlocked.Increment(ref requests);
            return Task.FromResult(Accepted("https://elsewhere.example/jobs/job-1"));
        });

        await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.PublishLayerAsync(ConnectionId, LargeTable));
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task PublishLayerAsync_InvalidPollOptions_ThrowsBeforePublishing()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("HTTP should not be called."));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.PublishLayerAsync(
            ConnectionId, LargeTable with { PollOptions = new DatasetJobPollOptions { PollInterval = TimeSpan.Zero } }));
    }

    [Fact]
    public async Task PublishLayerAsync_SuccessWithoutLayer_Throws()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateJsonResponse(new { }, HttpStatusCode.Created)));

        await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.PublishLayerAsync(ConnectionId, LargeTable));
    }

    [Fact]
    public async Task PublishLayerAsync_SynchronousPublish_ReadsServiceLayerIndex()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(
            TestHelpers.CreateJsonResponse(Layer(storageLayerId: 7, serviceLayerIndex: 0), HttpStatusCode.Created)));

        var layer = await client.PublishLayerAsync(ConnectionId, LargeTable);

        Assert.Equal(7, layer.StorageLayerId);
        Assert.Equal(0, layer.ServiceLayerIndex);
    }

    [Fact]
    public async Task GetLayerPublishJobAsync_ReadsJobStatus()
    {
        var client = TestHelpers.CreateClient(request =>
        {
            Assert.Equal(JobPath, request.RequestUri!.AbsolutePath);
            return Task.FromResult(Job("Processing"));
        });

        var job = await client.GetLayerPublishJobAsync(ConnectionId, "job-1");

        Assert.Equal(LayerPublishJobState.Processing, job.Status);
        Assert.False(job.IsTerminal);
        Assert.Equal(25_000, job.RowsTotal);
    }

    private static HttpResponseMessage Accepted(string statusUrl) => TestHelpers.CreateJsonResponse(
        new { jobId = "job-1", statusUrl, rowsTotal = 25_000, status = "Queued" },
        HttpStatusCode.Accepted);

    private static HttpResponseMessage Job(string status, int? storageLayerId = null, string? errorMessage = null)
        => TestHelpers.CreateJsonResponse(new
        {
            jobId = "job-1",
            status,
            rowsMaterialized = 10_000,
            rowsTotal = 25_000,
            storageLayerId,
            errorMessage,
        });

    private static HttpResponseMessage LayerPage(params object[] layers)
        => TestHelpers.CreateJsonResponse(new { items = layers, page = 1, pageSize = 100, total = layers.Length });

    private static object Layer(int storageLayerId, int serviceLayerIndex) => new
    {
        storageLayerId,
        layerId = storageLayerId,
        serviceLayerIndex,
        layerName = storageLayerId == 7 ? "parcels" : "roads",
        schema = "public",
        table = "parcels",
        geometryType = "Polygon",
        srid = 4326,
        fieldCount = 4,
        enabled = true,
        serviceName = "county",
    };
}
