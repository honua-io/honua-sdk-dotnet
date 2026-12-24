// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Tests.Fixtures;
using Honua.Sdk.GeoServices.VersionManagement;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Tests.VersionManagement;

public sealed class HonuaVersionManagementClientTests
{
    private const string VersionGuidBraced = "{BD3F4817-9A00-41AC-B0CC-58F78DBAE0A1}";
    private const string VersionGuidNormalized = "bd3f4817-9a00-41ac-b0cc-58f78dbae0a1";
    private const string JobId = "33333333-3333-3333-3333-333333333333";

    private const string ServiceInfoJson = """
        {"defaultVersionName":"sde.DEFAULT","defaultVersionGuid":"{BD3F4817-9A00-41AC-B0CC-58F78DBAE0A1}","capabilities":{"supportsConflictDetectionByAttribute":true,"supportsAsyncReconcile":true,"supportsAsyncPost":true}}
        """;

    private const string VersionsJson = """
        {"versions":[{"versionGuid":"{11111111-1111-1111-1111-111111111111}","versionName":"alice.field-edit","owner":"alice","access":"private","status":"active","creationMoment":1700000000000,"modifiedMoment":1700000001000}]}
        """;

    private const string VersionInfosJson = """
        {"success":true,"versions":[{"versionName":"alice.field-edit","versionGuid":"{11111111-1111-1111-1111-111111111111}","creationDate":1700000000000,"modifiedDate":1700000001000,"access":"private"}]}
        """;

    private const string SingleVersionJson = """
        {"versionGuid":"{BD3F4817-9A00-41AC-B0CC-58F78DBAE0A1}","versionName":"sde.DEFAULT","owner":"sde","access":"public","status":"active"}
        """;

    private const string CreatedVersionJson = """
        {"success":true,"versionInfo":{"versionGuid":"{22222222-2222-2222-2222-222222222222}","versionName":"alice.sprint1","owner":"alice","access":"protected","status":"active","description":"Field edits"}}
        """;

    private const string ReconcileConflictJson = """
        {"success":true,"hasConflicts":true,"canPost":false,"autoResolvedCount":1,"posted":false,"appliedChanges":0,"serverGeneration":9,"conflicts":[{"layerId":0,"objectId":101,"conflictType":"attribute","baseAttributes":"{\"status\":\"open\"}","defaultAttributes":"{\"status\":\"review\"}","versionAttributes":"{\"status\":\"closed\"}","fieldDiffs":[{"name":"status","base":"open","default":"review","version":"closed"}]}]}
        """;

    [Fact]
    public async Task GetServiceInfoAndVersionReads_UseExpectedWirePaths()
    {
        var seen = new List<string>();
        var client = CreateClient(request =>
        {
            seen.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(RouteReadPayload(request.RequestUri!.AbsolutePath)));
        });

        var info = await client.GetServiceInfoAsync("parcels");
        var list = await client.ListVersionsAsync("parcels");
        var infos = await client.GetVersionInfosAsync("parcels", ownerFilter: "alice");
        var version = await client.GetVersionAsync("parcels", VersionGuidBraced);

        Assert.Equal("sde.DEFAULT", info.DefaultVersionName);
        Assert.True(info.Capabilities.SupportsAsyncReconcile);
        Assert.Equal("alice.field-edit", Assert.Single(list.Versions).VersionName);
        Assert.True(infos.Success);
        Assert.Equal("sde.DEFAULT", version.VersionName);
        Assert.Equal(
            [
                "GET /rest/services/parcels/VersionManagementServer?f=json",
                "GET /rest/services/parcels/VersionManagementServer/versions?f=json",
                "GET /rest/services/parcels/VersionManagementServer/versionInfos?f=json&ownerFilter=alice",
                $"GET /rest/services/parcels/VersionManagementServer/versions/{VersionGuidNormalized}?f=json",
            ],
            seen);
    }

    [Fact]
    public async Task BaseAddressPathPrefix_IsPreservedOnRequests()
    {
        Uri? captured = null;
        var http = new HttpClient(new MockHttpHandler(request =>
        {
            captured = request.RequestUri;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(ServiceInfoJson));
        }))
        {
            BaseAddress = new Uri("https://gis.example.com/gis"),
        };

        var client = new HonuaVersionManagementClient(http);
        await client.GetServiceInfoAsync("parcels");

        Assert.Equal("https://gis.example.com/gis/rest/services/parcels/VersionManagementServer?f=json", captured?.AbsoluteUri);
    }

    [Fact]
    public async Task CreateAlterAndDeleteVersion_SendExpectedFormParameters()
    {
        var forms = new List<(string Path, string Body)>();
        var client = CreateClient(async request =>
        {
            forms.Add((request.RequestUri!.AbsolutePath, await request.Content!.ReadAsStringAsync()));
            var json = request.RequestUri.AbsolutePath.EndsWith("/create", StringComparison.Ordinal)
                ? CreatedVersionJson
                : """{"success":true,"moment":42}""";
            return TestHelpers.CreateRawJsonResponse(json);
        });

        var target = new VersionTarget("parcels", VersionGuidBraced);
        var created = await client.CreateVersionAsync("parcels", new CreateVersionRequest
        {
            VersionName = "sprint1",
            AccessPermission = VersionAccessLevel.Protected,
            Description = "Field edits",
        });
        var altered = await client.AlterVersionAsync(target, new AlterVersionRequest
        {
            VersionName = "sprint1-renamed",
            AccessPermission = VersionAccessLevel.Public,
            Description = "Updated",
        });
        var deletedByGuid = await client.DeleteVersionAsync("parcels", VersionGuidBraced);
        var deletedByName = await client.DeleteVersionByNameAsync("parcels", "alice.sprint1-renamed");

        Assert.Equal("alice.sprint1", created.VersionInfo.VersionName);
        Assert.Equal(42, altered.Moment);
        Assert.True(deletedByGuid.Success);
        Assert.True(deletedByName.Success);
        Assert.Contains("accessPermission=protected", forms[0].Body);
        Assert.Contains("accessPermission=public", forms[1].Body);
        Assert.Equal($"/rest/services/parcels/VersionManagementServer/versions/{VersionGuidNormalized}/delete", forms[2].Path);
        Assert.Contains("versionName=alice.sprint1-renamed", forms[3].Body);
    }

    [Fact]
    public async Task ReconcileInspectResolveAndPost_RoundTripConflictsAndPost()
    {
        var bodies = new List<string?>();
        var client = CreateClient(async request =>
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            bodies.Add(body);
            return RouteLifecycleResponse(request.RequestUri!.AbsolutePath, body);
        });

        var target = new VersionTarget("parcels", VersionGuidNormalized);
        var reconciled = await client.ReconcileAsync(target, new ReconcileVersionRequest
        {
            ConflictResolution = VersionReconcilePolicy.VersionWins,
            ConflictDetection = VersionConflictDetection.ByAttribute,
            WithPost = true,
        });
        var inspected = await client.InspectConflictsAsync("parcels", VersionGuidNormalized);
        var resolved = await client.ResolveConflictsAsync(target,
        [
            new VersionConflictResolution { LayerId = 0, ObjectId = 101, Choice = VersionConflictResolutionChoice.TakeVersion },
        ]);
        var posted = await client.PostAsync("parcels", VersionGuidNormalized);

        Assert.Equal("status", Assert.Single(reconciled.Conflicts).FieldDiffs[0].Name);
        Assert.True(inspected.HasConflicts);
        Assert.True(resolved.CanPost);
        Assert.Equal(4, posted.AppliedChanges);
        Assert.Contains("conflictResolution=versionWins", bodies[0]!);
        Assert.Contains("withPost=true", bodies[0]!);
        AssertConflictResolutionPayload(bodies[2]!);
    }

    [Fact]
    public async Task AsyncReconcilePostAndJobStatus_ReturnTypedJobHandlesAndRejectWithPost()
    {
        var paths = new List<string>();
        var client = CreateClient(async request =>
        {
            paths.Add(request.RequestUri!.PathAndQuery);
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            return RouteLifecycleResponse(request.RequestUri.AbsolutePath, body);
        });

        var target = new VersionTarget("parcels", VersionGuidNormalized);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.StartReconcileJobAsync(target, new ReconcileVersionRequest { WithPost = true }));

        var reconcileJob = await client.StartReconcileJobAsync(target);
        var postJob = await client.StartPostJobAsync("parcels", VersionGuidNormalized);
        var status = await client.GetJobStatusAsync(target, JobId);

        Assert.False(reconcileJob.IsTerminal);
        Assert.Equal("post", postJob.Kind);
        Assert.True(status.IsTerminal);
        Assert.Equal($"/rest/services/parcels/VersionManagementServer/versions/{VersionGuidNormalized}/jobs/{JobId}?f=json", paths[2]);
    }

    [Fact]
    public async Task ReadAndEditSessions_ManageLifecycleAndRetryAfterFailedStop()
    {
        var actions = new List<string>();
        var failNextStop = true;
        var client = CreateClient(request =>
        {
            var segment = request.RequestUri!.AbsolutePath.Split('/')[^1];
            actions.Add(segment);
            if (segment == "stopEditing" && failNextStop)
            {
                failNextStop = false;
                return Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"error":{"code":503,"message":"Transient failure"}}""", HttpStatusCode.ServiceUnavailable));
            }

            return Task.FromResult(TestHelpers.CreateRawJsonResponse(segment switch
            {
                "reconcile" => """{"success":true,"hasConflicts":false,"canPost":true}""",
                "post" => """{"success":true,"appliedChanges":2,"serverGeneration":15}""",
                _ => """{"success":true,"moment":77}""",
            }));
        });

        await using (var readSession = await client.BeginReadSessionAsync("parcels", VersionGuidNormalized))
        {
            Assert.Equal(77, readSession.Moment);
        }

        VersionEditSession closedEditSession;
        await using (var editSession = await client.BeginEditSessionAsync("parcels", VersionGuidNormalized))
        {
            closedEditSession = editSession;
            Assert.True((await editSession.ReconcileAsync()).CanPost);
            Assert.Equal(2, (await editSession.PostAsync()).AppliedChanges);
            await Assert.ThrowsAsync<HonuaFeatureServerException>(() => editSession.StopAsync());
            Assert.False(editSession.IsClosed);
        }

        Assert.True(closedEditSession.IsClosed);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => closedEditSession.PostAsync());
        Assert.Equal(["startReading", "stopReading", "startEditing", "reconcile", "post", "stopEditing", "stopEditing"], actions);
    }

    [Fact]
    public void AddHonuaVersionManagement_ValidatesOptionsAndResolvesClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaVersionManagement(o =>
        {
            o.BaseAddress = new Uri("https://honua.example.com");
            o.ApiKey = "secret";
        });
        using var provider = services.BuildServiceProvider();
        Assert.IsType<HonuaVersionManagementClient>(provider.GetRequiredService<IHonuaVersionManagementClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaVersionManagement(o => o.BaseAddress = null));
    }

    private static string RouteReadPayload(string path)
    {
        if (path.EndsWith("/VersionManagementServer", StringComparison.Ordinal)) return ServiceInfoJson;
        if (path.EndsWith("/versions", StringComparison.Ordinal)) return VersionsJson;
        if (path.EndsWith("/versionInfos", StringComparison.Ordinal)) return VersionInfosJson;
        return SingleVersionJson;
    }

    private static HttpResponseMessage RouteLifecycleResponse(string path, string? body)
    {
        var isAsync = body?.Contains("async=true", StringComparison.Ordinal) == true;
        if (path.EndsWith("/reconcile", StringComparison.Ordinal))
        {
            return isAsync
                ? TestHelpers.CreateRawJsonResponse($$"""{"success":true,"jobId":"{{JobId}}","kind":"reconcile","status":"pending","statusUrl":"/jobs/{{JobId}}"}""", HttpStatusCode.Accepted)
                : TestHelpers.CreateRawJsonResponse(ReconcileConflictJson);
        }

        if (path.EndsWith("/inspectConflicts", StringComparison.Ordinal))
        {
            return TestHelpers.CreateRawJsonResponse("""{"success":true,"hasConflicts":true,"conflicts":[{"layerId":0,"objectId":101,"conflictType":"attribute"}]}""");
        }

        if (path.EndsWith("/resolveConflicts", StringComparison.Ordinal))
        {
            return TestHelpers.CreateRawJsonResponse("""{"success":true,"resolved":1,"remaining":0,"canPost":true}""");
        }

        if (path.EndsWith("/post", StringComparison.Ordinal))
        {
            return isAsync
                ? TestHelpers.CreateRawJsonResponse($$"""{"success":true,"jobId":"{{JobId}}","kind":"post","status":"running","statusUrl":"/jobs/{{JobId}}"}""", HttpStatusCode.Accepted)
                : TestHelpers.CreateRawJsonResponse("""{"success":true,"appliedChanges":4,"serverGeneration":10,"blockedByConflicts":false}""");
        }

        return TestHelpers.CreateRawJsonResponse($$"""{"success":true,"jobId":"{{JobId}}","kind":"reconcile","status":"succeeded","statusUrl":"/jobs/{{JobId}}","canPost":true}""");
    }

    private static void AssertConflictResolutionPayload(string formBody)
    {
        var form = ParseForm(formBody);
        using var conflictsJson = JsonDocument.Parse(form["conflicts"]);
        Assert.Equal(0, conflictsJson.RootElement[0].GetProperty("layerId").GetInt32());
        Assert.Equal(101, conflictsJson.RootElement[0].GetProperty("objectId").GetInt64());
        Assert.Equal("version", conflictsJson.RootElement[0].GetProperty("choice").GetString());
    }

    private static HonuaVersionManagementClient CreateClient(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        => new(new HttpClient(new MockHttpHandler(handler)) { BaseAddress = new Uri("http://localhost:5000") });

    private static Dictionary<string, string> ParseForm(string formBody)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in formBody.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=', StringComparison.Ordinal);
            var key = Uri.UnescapeDataString((idx >= 0 ? pair[..idx] : pair).Replace('+', ' '));
            var value = idx >= 0 ? Uri.UnescapeDataString(pair[(idx + 1)..].Replace('+', ' ')) : string.Empty;
            result[key] = value;
        }

        return result;
    }
}
