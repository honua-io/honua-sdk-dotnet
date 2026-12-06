// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class ReplicaSyncClientTests
{
    [Fact]
    public async Task GetConflictReceiptAsync_PendingReceipt_ParsesExpectedFieldsAndEscapesPath()
    {
        Uri? capturedUri = null;
        HttpMethod? capturedMethod = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            capturedMethod = request.Method;
            capturedUri = request.RequestUri;
            return Task.FromResult(JsonResponse(
                """{"conflictId":"conflict/1","replicaID":"replica a","layerId":3,"objectId":42,"status":"pending","resolved":false,"detectedAt":1700000000000}"""));
        });
        IReplicaUpdateClient client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var receipt = await client.GetConflictReceiptAsync(new ReplicaConflictReceiptRequest
        {
            ServiceId = "field assets",
            ReplicaId = "replica a",
            ConflictId = "conflict/1",
        });

        Assert.Equal(HttpMethod.Get, capturedMethod);
        Assert.Equal("/rest/services/field%20assets/FeatureServer/replicas/replica%20a/conflicts/conflict%2F1?f=json", capturedUri!.PathAndQuery);
        Assert.Equal("conflict/1", receipt.ConflictId);
        Assert.Equal("replica a", receipt.ReplicaId);
        Assert.Equal(3, receipt.LayerId);
        Assert.Equal(42L, receipt.ObjectId);
        Assert.Equal(ReplicaConflictReceiptStatus.Pending, receipt.Status);
        Assert.False(receipt.IsResolved);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1700000000000), receipt.DetectedAt);
        Assert.Null(receipt.ResolvedAt);
        Assert.Null(receipt.ResolvedServerGeneration);
    }

    [Fact]
    public async Task GetConflictReceiptAsync_ResolvedReceipt_ParsesTimestampsAndGeneration()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(
            """{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":99,"status":"resolved","resolved":true,"detectedAt":1700000000000,"resolvedAt":1700000005000,"resolvedServerGeneration":17}""")));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var receipt = await client.GetConflictReceiptAsync(MakeConflictReceiptRequest());

        Assert.Equal(ReplicaConflictReceiptStatus.Resolved, receipt.Status);
        Assert.True(receipt.IsResolved);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1700000005000), receipt.ResolvedAt);
        Assert.Equal(17L, receipt.ResolvedServerGeneration);
    }

    [Fact]
    public async Task GetConflictReceiptAsync_ResolvedWithoutNewGenerationAndDeferred_ParseCleanly()
    {
        var responses = new Queue<string>(
        [
            """{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":99,"status":"resolved","resolved":true,"detectedAt":1700000000000,"resolvedAt":1700000005000}""",
            """{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":99,"status":"deferred","resolved":false,"detectedAt":1700000000000}""",
        ]);
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(responses.Dequeue())));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var resolved = await client.GetConflictReceiptAsync(MakeConflictReceiptRequest());
        Assert.True(resolved.IsResolved);
        Assert.Null(resolved.ResolvedServerGeneration);

        var deferred = await client.GetConflictReceiptAsync(MakeConflictReceiptRequest());
        Assert.Equal(ReplicaConflictReceiptStatus.Deferred, deferred.Status);
        Assert.False(deferred.IsResolved);
        Assert.Null(deferred.ResolvedAt);
    }

    [Theory]
    [InlineData("""{"conflictId":"wrong","replicaID":"r-1","layerId":0,"objectId":1,"status":"pending","resolved":false,"detectedAt":1700000000000}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"wrong","layerId":0,"objectId":1,"status":"pending","resolved":false,"detectedAt":1700000000000}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":1,"status":"pending","resolved":true,"detectedAt":1700000000000}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":1,"status":"resolved","resolved":false,"detectedAt":1700000000000}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":1,"status":"unknown","resolved":false,"detectedAt":1700000000000}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"r-1","layerId":-1,"objectId":1,"status":"pending","resolved":false,"detectedAt":1700000000000}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":-1,"status":"pending","resolved":false,"detectedAt":1700000000000}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":1,"status":"pending","resolved":false,"detectedAt":1700000000000,"resolvedAt":1700000005000}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":1,"status":"pending","resolved":false,"detectedAt":1700000000000,"resolvedServerGeneration":9}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":1,"status":"resolved","resolved":true,"detectedAt":1700000000000,"resolvedServerGeneration":-1}""")]
    [InlineData("""{"conflictId":"c-1","replicaID":"r-1","layerId":0,"objectId":1,"status":"pending","status":"resolved","resolved":true,"detectedAt":1700000000000}""")]
    public async Task GetConflictReceiptAsync_MalformedOrMismatchedPayload_ThrowsReplicaSyncException(string body)
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(body)));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        await Assert.ThrowsAsync<ReplicaSyncException>(() => client.GetConflictReceiptAsync(MakeConflictReceiptRequest()));
    }

    [Fact]
    public async Task GetConflictReceiptAsync_HttpAndGeoServicesErrors_PreserveStatusAndCode()
    {
        var httpErrorHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        var httpClient = new ReplicaSyncClient(new HttpClient(httpErrorHandler) { BaseAddress = new Uri("https://api.honua.test") });

        var httpEx = await Assert.ThrowsAsync<ReplicaSyncException>(() => httpClient.GetConflictReceiptAsync(MakeConflictReceiptRequest()));
        Assert.Equal(HttpStatusCode.Unauthorized, httpEx.StatusCode);

        var envelopeHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(JsonResponse("""{"error":{"code":404,"message":"Conflict not found"}}""")));
        var envelopeClient = new ReplicaSyncClient(new HttpClient(envelopeHandler) { BaseAddress = new Uri("https://api.honua.test") });

        var envelopeEx = await Assert.ThrowsAsync<ReplicaSyncException>(() => envelopeClient.GetConflictReceiptAsync(MakeConflictReceiptRequest()));
        Assert.Equal(404, envelopeEx.ServerErrorCode);
    }

    [Fact]
    public async Task GetConflictReceiptAsync_ValidatesRequiredRequestFieldsAndDefaultInterfaceThrows()
    {
        var handler = new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("Unexpected HTTP call."));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        await Assert.ThrowsAsync<ArgumentNullException>(() => client.GetConflictReceiptAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetConflictReceiptAsync(new ReplicaConflictReceiptRequest
        {
            ServiceId = " ",
            ReplicaId = "r-1",
            ConflictId = "c-1",
        }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetConflictReceiptAsync(new ReplicaConflictReceiptRequest
        {
            ServiceId = "assets",
            ReplicaId = " ",
            ConflictId = "c-1",
        }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetConflictReceiptAsync(new ReplicaConflictReceiptRequest
        {
            ServiceId = "assets",
            ReplicaId = "r-1",
            ConflictId = " ",
        }));

        IReplicaUpdateClient minimal = new MinimalReplicaUpdateClient();
        await Assert.ThrowsAsync<NotSupportedException>(() => minimal.GetConflictReceiptAsync(MakeConflictReceiptRequest()));
    }

    private static ReplicaConflictReceiptRequest MakeConflictReceiptRequest() => new()
    {
        ServiceId = "assets",
        ReplicaId = "r-1",
        ConflictId = "c-1",
    };

    private sealed class MinimalReplicaUpdateClient : IReplicaUpdateClient
    {
        public Task<ReplicaFeatureSnapshot> CreateFeatureReplicaAsync(ReplicaFeatureRequest request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<ReplicaUpdateResult> UploadUpdateAsync(ReplicaUpdateRequest request, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
    }
}
