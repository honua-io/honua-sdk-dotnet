// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using System.Text;
using Honua.Sdk.Abstractions.Console.Share;
using Honua.Sdk.ConsoleShare.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.ConsoleShare.Tests;

public sealed class HonuaConsoleShareClientTests
{
    [Fact]
    public async Task GetShareAsync_ReadsTheShareOfTheContent()
    {
        var server = new ScriptedServer(ReadFixture("share-detail.v1.json"));

        var share = await server.Client.GetShareAsync("map-7f3c");

        Assert.Equal("GET /api/v1/console/content/map-7f3c/share", server.Request);
        Assert.Equal("map-7f3c", share.ItemId);
        Assert.Equal(HonuaConsoleContentKind.Map, share.ItemType);
        Assert.Equal(HonuaConsoleShareAccessTier.PublicLink, share.AccessTier);
        Assert.Equal(HonuaEmbedAudience.Content, share.EmbedAudience);
        Assert.Equal(["view", "share", "embed"], share.CallerPermissions);
        var link = Assert.Single(share.PublicLinks);
        Assert.Equal("link-9a21", link.TokenId);
        Assert.Null(link.Token);
    }

    [Fact]
    public async Task GetShareAsync_WithoutAnAccessTier_DoesNotReportPrivate()
    {
        var server = new ScriptedServer("""{"success":true,"data":{"itemId":"map-1","itemName":"roads"}}""");

        var share = await server.Client.GetShareAsync("map-1");

        Assert.Equal(HonuaConsoleShareAccessTier.Unknown, share.AccessTier);
    }

    [Fact]
    public async Task UpdateAccessAsync_SendsTheAccessTier()
    {
        var server = new ScriptedServer(ReadFixture("share-detail.v1.json"));

        var share = await server.Client.UpdateAccessAsync(
            "map-7f3c", new HonuaShareAccessUpdate { AccessTier = HonuaConsoleShareAccessTier.PublicLink });

        Assert.Equal("PUT /api/v1/console/content/map-7f3c/share/access", server.Request);
        Assert.Equal("""{"accessTier":"public-link","allowDependencyConflicts":false}""", server.Body);
        Assert.Equal(HonuaConsoleShareAccessTier.PublicLink, share.AccessTier);
    }

    [Fact]
    public async Task UpdateAccessAsync_UnknownTier_ThrowsBeforeSending()
    {
        var server = new ScriptedServer("{}");

        await Assert.ThrowsAsync<ArgumentException>(() => server.Client.UpdateAccessAsync(
            "map-7f3c", new HonuaShareAccessUpdate { AccessTier = HonuaConsoleShareAccessTier.Unknown }));

        Assert.Null(server.Request);
    }

    [Fact]
    public async Task UpdateAccessAsync_BlockedByADependency_KeepsTheServersReasonAndConflicts()
    {
        var server = new ScriptedServer(
            """{"success":false,"message":"Dependency closure is not shareable by the target audience.","data":{"conflicts":[{"itemId":"layer-1"}]}}""",
            HttpStatusCode.Conflict);

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => server.Client.UpdateAccessAsync(
            "map-7f3c", new HonuaShareAccessUpdate { AccessTier = HonuaConsoleShareAccessTier.PublicIndexed }));

        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
        Assert.Contains("not shareable", ex.Message, StringComparison.Ordinal);
        Assert.Contains("layer-1", ex.ResponseBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetDependencyClosureAsync_ReadsBlockingDependencies()
    {
        var server = new ScriptedServer(
            """
            {"success":true,"data":{"itemId":"map-7f3c","targetTier":"public-indexed","isCompatible":false,
             "conflicts":[{"itemId":"layer-1","itemType":"layer","itemName":"roads","blockingReason":"The Layer is private."}]}}
            """);

        var closure = await server.Client.GetDependencyClosureAsync("map-7f3c", HonuaConsoleShareAccessTier.PublicIndexed);

        Assert.Equal("GET /api/v1/console/content/map-7f3c/share/dependencies?targetTier=public-indexed", server.Request);
        Assert.False(closure.IsCompatible);
        var conflict = Assert.Single(closure.Conflicts);
        Assert.Equal(HonuaConsoleContentKind.Layer, conflict.ItemType);
        Assert.Equal("The Layer is private.", conflict.BlockingReason);
    }

    [Fact]
    public async Task ListPublicLinksAsync_ReadsEveryLink()
    {
        var server = new ScriptedServer(
            """{"success":true,"data":{"itemId":"map-7f3c","tokens":[{"tokenId":"a","itemId":"map-7f3c"},{"tokenId":"b","itemId":"map-7f3c","isExpired":true}]}}""");

        var links = await server.Client.ListPublicLinksAsync("map-7f3c");

        Assert.Equal("GET /api/v1/console/content/map-7f3c/share/link", server.Request);
        Assert.Equal(["a", "b"], links.Select(link => link.TokenId));
        Assert.True(links[1].IsExpired);
    }

    [Fact]
    public async Task CreatePublicLinkAsync_ReturnsTheSecretToken()
    {
        var server = new ScriptedServer(
            """{"success":true,"data":{"tokenId":"link-1","token":"secret","itemId":"map-7f3c","createdAt":"2026-05-24T18:00:00Z"}}""");

        var link = await server.Client.CreatePublicLinkAsync(
            "map-7f3c", new HonuaPublicLinkRequest { ExpiresAt = new DateTimeOffset(2026, 6, 24, 18, 0, 0, TimeSpan.Zero) });

        Assert.Equal("POST /api/v1/console/content/map-7f3c/share/link", server.Request);
        Assert.Equal("""{"expiresAt":"2026-06-24T18:00:00+00:00"}""", server.Body);
        Assert.Equal("secret", link.Token);
    }

    [Fact]
    public async Task CreatePublicLinkAsync_WithoutARequest_SendsAnEmptyObject()
    {
        var server = new ScriptedServer("""{"success":true,"data":{"tokenId":"link-1","itemId":"map-7f3c"}}""");

        await server.Client.CreatePublicLinkAsync("map-7f3c");

        Assert.Equal("{}", server.Body);
    }

    [Fact]
    public async Task RevokePublicLinkAsync_NamesTheLink()
    {
        var server = new ScriptedServer("""{"success":true,"message":"Public-link token revoked."}""");

        await server.Client.RevokePublicLinkAsync("map-7f3c", "link-1");

        Assert.Equal("DELETE /api/v1/console/content/map-7f3c/share/link/link-1", server.Request);
    }

    [Fact]
    public async Task RevokePublicLinkAsync_RefusedWithStatus200_Throws()
    {
        var server = new ScriptedServer("""{"success":false,"message":"The link is protected."}""");

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => server.Client.RevokePublicLinkAsync("map-7f3c", "link-1"));

        Assert.Contains("The link is protected.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateEmbedAsync_SendsTheAudience()
    {
        var server = new ScriptedServer(ReadFixture("share-detail.v1.json"));

        var share = await server.Client.UpdateEmbedAsync(
            "map-7f3c", new HonuaEmbedUpdate { Enabled = true, Audience = HonuaEmbedAudience.Map });

        Assert.Equal("PUT /api/v1/console/content/map-7f3c/share/embed", server.Request);
        Assert.Equal("""{"enabled":true,"audience":"map","allowDependencyConflicts":false}""", server.Body);
        Assert.True(share.EmbedEnabled);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(HonuaEmbedAudience.Unknown)]
    public async Task UpdateEmbedAsync_EnabledWithoutAnAudience_ThrowsBeforeSending(HonuaEmbedAudience? audience)
    {
        var server = new ScriptedServer("{}");

        await Assert.ThrowsAsync<ArgumentException>(() => server.Client.UpdateEmbedAsync(
            "map-7f3c", new HonuaEmbedUpdate { Enabled = true, Audience = audience }));

        Assert.Null(server.Request);
    }

    [Fact]
    public async Task CreateEmbedTokenAsync_ReturnsTheSecretToken()
    {
        var server = new ScriptedServer(
            """{"success":true,"data":{"tokenId":"embed-1","token":"secret","itemId":"map-7f3c","audience":"map","expiresAt":"2026-05-24T19:00:00Z"}}""");

        var token = await server.Client.CreateEmbedTokenAsync(
            "map-7f3c", new HonuaEmbedTokenRequest { Audience = HonuaEmbedAudience.Map, TtlSeconds = 600 });

        Assert.Equal("POST /api/v1/console/content/map-7f3c/share/embed", server.Request);
        Assert.Equal("""{"audience":"map","ttlSeconds":600}""", server.Body);
        Assert.Equal("secret", token.Token);
        Assert.Equal(HonuaEmbedAudience.Map, token.Audience);
    }

    [Fact]
    public async Task GetShareAsync_ForbiddenProblem_ThrowsApiException()
    {
        using var http = CreateHttpClient(_ => JsonResponse(
            """
            {
              "type": "https://honua.io/problems/forbidden",
              "title": "Forbidden",
              "status": 403,
              "detail": "You do not have access to share 'share-7f3c'."
            }
            """,
            HttpStatusCode.Forbidden));
        var client = new HonuaConsoleShareClient(http);

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetShareAsync("share-7f3c"));

        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);
        Assert.Equal("Forbidden", ex.ProblemDetails?.Title);
        Assert.Contains("share-7f3c", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RevokePublicLinkAsync_NotFoundProblem_ThrowsApiException()
    {
        using var http = CreateHttpClient(_ => JsonResponse(
            """
            {
              "type": "https://honua.io/problems/not-found",
              "title": "Not Found",
              "status": 404,
              "detail": "No public link exists for share 'share-missing'."
            }
            """,
            HttpStatusCode.NotFound));
        var client = new HonuaConsoleShareClient(http);

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => client.RevokePublicLinkAsync("share-missing", "link-1"));

        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
        Assert.Equal("Not Found", ex.ProblemDetails?.Title);
    }

    [Fact]
    public async Task GetShareAsync_MalformedSuccessBody_ThrowsContractException()
    {
        using var http = CreateHttpClient(_ => JsonResponse("not-json", HttpStatusCode.OK));
        var client = new HonuaConsoleShareClient(http);

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetShareAsync("share-7f3c"));

        Assert.Equal(HonuaFailureKind.InvalidResponse, ex.FailureKind);
    }

    [Fact]
    public async Task GetShareAsync_BlankShareId_Throws()
    {
        using var http = CreateHttpClient(_ => JsonResponse("{}"));
        var client = new HonuaConsoleShareClient(http);

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetShareAsync("   "));
    }

    [Fact]
    public void AddHonuaConsoleShare_ResolvesClient()
    {
        var timeout = TimeSpan.FromSeconds(42);
        var services = new ServiceCollection();
        services.AddHonuaConsoleShare(options =>
        {
            options.BaseAddress = new Uri("https://localhost:5001");
            options.EnableRetry = false;
            options.Timeout = timeout;
        });

        using var provider = services.BuildServiceProvider();

        Assert.IsType<HonuaConsoleShareClient>(provider.GetRequiredService<IHonuaConsoleShareClient>());
    }

    [Fact]
    public void AddHonuaConsoleShare_InvalidTimeout_Throws()
    {
        var services = new ServiceCollection();

        var ex = Assert.Throws<Honua.Sdk.Abstractions.HonuaConfigurationException>(() =>
            services.AddHonuaConsoleShare(options =>
            {
                options.BaseAddress = new Uri("https://localhost:5001");
                options.Timeout = TimeSpan.FromMilliseconds(10);
            }));

        Assert.Contains("timeout", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static HttpClient CreateHttpClient(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        => new(new MockHttpHandler(handler))
        {
            BaseAddress = new Uri("https://server.example")
        };

    private static Task<HttpResponseMessage> JsonResponse(string json, HttpStatusCode statusCode = HttpStatusCode.OK)
        => Task.FromResult(CreateJsonResponse(json, statusCode));

    private static HttpResponseMessage CreateJsonResponse(string json, HttpStatusCode statusCode)
    {
        var response = new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        return response;
    }

    private static string ReadFixture(string name)
        => File.ReadAllText(Path.Join(FindRepoRoot(), "contracts", "fixtures", "console", name));

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Join(directory.FullName, "Honua.Sdk.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find the honua-sdk-dotnet repository root.");
    }

    private sealed class ScriptedServer
    {
        public ScriptedServer(string reply, HttpStatusCode status = HttpStatusCode.OK)
        {
            Client = new HonuaConsoleShareClient(CreateHttpClient(async request =>
            {
                Request = $"{request.Method} {request.RequestUri!.PathAndQuery}";
                Body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
                return CreateJsonResponse(reply, status);
            }));
        }

        public HonuaConsoleShareClient Client { get; }

        public string? Request { get; private set; }

        public string? Body { get; private set; }
    }
}
