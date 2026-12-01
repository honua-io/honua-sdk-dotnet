// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Scenes.Tests;

internal static class SceneContractTestHelpers
{
    public const string SecretToken = "secret-scene-token-v1-9xQp4Lm8Vz2W";
    public const string RotatedSecretToken = "secret-scene-token-v2-rotated-7yRn";
    public static readonly DateTimeOffset BaseNow = new(2026, 8, 22, 0, 0, 0, TimeSpan.Zero);

    public static HonuaSceneClient CreateClient(HttpMessageHandler handler, HonuaSceneClientOptions? options = null)
    {
        options ??= new HonuaSceneClientOptions
        {
            BaseAddress = new Uri("https://maps.example.test"),
        };

        var authHandler = new Honua.Sdk.Abstractions.Authentication.HonuaAuthHandler<HonuaSceneClientOptions>(options, "scenes", HonuaSceneClientOptions.ValidateBaseAddress)
        {
            InnerHandler = handler,
        };
        var httpClient = new HttpClient(authHandler)
        {
            BaseAddress = options.BaseAddress,
            Timeout = options.Timeout,
        };

        return new HonuaSceneClient(httpClient, options);
    }

    public static async Task<HonuaSceneAssetSession> OpenProtectedSessionAsync(
        HttpMessageHandler assetHandler,
        HonuaSceneAssetSessionOptions? options = null)
    {
        var discoveryHandler = new RecordingHandler((request, _) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json")));
            }

            var envelopeJson = ReadContractFixture("scene-access-envelope.v1.json")
                .Replace("<opaque-token>", SecretToken, StringComparison.Ordinal);
            return Task.FromResult(JsonResponse(envelopeJson));
        });

        var client = CreateClient(discoveryHandler);
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            options ?? new HonuaSceneAssetSessionOptions
            {
                TimeProvider = new MutableTimeProvider(BaseNow),
                AssetInnerHandler = assetHandler,
            });

        await session.EnsureAccessAsync();
        return session;
    }

    public static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    public static HttpResponseMessage RedirectResponse(HttpStatusCode statusCode, Uri location) => new(statusCode)
    {
        Headers = { Location = location },
    };

    public static string ReadContractFixture(string name)
        => File.ReadAllText(Path.Join(AppContext.BaseDirectory, "Fixtures", "Scenes", "Contracts", name));

    internal sealed class MutableTimeProvider(DateTimeOffset initial) : TimeProvider
    {
        private DateTimeOffset _now = initial;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    internal sealed class RecordingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }
}
