// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions.Auth;
using Honua.Sdk.Field.Tasks;
using Xunit;

namespace Honua.Sdk.Field.Tests;

public sealed class FieldActorSessionClientTests
{
    [Fact]
    public async Task ResolveAsync_ExchangedTokenBehindPrefix_ReturnsCanonicalAndPersonalActors()
    {
        Uri? requested = null;
        string? authHeader = null;
        using var handler = new StubHandler(req =>
        {
            requested = req.RequestUri;
            authHeader = req.Headers.Authorization?.ToString();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"actorId":"portal:worker-7","personalActorId":"indiv-7"}""",
                    Encoding.UTF8,
                    "application/json"),
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://field.example.com/pilot") };
        var fieldClient = new FieldActorSessionClient(http);

        var session = await fieldClient.ResolveAsync("exchanged-token");

        Assert.Equal("https://field.example.com/pilot/api/v1/auth/session", requested?.AbsoluteUri);
        Assert.Equal("Bearer exchanged-token", authHeader);
        Assert.NotNull(session);
        Assert.Equal("portal:worker-7", session!.ActorId);
        Assert.Equal("indiv-7", session.PersonalActorId);
        Assert.True(session.HasPersonalActor);
    }

    [Fact]
    public async Task ResolveAsync_UnavailableOrMalformedEndpoint_ReturnsNullSoIndividualFeaturesAreWithheld()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://field.example.com/pilot") };
        var fieldClient = new FieldActorSessionClient(http);

        var session = await fieldClient.ResolveAsync("exchanged-token");
        var outcome = await fieldClient.GetOutcomeAsync(new HonuaActorSessionRequest { AccessToken = "exchanged-token" });

        Assert.Null(session);
        Assert.Equal(HonuaActorSessionStatus.Unavailable, outcome.Status);
    }

    [Fact]
    public async Task WorkTaskClient_GetActorSessionAsync_UsesSharedActorSessionClient()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"actorId":"user:inspector-1","personalActorId":null}""",
                Encoding.UTF8,
                "application/json"),
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://field.example.com/honua/") };
        var taskClient = new WorkTaskClient(http);

        var session = await taskClient.GetActorSessionAsync();

        Assert.Equal("user:inspector-1", session.ActorId);
        Assert.Null(session.PersonalActorId);
        Assert.False(session.HasPersonalActor);
        Assert.Empty(session.Roles);
    }

    [Fact]
    public async Task ResolveAsync_WithRoleAndGroupClaims_ReturnsNormalizedRoles()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"actorId":"portal:worker-9","personalActorId":"indiv-9","roles":["field.editor"],"groups":["field.editor","crew-west"]}""",
                Encoding.UTF8,
                "application/json"),
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://field.example.com/pilot") };
        var fieldClient = new FieldActorSessionClient(http);

        var session = await fieldClient.ResolveAsync("exchanged-token");

        Assert.NotNull(session);
        Assert.Equal(["field.editor", "crew-west"], session!.Roles);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(send(request));
    }
}
