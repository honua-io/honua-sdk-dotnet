// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class ReplicaSyncClientTests
{
    [Fact]
    public async Task CreateFeatureReplicaAsync_ReceivesOnlyRequestedFeatureAtRegistrationGeneration()
    {
        var handler = new StubHttpMessageHandler(async (request, token) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/rest/services/assets/FeatureServer/createReplica", request.RequestUri!.AbsolutePath);
            var form = ParseForm(await request.Content!.ReadAsStringAsync(token));
            Assert.Equal("worker A", form["replicaName"]);
            Assert.Equal("17", form["layers"]);
            using var query = JsonDocument.Parse(form["layerQueries"]);
            var scope = Assert.Single(query.RootElement.EnumerateObject());
            Assert.Equal("17", scope.Name);
            Assert.Equal("useFilter", scope.Value.GetProperty("queryOption").GetString());
            Assert.Equal("ASSET_OID=4294967296", scope.Value.GetProperty("where").GetString());
            return JsonResponse("""{"replicaID":"one","serverGen":42,"layers":[{"id":17,"serverGen":42,"features":[{"attributes":{"asset_oid":4294967296,"name":"Pond"}}]}]}""");
        });
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var snapshot = await client.CreateFeatureReplicaAsync(SnapshotRequest());

        Assert.Equal("one", snapshot.ReplicaId);
        Assert.Equal(42, snapshot.ServerGen);
        Assert.False(snapshot.ExceededTransferLimit);
        using var feature = JsonDocument.Parse(snapshot.FeatureJson!);
        Assert.Equal("Pond", feature.RootElement.GetProperty("attributes").GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("true", "false", true)]
    [InlineData("false", "true", true)]
    [InlineData("false", "false", false)]
    public async Task CreateFeatureReplicaAsync_ReportsEmptyAndTruncatedSnapshots(string overall, string layer, bool truncated)
    {
        var response = $$"""{"replicaID":"one","serverGen":42,"exceededTransferLimit":{{overall}},"layers":[{"id":17,"exceededTransferLimit":{{layer}},"features":[]}]}""";
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(response)));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var snapshot = await client.CreateFeatureReplicaAsync(SnapshotRequest());

        Assert.Null(snapshot.FeatureJson);
        Assert.Equal(truncated, snapshot.ExceededTransferLimit);
    }

    [Theory]
    [InlineData("""{"id":18,"features":[]}""")]
    [InlineData("""{"id":17,"serverGen":41,"features":[]}""")]
    [InlineData("""{"id":17,"features":[{},{}]}""")]
    [InlineData("""{"id":17,"features":[{"attributes":{"ASSET_OID":18}}]}""")]
    [InlineData("""{"id":17,"features":[{"attributes":{"ASSET_OID":4294967296,"asset_oid":4294967296}}]}""")]
    [InlineData("""{"id":17,"exceededTransferLimit":"yes","features":[]}""")]
    public async Task CreateFeatureReplicaAsync_RejectsAmbiguousSnapshots(string layer)
    {
        var response = $$"""{"replicaID":"one","serverGen":42,"layers":[{{layer}}]}""";
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(response)));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        await Assert.ThrowsAsync<ReplicaSyncException>(() => client.CreateFeatureReplicaAsync(SnapshotRequest()));
    }

    [Fact]
    public Task CreateFeatureReplicaAsync_RemovesInvalidRegistration() =>
        AssertInvalidRegistrationCleanupAsync(() => JsonResponse("{}"));

    [Fact]
    public Task CreateFeatureReplicaAsync_PreservesOriginalFailureWhenCleanupFails() =>
        AssertInvalidRegistrationCleanupAsync(() => throw new HttpRequestException("Unavailable"));

    private static async Task AssertInvalidRegistrationCleanupAsync(Func<HttpResponseMessage> cleanupResponse)
    {
        var cleanupRequests = 0;
        var handler = new StubHttpMessageHandler(async (message, token) =>
        {
            if (message.RequestUri!.AbsolutePath.EndsWith("/createReplica", StringComparison.Ordinal))
            {
                return JsonResponse("""{"replicaID":"one","serverGen":42,"layers":[{"id":17,"features":[{"attributes":{"asset_oid":12}}]}]}""");
            }

            Assert.Equal("/rest/services/assets/FeatureServer/unRegisterReplica", message.RequestUri.AbsolutePath);
            Assert.Equal("one", ParseForm(await message.Content!.ReadAsStringAsync(token))["replicaID"]);
            cleanupRequests++;
            return cleanupResponse();
        });
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var error = await Assert.ThrowsAsync<ReplicaSyncException>(() => client.CreateFeatureReplicaAsync(SnapshotRequest()));

        Assert.Contains("unexpected object ID", error.Message);
        Assert.Equal(1, cleanupRequests);
    }

    [Theory]
    [InlineData("""{"replicaID":"one","serverGen":1,"serverGen":2,"layers":[{"id":17,"features":[]}]}""")]
    [InlineData("""{"replicaID":"one","serverGen":1,"syncModel":"perLayer","layers":[{"id":17,"features":[]}]}""")]
    public async Task CreateFeatureReplicaAsync_UnregistersUnambiguousIdForInvalidSnapshot(string response)
    {
        var cleanupRequests = 0;
        var handler = new StubHttpMessageHandler(async (message, token) =>
        {
            if (message.RequestUri!.AbsolutePath.EndsWith("/createReplica", StringComparison.Ordinal))
            {
                return JsonResponse(response);
            }

            Assert.Equal("/rest/services/assets/FeatureServer/unRegisterReplica", message.RequestUri.AbsolutePath);
            Assert.Equal("one", ParseForm(await message.Content!.ReadAsStringAsync(token))["replicaID"]);
            cleanupRequests++;
            return JsonResponse("""{"error":{"code":"unknown","message":"unregister unavailable"}}""");
        });
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var error = await Assert.ThrowsAsync<ReplicaSyncException>(() => client.CreateFeatureReplicaAsync(SnapshotRequest()));

        Assert.Contains("requested replica snapshot", error.Message);
        Assert.Equal(1, cleanupRequests);
    }

    [Fact]
    public async Task CreateFeatureReplicaAsync_AmbiguousReplicaIdCannotBeUnregistered()
    {
        var handler = new StubHttpMessageHandler((message, _) =>
        {
            Assert.Equal("/rest/services/assets/FeatureServer/createReplica", message.RequestUri!.AbsolutePath);
            return Task.FromResult(JsonResponse("""{"replicaID":"first","replicaID":"second"}"""));
        });
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        await Assert.ThrowsAsync<ReplicaSyncException>(() => client.CreateFeatureReplicaAsync(SnapshotRequest()));
    }

    [Fact]
    public async Task CreateFeatureReplicaAsync_RequiresAnUnquotedIdField()
    {
        var handler = new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("No request expected."));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        await Assert.ThrowsAsync<ArgumentException>(() => client.CreateFeatureReplicaAsync(SnapshotRequest("site id")));
    }

    private static ReplicaFeatureRequest SnapshotRequest(string field = "ASSET_OID") => new()
    {
        ServiceId = "assets",
        ReplicaName = "worker A",
        LayerId = 17,
        ObjectIdField = field,
        ObjectId = 4294967296L,
    };
}
