// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class ReplicaSyncClientTests
{
    private const string InEntry = """
        "addFeatures":[{"attributes":{"objectid":1}}],"updateFeatures":[{"attributes":{"objectid":2}}],"deleteIds":[3]
        """;

    private const string InFeatures = """
        "features":{"adds":[{"attributes":{"objectid":1}}],"updates":[{"attributes":{"objectid":2}}],"deleteIds":[3]}
        """;

    public static TheoryData<string> DownloadsOfThreeChanges => new()
    {
        $$"""{"serverGen":11,"edits":[{"id":0,{{InEntry}}}]}""",
        $$"""{"replicaServerGen":11,"edits":[{"id":0,{{InFeatures}}}]}""",
        $$"""{"serverGen":11,"replicaServerGen":11,"edits":[{"id":0,{{InEntry}},{{InFeatures}}}]}""",
        $$"""{"serverGen":11,"edits":[{"id":0,"adds":1,"updates":1,"deletes":1,"addFeatures":null,"updateFeatures":null,"deleteIds":null,{{InFeatures}}}]}""",
    };

    [Theory]
    [MemberData(nameof(DownloadsOfThreeChanges))]
    public async Task SynchronizeReplicaAsync_EitherReplyForm_DeliversEachChangeOnce(string reply)
    {
        var result = await ReplyWith(reply).SynchronizeReplicaAsync("assets", "replica");

        Assert.Equal(11, result.ServerGen);
        AssertThreeChanges(result.LayerChanges);
    }

    [Theory]
    [MemberData(nameof(DownloadsOfThreeChanges))]
    [InlineData($$"""{"serverGen":11,"layerChanges":[{"id":0,{{InEntry}}}]}""")]
    [InlineData($$"""{"serverGen":11,"layerChanges":[{"id":0,{{InEntry}}}],"edits":[{"id":0,{{InFeatures}}}]}""")]
    [InlineData($$"""{"serverGen":11,"layerChanges":[{"id":0,"adds":1,"updates":1,"deletes":1}],"edits":[{"id":0,{{InFeatures}}}]}""")]
    [InlineData($$"""{"serverGen":11,"layerChanges":[{"id":0,{{InEntry}}}],"edits":null}""")]
    public async Task ExtractChangesAsync_EitherReplyForm_DeliversEachChangeOnce(string reply)
    {
        var result = await ReplyWith(reply).ExtractChangesAsync("assets", "replica");

        Assert.Equal(11, result.ServerGen);
        AssertThreeChanges(result.LayerChanges);
    }

    [Theory]
    [InlineData("""{"serverGen":11}""")]
    [InlineData("""{"serverGen":11,"edits":{}}""")]
    [InlineData("""{"serverGen":11,"edits":[{"id":0}]}""")]
    [InlineData("""{"serverGen":11,"edits":[{"id":0,"inserted":[{"attributes":{"objectid":1}}]}]}""")]
    [InlineData("""{"serverGen":11,"edits":[{"id":0,"adds":1,"addFeatures":null}]}""")]
    [InlineData("""{"serverGen":11,"edits":[{"id":0,"adds":[{"attributes":{"objectid":1}}]}]}""")]
    [InlineData("""{"serverGen":11,"edits":[{"id":0,"addFeatures":{"features":[{"attributes":{"objectid":1}}]},"deleteIds":[3]}]}""")]
    [InlineData("""{"serverGen":11,"edits":[{"id":0,"features":{"inserted":[{"attributes":{"objectid":1}}]}}]}""")]
    [InlineData("""{"serverGen":11,"edits":[{"id":0,"deleteIds":[3],"features":[{"attributes":{"objectid":1}}]}]}""")]
    [InlineData("""{"serverGen":11,"edits":[{"id":0,"deleteIds":[1,2],"features":{"deleteIds":[1]}}]}""")]
    [InlineData("""{"serverGen":11,"replicaServerGen":12,"edits":[]}""")]
    [InlineData("""{"edits":[]}""")]
    public async Task DownloadedChangesThatCannotBeRead_AreRefused(string reply)
    {
        var client = ReplyWith(reply);

        await Assert.ThrowsAsync<ReplicaSyncException>(() => client.SynchronizeReplicaAsync("assets", "replica"));
        await Assert.ThrowsAsync<ReplicaSyncException>(() => client.ExtractChangesAsync("assets", "replica"));
    }

    [Theory]
    [InlineData("""{"id":0,"adds":0,"updates":0,"deletes":0,"addFeatures":null,"updateFeatures":null,"deleteIds":null}""")]
    [InlineData("""{"id":0,"adds":0,"updates":0,"deletes":0}""")]
    [InlineData("""{"id":0,"features":{}}""")]
    public async Task LayerWithoutChanges_IsReadAsEmpty(string empty)
    {
        var result = await ReplyWith($$"""{"serverGen":11,"edits":[{{empty}}]}""").SynchronizeReplicaAsync("assets", "replica");

        var layer = Assert.Single(result.LayerChanges);
        Assert.Equal((null, null, null), (layer.AddFeaturesJson, layer.UpdateFeaturesJson, layer.DeleteIds));
    }

    [Fact]
    public async Task CountedAddWhoseFeatureIsGoneByNow_IsReadAsEmpty()
    {
        var result = await ReplyWith("""{"serverGen":11,"edits":[{"id":0,"adds":1,"addFeatures":[]}]}""").SynchronizeReplicaAsync("assets", "replica");

        Assert.Empty(Assert.Single(result.LayerChanges).AddFeaturesJson!);
    }

    [Fact]
    public async Task UploadReplyWithoutEdits_IsAccepted()
        => Assert.Empty((await ReplyWith("""{"serverGen":11}""").SynchronizeReplicaAsync("assets", "replica", "upload")).LayerChanges);

    [Fact]
    public async Task Registration_NamesItsGenerationInEitherForm()
    {
        var created = await ReplyWith("""{"replicaID":"r","replicaServerGen":7}""").CreateReplicaAsync("assets", "tablet");
        var snapshot = await ReplyWith("""{"replicaID":"r","replicaServerGen":7,"layers":[{"id":0,"features":[]}]}""").CreateFeatureReplicaAsync(
            new ReplicaFeatureRequest { ServiceId = "assets", ReplicaName = "tablet", LayerId = 0, ObjectIdField = "objectid", ObjectId = 1 });

        Assert.Equal((7, 7), (created.ServerGen, snapshot.ServerGen));
    }

    private static ReplicaSyncClient ReplyWith(string reply)
        => new(new HttpClient(new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(reply)))) { BaseAddress = new Uri("https://api.honua.test") });

    private static void AssertThreeChanges(IReadOnlyList<LayerChangeSet> layers)
    {
        var layer = Assert.Single(layers);
        Assert.Equal(["""{"attributes":{"objectid":1}}"""], layer.AddFeaturesJson!);
        Assert.Equal(["""{"attributes":{"objectid":2}}"""], layer.UpdateFeaturesJson!);
        Assert.Equal([3L], layer.DeleteIds!);
    }
}
