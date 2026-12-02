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
        var handler = WithCurrentRegistration(async (request, token) =>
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
            return JsonResponse("""{"success":true,"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedUpdates":1,"appliedDeletes":0}""");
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
    public async Task UploadUpdateAsync_PersistedFeatureRetainsIdenticalEditsAcrossPropertyOrders()
    {
        var payloads = new List<string>();
        var handler = WithCurrentRegistration(async (request, token) =>
        {
            payloads.Add(ParseForm(await request.Content!.ReadAsStringAsync(token))["edits"]);
            return JsonResponse("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":1}""");
        });
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });
        await UploadSnapshotAsync("""{"attributes":{"ASSET_OID":2,"z":1,"a":{"y":2,"x":1}},"geometry":{"rings":[[1,2]],"spatialReference":{"wkid":4326}}}""");
        await UploadSnapshotAsync("""{"geometry":{"spatialReference":{"wkid":4326},"rings":[[1,2]]},"attributes":{"a":{"x":1,"y":2},"z":1,"asset_oid":2}}""");

        async Task UploadSnapshotAsync(string snapshot)
        {
            using var document = JsonDocument.Parse(snapshot);
            var attributes = document.RootElement.GetProperty("attributes").EnumerateObject();
            var feature = new FeatureEditFeature
            {
                ObjectId = 2,
                Attributes = attributes.ToDictionary(property => property.Name, property => property.Value),
                Geometry = document.RootElement.GetProperty("geometry"),
            };
            await client.UploadUpdateAsync(MakeUpdate(feature, "asset_oid"));
        }

        Assert.Equal(2, payloads.Count);
        Assert.Equal(payloads[0], payloads[1]);
        using var edits = JsonDocument.Parse(payloads[0]);
        var attributesSent = edits.RootElement[0].GetProperty("updates")[0].GetProperty("attributes");
        Assert.Equal(2, attributesSent.GetProperty("asset_oid").GetInt32());
        Assert.False(attributesSent.TryGetProperty("objectid", out _));
    }

    [Fact]
    public async Task UploadUpdateAsync_WithheldUpdateReturnsDurableConflictId()
    {
        var handler = WithCurrentRegistration((_, _) => Task.FromResult(JsonResponse(
            """{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":0,"conflicts":[{"editIndex":0,"layerId":17,"objectId":4294967296,"applied":false,"conflictId":"conflict-b"}]}""")));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var result = await client.UploadUpdateAsync(MakeUpdate(new FeatureEditFeature { ObjectId = 4294967296L }));

        Assert.Equal("conflict-b", result.ConflictId);
    }

    [Theory]
    [InlineData("""{"success":true,"appliedUpdates":1,"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0}""")]
    [InlineData("""{"success":true,"appliedUpdates":1,"replicaID":"replica-a","syncDirection":"upload","appliedDeletes":0}""")]
    [InlineData("""{"success":true,"appliedUpdates":1,"replicaID":"replica-a","appliedAdds":0,"appliedDeletes":0}""")]
    [InlineData("""{"success":true,"appliedUpdates":1,"syncDirection":"upload","appliedAdds":0,"appliedDeletes":0}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true}""")]
    [InlineData("""{"syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":1,"replicaID":"other-replica"}""")]
    [InlineData("""{"replicaID":"replica-a","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":1,"syncDirection":"download"}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedDeletes":0,"success":true,"appliedUpdates":1,"appliedAdds":1}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"success":true,"appliedUpdates":1,"appliedDeletes":1}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"success":true,"appliedUpdates":1,"appliedDeletes":"0"}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":false,"appliedUpdates":1}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":0,"conflicts":[]}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":0,"conflicts":[{"editIndex":0,"layerId":18,"objectId":2,"applied":false,"conflictId":"other"}]}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":0,"conflicts":[{"layerId":17,"objectId":2,"applied":false,"conflictId":"other"}]}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":0,"conflicts":[{"editIndex":"0","layerId":17,"objectId":2,"applied":false,"conflictId":"other"}]}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":0,"conflicts":[{"editIndex":1,"layerId":17,"objectId":2,"applied":false,"conflictId":"other"}]}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":0,"conflicts":[{"editIndex":0,"layerId":17,"objectId":3,"applied":false,"conflictId":"other"}]}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":0,"conflicts":[{"editIndex":0,"layerId":17,"objectId":2,"applied":false}]}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":1,"conflicts":[{}]}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":1,"conflicts":[{}],"conflicts":[]}""")]
    [InlineData("""{"replicaID":"replica-a","syncDirection":"upload","appliedAdds":0,"appliedDeletes":0,"success":true,"appliedUpdates":0,"conflicts":[{"editIndex":0,"layerId":17,"objectId":2,"applied":false,"conflictId":"","conflictId":"conflict-b"}]}""")]
    public async Task UploadUpdateAsync_RejectsUnconfirmedOutcome(string response)
    {
        var handler = WithCurrentRegistration((_, _) => Task.FromResult(JsonResponse(response)));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        await Assert.ThrowsAsync<ReplicaSyncException>(() => client.UploadUpdateAsync(MakeUpdate(new FeatureEditFeature { ObjectId = 2 })));
    }

    [Theory]
    [InlineData("objectid")]
    [InlineData("asset_oid")]
    public async Task UploadUpdateAsync_RejectsObjectIdMismatchBeforeSending(string objectIdField)
    {
        var handler = new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("No request expected."));
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });
        using var data = JsonDocument.Parse("10");
        var feature = new FeatureEditFeature
        {
            ObjectId = 2,
            Attributes = new Dictionary<string, JsonElement> { [objectIdField.ToUpperInvariant()] = data.RootElement },
        };

        await Assert.ThrowsAsync<ArgumentException>(() => client.UploadUpdateAsync(MakeUpdate(feature, objectIdField)));
    }

    [Theory]
    [InlineData("""{"replicaID":"replica-a","syncModel":"perReplica","replicaServerGen":43}""", true)]
    [InlineData("""{"replicaID":"another","syncModel":"perReplica","replicaServerGen":42}""", false)]
    [InlineData("""{"replicaID":"replica-a","syncModel":"perLayer","replicaServerGen":42}""", false)]
    [InlineData("""{"replicaID":"replica-a","syncModel":"perReplica","replicaServerGen":-1}""", false)]
    [InlineData("""{"replicaID":"replica-a","syncModel":"perReplica","replicaServerGen":"43"}""", false)]
    [InlineData("""{"replicaID":"replica-a","syncModel":"perReplica"}""", false)]
    public async Task UploadUpdateAsync_StopsBeforePostingWhenRegistrationChanged(string metadata, bool baselineMismatch)
    {
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Task.FromResult(JsonResponse(metadata));
        });
        var client = new ReplicaSyncClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") });

        var error = await Assert.ThrowsAsync<ReplicaSyncException>(() => client.UploadUpdateAsync(MakeUpdate(new FeatureEditFeature { ObjectId = 2 })));
        Assert.Equal(baselineMismatch, error.IsBaselineMismatch);
    }

    private static StubHttpMessageHandler WithCurrentRegistration(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> upload) =>
        new((request, token) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                Assert.Equal("/rest/services/assets/FeatureServer/replicas/replica-a?f=json", request.RequestUri!.PathAndQuery);
                return Task.FromResult(JsonResponse("""{"replicaID":"replica-a","syncModel":"perReplica","replicaServerGen":42}"""));
            }

            return upload(request, token);
        });

    private static ReplicaUpdateRequest MakeUpdate(FeatureEditFeature feature, string objectIdField = "objectid") => new()
    {
        ServiceId = "assets",
        ReplicaId = "replica-a",
        BaseGeneration = 42,
        LayerId = 17,
        UploadId = "pending-edit-1",
        ObjectIdField = objectIdField,
        Feature = feature,
    };
}
