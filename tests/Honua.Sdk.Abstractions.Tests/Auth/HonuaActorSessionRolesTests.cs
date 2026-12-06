// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Auth;
using Xunit;

namespace Honua.Sdk.Abstractions.Tests.Auth;

public sealed class HonuaActorSessionRolesTests
{
    [Fact]
    public async Task GetSessionAsync_StringArrayRoles_ParsesOrderedRoles()
    {
        var session = await ReadSessionAsync("""{"actorId":"user:alice","roles":["admin","field-editor","viewer"]}""");

        Assert.Equal(["admin", "field-editor", "viewer"], session.Roles);
    }

    [Theory]
    [InlineData("""{"actorId":"user:alice","roles":"admin, field-editor, viewer"}""")]
    [InlineData("""{"actorId":"user:alice","roles":"admin field-editor viewer"}""")]
    [InlineData("""{"actorId":"user:alice","role":"admin,field-editor viewer"}""")]
    public async Task GetSessionAsync_DelimitedRoleStrings_SplitsCommaAndWhitespace(string payload)
    {
        var session = await ReadSessionAsync(payload);

        Assert.Equal(["admin", "field-editor", "viewer"], session.Roles);
    }

    [Fact]
    public async Task GetSessionAsync_GroupsAndNestedClaims_ExtractsFallbackRoles()
    {
        var payload = """
            {
              "actorId": "user:alice",
              "groups": ["Field Inspectors", "ops"],
              "claims": {
                "http://schemas.microsoft.com/ws/2008/06/identity/claims/role": ["supervisor"],
                "realm_access": { "roles": ["realm-editor"] }
              }
            }
            """;

        var session = await ReadSessionAsync(payload);

        Assert.Equal(["Field Inspectors", "ops", "supervisor", "realm-editor"], session.Roles);
    }

    [Fact]
    public async Task GetSessionAsync_DuplicateRolesAcrossClaims_DeduplicatesPreservingOrder()
    {
        var payload = """
            {
              "actorId": "user:alice",
              "roles": ["admin", "editor", "admin"],
              "role": "editor viewer",
              "groups": ["viewer", "field-ops"]
            }
            """;

        var session = await ReadSessionAsync(payload);

        Assert.Equal(["admin", "editor", "viewer", "field-ops"], session.Roles);
    }

    [Theory]
    [InlineData("""{"actorId":"user:alice"}""")]
    [InlineData("""{"actorId":"user:alice","roles":[]}""")]
    [InlineData("""{"actorId":"user:alice","roles":null}""")]
    [InlineData("""{"actorId":"user:alice","roles":"   "}""")]
    [InlineData("""{"actorId":"user:alice","groups":{"count":2}}""")]
    public async Task GetSessionAsync_EmptyOrMissingRoles_ReturnsEmptyList(string payload)
    {
        var session = await ReadSessionAsync(payload);

        Assert.Empty(session.Roles);
    }

    [Fact]
    public void SourceGeneratedContext_RoundTripsSessionWithRolesAndValueEquality()
    {
        var session = new HonuaAuthenticatedActorSession
        {
            ActorId = "user:bob",
            PersonalActorId = "personal-99",
            Roles = ["admin", "editor"],
        };
        var json = JsonSerializer.Serialize(session, HonuaActorSessionJsonContext.Default.HonuaAuthenticatedActorSession);
        var roundTrip = JsonSerializer.Deserialize(json, HonuaActorSessionJsonContext.Default.HonuaAuthenticatedActorSession);

        Assert.Equal(session, roundTrip);
        Assert.Equal(session.GetHashCode(), roundTrip!.GetHashCode());
        Assert.Equal(["admin", "editor"], roundTrip.Roles);
    }

    private static async Task<HonuaAuthenticatedActorSession> ReadSessionAsync(string payload)
    {
        using var handler = new StubHandler(payload);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);
        return await client.GetSessionAsync();
    }

    private sealed class StubHandler(string payload) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(CreateJsonResponse(payload));
    }

    private static HttpResponseMessage CreateJsonResponse(string payload) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(payload, Encoding.UTF8, "application/json"),
    };
}
