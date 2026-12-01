// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class ReplicaSyncClientTests
{
    [Fact]
    public async Task UploadUpdateAsync_UsesManualReviewAndReusesPersistedKey()
    {
        var calls = 0;
        var handler = new StubHttpMessageHandler(async (request, token) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/rest/services/assets/FeatureServer/synchronizeReplica", request.RequestUri!.AbsolutePath);
            var form = ParseForm(await request.Content!.ReadAsStringAsync(token));
            Assert.Equal("replica-a", form["replicaID"]);
            Assert.Equal("upload", form["syncDirection"]);
            Assert.Equal("manualReview", form["conflictHandling"]);
            Assert.Equal("pending-edit-1", form["editsUploadID"]);
            Assert.Equal("json", form["f"]);
            using var edits = JsonDocument.Parse(form["edits"]);
            var layer = edits.RootElement[0];
            Assert.Equal(17, layer.GetProperty("id").GetInt32());
            var update = layer.GetProperty("updates")[0];
            var attributes = update.GetProperty("attributes");
            Assert.Equal(4294967296L, attributes.GetProperty("objectid").GetInt64());
            Assert.Equal("Pump 2", attributes.GetProperty("name").GetString());
            Assert.Equal(2, attributes.EnumerateObject().Count());
            Assert.Equal(3, update.GetProperty("geometry").GetProperty("x").GetInt32());
            calls++;
            return JsonResponse("""{"success":true,"appliedUpdates":1}""");
        });
        IReplicaUpdateClient client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });
        using var data = JsonDocument.Parse("""{"name":"Pump 2","OBJECTID":4294967296,"geometry":{"x":3,"y":4}}""");
        var feature = new FeatureEditFeature
        {
            ObjectId = 4294967296L,
            Attributes = new Dictionary<string, JsonElement>
            {
                ["name"] = data.RootElement.GetProperty("name"),
                ["OBJECTID"] = data.RootElement.GetProperty("OBJECTID"),
            },
            Geometry = data.RootElement.GetProperty("geometry"),
        };
        var request = MakeUpdate(feature);

        Assert.Null((await client.UploadUpdateAsync(request)).ConflictId);
        Assert.Null((await client.UploadUpdateAsync(request)).ConflictId);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task UploadUpdateAsync_WithheldUpdateReturnsDurableConflictId()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(
            """{"success":true,"appliedUpdates":0,"conflicts":[{"layerId":17,"objectId":4294967296,"applied":false,"conflictId":"conflict-b"}]}""")));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var result = await client.UploadUpdateAsync(MakeUpdate(new FeatureEditFeature { ObjectId = 4294967296L }));

        Assert.Equal("conflict-b", result.ConflictId);
    }

    [Theory]
    [InlineData("""{"success":true}""")]
    [InlineData("""{"success":false,"appliedUpdates":1}""")]
    [InlineData("""{"success":true,"appliedUpdates":0,"conflicts":[]}""")]
    [InlineData("""{"success":true,"appliedUpdates":0,"conflicts":[{"layerId":18,"objectId":2,"applied":false,"conflictId":"other"}]}""")]
    [InlineData("""{"success":true,"appliedUpdates":0,"conflicts":[{"layerId":17,"objectId":3,"applied":false,"conflictId":"other"}]}""")]
    [InlineData("""{"success":true,"appliedUpdates":0,"conflicts":[{"layerId":17,"objectId":2,"applied":false}]}""")]
    [InlineData("""{"success":true,"appliedUpdates":1,"conflicts":[{}]}""")]
    public async Task UploadUpdateAsync_RejectsUnconfirmedOutcome(string response)
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(response)));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        await Assert.ThrowsAsync<ReplicaSyncException>(() => client.UploadUpdateAsync(MakeUpdate(new FeatureEditFeature { ObjectId = 2 })));
    }

    [Fact]
    public async Task UploadUpdateAsync_RejectsObjectIdMismatchBeforeSending()
    {
        var handler = new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("No request expected."));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });
        using var data = JsonDocument.Parse("10");
        var feature = new FeatureEditFeature
        {
            ObjectId = 2,
            Attributes = new Dictionary<string, JsonElement> { ["OBJECTID"] = data.RootElement },
        };

        await Assert.ThrowsAsync<ArgumentException>(() => client.UploadUpdateAsync(MakeUpdate(feature)));
    }

    private static ReplicaUpdateRequest MakeUpdate(FeatureEditFeature feature) => new()
    {
        ServiceId = "assets",
        ReplicaId = "replica-a",
        LayerId = 17,
        UploadId = "pending-edit-1",
        Feature = feature,
    };
}
