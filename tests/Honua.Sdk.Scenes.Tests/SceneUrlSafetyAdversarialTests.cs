// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Scenes;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Scenes.Tests;

public sealed class SceneUrlSafetyAdversarialTests
{
    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData("//evil.example/tileset.json")]
    [InlineData("https://user:secret@api.honua.test/tileset.json")]
    public async Task GetSceneAsync_RejectsUnsafeTilesetUrl(string rawLocation)
    {
        var json = $$"""
            {
              "id": "scene-1",
              "name": "Scene 1",
              "tilesetUrl": "{{rawLocation}}"
            }
            """;
        using var http = new HttpClient(new StaticJsonHandler(json)) { BaseAddress = new Uri("https://api.honua.test") };
        var client = new HonuaSceneClient(http, Options.Create(new HonuaSceneClientOptions { BaseAddress = new Uri("https://api.honua.test") }));

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetSceneAsync("scene-1"));
        Assert.IsType<FormatException>(ex.InnerException);
    }

    private sealed class StaticJsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
    }
}
