using Honua.Sdk.Abstractions;
using static Honua.Sdk.Scenes.Tests.SceneContractTestHelpers;

namespace Honua.Sdk.Scenes.Tests;

public sealed class SceneResolutionAnswerTests
{
    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("""{"endpoints":[],"capabilities":["3d-tiles"]}""")]
    [InlineData("""{"error":{"code":404,"message":"No such scene."}}""", "No such scene.")]
    [InlineData("""{"sceneId":"campus","error":{"code":503,"message":"Tiles are being built."}}""", "Tiles are being built.")]
    [InlineData("""{"title":"Not found","status":404,"detail":"No such scene."}""", "No such scene.")]
    public async Task ResolveSceneAsync_AnswerWithoutAScene_Fails(string body, string reason = "names neither a scene nor an endpoint")
    {
        var client = CreateClient(new RecordingHandler((_, _) => Task.FromResult(JsonResponse(body))));

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => client.ResolveSceneAsync("campus"));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        Assert.Contains("campus", failure.Message, StringComparison.Ordinal);
        Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"tilesetUrl":"/scenes/campus/tileset.json"}""")]
    [InlineData("""{"sceneId":"campus","error":null,"endpoints":[]}""")]
    public async Task ResolveSceneAsync_AnswerThatNamesTheSceneOrAnEndpoint_Succeeds(string body)
    {
        var client = CreateClient(new RecordingHandler((_, _) => Task.FromResult(JsonResponse(body))));

        Assert.Equal("campus", (await client.ResolveSceneAsync("campus")).SceneId);
    }
}
