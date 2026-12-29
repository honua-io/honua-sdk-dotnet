// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Tests.Fixtures;
using Honua.Sdk.GeoServices.VersionManagement;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Tests.VersionManagement;

public sealed class HonuaVersionManagementEdgeCaseTests
{
    private const string VersionGuid = "bd3f4817-9a00-41ac-b0cc-58f78dbae0a1";

    [Fact]
    public async Task GeoServicesErrorEnvelopeIn200Response_ThrowsHonuaFeatureServerException()
    {
        var client = CreateClient(_ => Task.FromResult(
            TestHelpers.CreateRawJsonResponse("""{"error":{"code":409,"message":"Version is locked by another editor"}}""")));

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.StartEditingAsync("parcels", VersionGuid));

        Assert.Equal(409, ex.GeoServicesErrorCode);
        Assert.Contains("locked", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FailedJob_IsReturnedWithItsError()
    {
        var client = CreateClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(
            """{"success":true,"jobId":"j1","kind":"post","status":"failed","error":"The version changed since the reconcile."}""")));

        var job = await client.GetJobStatusAsync(new VersionTarget("parcels", VersionGuid), "j1");

        Assert.Equal((true, "failed", "The version changed since the reconcile."), (job.IsTerminal, job.Status, job.Error));
    }

    [Fact]
    public async Task SessionThatTheServerDoesNotStart_IsReported()
    {
        var client = CreateClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"success":false,"moment":0}""")));

        await Assert.ThrowsAsync<HonuaFeatureServerException>(() => client.BeginEditSessionAsync("parcels", VersionGuid));
        await Assert.ThrowsAsync<HonuaFeatureServerException>(() => client.BeginReadSessionAsync("parcels", VersionGuid));
    }

    [Theory]
    [InlineData("", "f=json&description=")]
    [InlineData(null, "f=json")]
    public async Task AlterVersion_ClearsTheDescriptionOnlyWhenItIsEmpty(string? description, string expected)
    {
        string? sent = null;
        var client = CreateClient(async request =>
        {
            sent = await request.Content!.ReadAsStringAsync();
            return TestHelpers.CreateRawJsonResponse("""{"success":true,"moment":1}""");
        });

        await client.AlterVersionAsync(new VersionTarget("parcels", VersionGuid), new AlterVersionRequest { Description = description });

        Assert.Equal(expected, sent);
    }

    [Fact]
    public async Task HttpStatusFailuresAndMalformedJson_ThrowHonuaFeatureServerException()
    {
        var unauthClient = CreateClient(_ => Task.FromResult(
            TestHelpers.CreateRawJsonResponse("""{"error":{"code":401,"message":"Token expired"}}""", HttpStatusCode.Unauthorized)));
        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(() => unauthClient.ListVersionsAsync("parcels"));
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Equal(HonuaFailureKind.Authentication, ex.FailureReceipt?.Kind);

        var badJsonClient = CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{corrupt-json", Encoding.UTF8, "application/json"),
        }));
        await Assert.ThrowsAsync<HonuaFeatureServerException>(() => badJsonClient.GetServiceInfoAsync("parcels"));
    }

    [Fact]
    public async Task CancellationToken_PropagatesOnReadAndWriteOperations()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var client = new HonuaVersionManagementClient(
            new HttpClient(new CancellableHandler()) { BaseAddress = new Uri("https://honua.test") });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetServiceInfoAsync("parcels", cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.PostAsync("parcels", VersionGuid, cts.Token));
    }

    [Fact]
    public async Task InputValidation_RejectsEmptyIdentifiersAndNullRequests()
    {
        var client = CreateClient(_ => throw new InvalidOperationException("HTTP should not be invoked."));
        var target = new VersionTarget("parcels", VersionGuid);

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetServiceInfoAsync("  "));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetVersionAsync("parcels", " "));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.CreateVersionAsync("parcels", null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.AlterVersionAsync(target, null!));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetJobStatusAsync(target, " "));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.ResolveConflictsAsync(target, null!));
    }

    [Fact]
    public void VersionJobResponse_IsTerminal_ReflectsAllLifecycleStates()
    {
        Assert.False(new VersionJobResponse { Status = "pending" }.IsTerminal);
        Assert.False(new VersionJobResponse { Status = "running" }.IsTerminal);
        Assert.True(new VersionJobResponse { Status = "succeeded" }.IsTerminal);
        Assert.True(new VersionJobResponse { Status = "failed" }.IsTerminal);
        Assert.True(new VersionJobResponse { Status = "lockContended" }.IsTerminal);
    }

    [Fact]
    public async Task ReadSession_DoubleDisposeIsIdempotentAndConcurrentReadsSucceed()
    {
        var stopCalls = 0;
        var client = CreateClient(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/stopReading", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref stopCalls);
                return Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"success":true,"moment":10}"""));
            }

            if (path.EndsWith("/startReading", StringComparison.Ordinal))
            {
                return Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"success":true,"moment":9}"""));
            }

            return Task.FromResult(TestHelpers.CreateRawJsonResponse(
                """{"versionGuid":"{BD3F4817-9A00-41AC-B0CC-58F78DBAE0A1}","versionName":"sde.DEFAULT","owner":"sde","access":"public","status":"active"}"""));
        });

        var session = await client.BeginReadSessionAsync("parcels", VersionGuid);
        await session.DisposeAsync();
        await session.DisposeAsync();
        Assert.Equal(1, stopCalls);
        Assert.True(session.IsClosed);

        var versions = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => client.GetVersionAsync("parcels", VersionGuid)));
        Assert.All(versions, v => Assert.Equal("sde.DEFAULT", v.VersionName));
    }

    [Fact]
    public async Task DiPipeline_RetriesSafeGetOn503ButNotUnsafePostCreate()
    {
        var getAttempts = 0;
        var services = new ServiceCollection();
        services.AddHonuaVersionManagement(o =>
        {
            o.BaseAddress = new Uri("https://honua.test");
            o.RetryCount = 1;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(req =>
            {
                if (req.Method == HttpMethod.Get && Interlocked.Increment(ref getAttempts) == 1)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }

                return Task.FromResult(TestHelpers.CreateRawJsonResponse(
                    """{"defaultVersionName":"sde.DEFAULT","defaultVersionGuid":"{BD3F4817-9A00-41AC-B0CC-58F78DBAE0A1}","capabilities":{}}"""));
            });
        });

        using var provider = services.BuildServiceProvider();
        var info = await provider.GetRequiredService<IHonuaVersionManagementClient>().GetServiceInfoAsync("parcels");
        Assert.Equal("sde.DEFAULT", info.DefaultVersionName);
        Assert.Equal(2, getAttempts);

        var postAttempts = 0;
        var postServices = new ServiceCollection();
        postServices.AddHonuaVersionManagement(o =>
        {
            o.BaseAddress = new Uri("https://honua.test");
            o.RetryCount = 2;
            o.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(_ =>
            {
                Interlocked.Increment(ref postAttempts);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            });
        });

        using var postProvider = postServices.BuildServiceProvider();
        await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            postProvider.GetRequiredService<IHonuaVersionManagementClient>().CreateVersionAsync("parcels", new CreateVersionRequest { VersionName = "v1" }));
        Assert.Equal(1, postAttempts);
    }

    private static HonuaVersionManagementClient CreateClient(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        => new(new HttpClient(new MockHttpHandler(handler)) { BaseAddress = new Uri("http://localhost:5000") });

    private sealed class CancellableHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
