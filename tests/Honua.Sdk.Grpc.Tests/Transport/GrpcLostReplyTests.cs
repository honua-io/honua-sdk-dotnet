// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using Grpc.Core;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Features;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class GrpcLostReplyTests : IAsyncLifetime
{
    private const int MaxAttempts = 3;

    private readonly EditStore _store = new();
    private WebApplication? _app;

    private static FeatureEditRequest Add => new()
    {
        Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
        Adds = [new FeatureEditFeature()],
    };

    [Fact]
    public async Task KeyedEdit_ReplyIsLost_ReportsTheStoredResult()
    {
        _store.AfterCommit.Enqueue(LoseConnection);
        using var client = CreateClient();

        var response = await client.ApplyIdempotentEditsAsync(Add, "edit-1");

        Assert.True(response.Succeeded);
        Assert.Equal(1, Assert.Single(response.AddResults).ObjectId);
        Assert.Equal(["edit-1", "edit-1"], _store.ReceivedKeys);
        Assert.Equal(1, _store.RowCount);
    }

    [Fact]
    public async Task KeyedServiceEdit_ReplyIsLost_ReportsTheStoredResult()
    {
        _store.AfterCommit.Enqueue(LoseConnection);
        using var client = CreateClient();

        await client.ApplyServiceEditsAsync(new Models.ApplyServiceEditsRequest { ServiceId = "parcels", IdempotencyKey = "edit-1" });

        Assert.Equal(["edit-1", "edit-1"], _store.ReceivedKeys);
        Assert.Equal(1, _store.RowCount);
    }

    [Theory]
    [InlineData(null, true, 1)]
    [InlineData("edit-1", false, 1)]
    [InlineData("edit-1", true, MaxAttempts)]
    public async Task Edit_EveryReplyIsLost_MayHaveCommitted(string? key, bool enableRetry, int expectedRequests)
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            _store.AfterCommit.Enqueue(LoseConnection);
        }

        using var client = CreateClient(enableRetry);

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => EditAsync(client, key));

        Assert.True(failure.FailureReceipt?.WriteMayHaveCommitted);
        Assert.Equal(expectedRequests, _store.ReceivedKeys.Count);
        Assert.Equal(1, _store.RowCount);
    }

    [Theory]
    [InlineData(StatusCode.Aborted)]
    [InlineData(StatusCode.PermissionDenied)]
    public async Task KeyedEdit_IsRefusedAfterALostReply_StillMayHaveCommitted(StatusCode refusal)
    {
        _store.AfterCommit.Enqueue(LoseConnection);
        _store.AfterCommit.Enqueue(_ => throw new RpcException(new Status(refusal, "The repeated edit is refused.")));
        using var client = CreateClient();

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => client.ApplyIdempotentEditsAsync(Add, "edit-1"));

        Assert.Equal(refusal, failure.StatusCode);
        Assert.Contains("The repeated edit is refused.", failure.Message, StringComparison.Ordinal);
        Assert.True(failure.FailureReceipt?.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task KeyedEdit_SignInFailsAfterALostReply_StillMayHaveCommitted()
    {
        _store.AfterCommit.Enqueue(LoseConnection);
        var signIns = 0;
        using var tokenHttp = new HttpClient(new GrpcCallFailureTests.ScriptedHandler((_, _) => ++signIns == 1
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"access_token":"token-1","token_type":"Bearer","expires_in":0}"""),
            })
            : throw new HttpRequestException(HttpRequestError.ConnectionError, "The identity provider is down.")));
        var provider = new HonuaOAuthClientCredentialsTokenProvider(tokenHttp, new()
        {
            TokenEndpoint = new Uri("https://auth.example.test/oauth/token"),
            ClientId = "client-1",
            RefreshSkew = TimeSpan.FromMinutes(5),
        });
        using var client = CreateClient(options => options.AccessTokenProvider = provider);

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => client.ApplyIdempotentEditsAsync(Add, "edit-1"));

        Assert.Equal(("sign_in_failed", true), (failure.MachineCode, failure.WriteMayHaveCommitted));
        Assert.Equal(1, _store.RowCount);
    }

    [Fact]
    public async Task SignInThatHangs_EndsWithTheTimeLimitOfTheClient()
    {
        var never = new TaskCompletionSource<string?>().Task;
        using var client = CreateClient(options =>
        {
            options.Timeout = TimeSpan.FromMilliseconds(200);
            options.BearerTokenProvider = _ => never;
        });

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(
            () => client.ApplyEditsAsync(Add).WaitAsync(TimeSpan.FromSeconds(20)));

        Assert.Equal(("sign_in_failed", false), (failure.MachineCode, failure.WriteMayHaveCommitted));
        Assert.Contains("time limit", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeyedEdit_TokenDelegateFailsAfterALostReply_StillMayHaveCommitted()
    {
        _store.AfterCommit.Enqueue(LoseConnection);
        var signIns = 0;
        using var client = CreateClient(options => options.BearerTokenProvider = _ => ++signIns == 1
            ? Task.FromResult<string?>("token-1")
            : throw new HttpRequestException(HttpRequestError.ConnectionError, "The identity provider is down."));

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => client.ApplyIdempotentEditsAsync(Add, "edit-1"));

        Assert.Equal(("sign_in_failed", true), (failure.MachineCode, failure.WriteMayHaveCommitted));
        Assert.Equal(1, _store.RowCount);
    }

    [Fact]
    public async Task KeyedEdit_TokenDelegateThrowsAnyError_IsASignInFailure()
    {
        using var client = CreateClient(options =>
            options.BearerTokenProvider = _ => throw new InvalidOperationException("The token store is locked."));

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => client.ApplyIdempotentEditsAsync(Add, "edit-1"));

        Assert.Equal(("sign_in_failed", false), (failure.MachineCode, failure.WriteMayHaveCommitted));
        Assert.Equal(0, _store.RowCount);
    }

    [Fact]
    public async Task KeyedEdit_ServerCannotTellTheOutcomeOfTheKey_MayHaveCommitted()
    {
        _store.AfterCommit.Enqueue(_ => throw new RpcException(new Status(StatusCode.Aborted, "An earlier attempt may have committed.")));
        using var client = CreateClient();

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => client.ApplyIdempotentEditsAsync(Add, "edit-1"));

        Assert.True(failure.WriteMayHaveCommitted);
        Assert.Single(_store.ReceivedKeys);
    }

    [Fact]
    public async Task UnkeyedEdit_ServerCannotTellTheOutcome_MayHaveCommitted()
    {
        using var client = CreateClient();
        Func<Task>[] edits =
        [
            () => client.ApplyEditsAsync(Add),
            () => client.ApplyServiceEditsAsync(new Models.ApplyServiceEditsRequest { ServiceId = "parcels" }),
        ];

        foreach (var edit in edits)
        {
            _store.AfterCommit.Enqueue(_ => throw new RpcException(new Status(StatusCode.Aborted, "The commit outcome is unknown.")));

            var failure = await Assert.ThrowsAsync<HonuaGrpcException>(edit);

            Assert.True(failure.WriteMayHaveCommitted);
        }

        Assert.Equal(edits.Length, _store.ReceivedKeys.Count);
    }

    [Fact]
    public async Task KeyedEdit_ServerAsksForALongerWaitThanTheTimeout_IsNotSentAgain()
    {
        _store.AfterCommit.Enqueue(_ => throw new RpcException(
            new Status(StatusCode.Unavailable, "Busy."), new Metadata { { "retry-after", "3600" } }));
        using var client = CreateClient();

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(
            () => client.ApplyIdempotentEditsAsync(Add, "edit-1").WaitAsync(TimeSpan.FromSeconds(20)));

        Assert.Equal(StatusCode.Unavailable, failure.StatusCode);
        Assert.Single(_store.ReceivedKeys);
    }

    [Fact]
    public async Task KeyedEdit_IsRefusedAtOnce_IsNotSentAgain()
    {
        _store.AfterCommit.Enqueue(_ => throw new RpcException(new Status(StatusCode.InvalidArgument, "The edit is not valid.")));
        using var client = CreateClient();

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => client.ApplyIdempotentEditsAsync(Add, "edit-1"));

        Assert.False(failure.FailureReceipt?.WriteMayHaveCommitted);
        Assert.Single(_store.ReceivedKeys);
    }

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel =>
            kestrel.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http2));
        builder.Services.AddGrpc();
        builder.Services.AddSingleton(_store);
        _app = builder.Build();
        _app.MapGrpcService<StoringFeatureService>();
        await _app.StartAsync();
    }

    public async Task DisposeAsync() => await _app!.DisposeAsync();

    private static void LoseConnection(ServerCallContext context)
    {
        context.GetHttpContext().Features.GetRequiredFeature<IConnectionLifetimeFeature>().Abort();
        throw new RpcException(new Status(StatusCode.Unknown, "Nobody receives this answer."));
    }

    private static Task<FeatureEditResponse> EditAsync(HonuaGrpcClient client, string? key)
        => key is null ? client.ApplyEditsAsync(Add) : client.ApplyIdempotentEditsAsync(Add, key);

    private HonuaGrpcClient CreateClient(bool enableRetry = true) => CreateClient(options => options.EnableRetry = enableRetry);

    private HonuaGrpcClient CreateClient(Action<HonuaGrpcClientOptions> configure)
    {
        var addresses = _app!.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses;
        var options = new HonuaGrpcClientOptions { BaseAddress = new Uri(addresses.Single()), MaxRetryAttempts = MaxAttempts };
        configure(options);
        return new HonuaGrpcClient(Options.Create(options));
    }

    public sealed class EditStore
    {
        private readonly HashSet<string> _committedKeys = new(StringComparer.Ordinal);

        public Queue<Action<ServerCallContext>> AfterCommit { get; } = new();

        public ConcurrentQueue<string> ReceivedKeys { get; } = new();

        public int RowCount { get; private set; }

        public void Commit(string key, ServerCallContext context)
        {
            ReceivedKeys.Enqueue(key);
            if (key.Length == 0 || _committedKeys.Add(key))
            {
                RowCount++;
            }

            if (AfterCommit.TryDequeue(out var act))
            {
                act(context);
            }
        }
    }

    public sealed class StoringFeatureService(EditStore store) : Proto.FeatureService.FeatureServiceBase
    {
        public override Task<Proto.ApplyEditsResponse> ApplyEdits(Proto.ApplyEditsRequest request, ServerCallContext context)
        {
            store.Commit(request.IdempotencyKey, context);
            var response = new Proto.ApplyEditsResponse();
            response.AddResults.Add(new Proto.EditResult { ObjectId = store.RowCount, Success = true });
            return Task.FromResult(response);
        }

        public override Task<Proto.ApplyServiceEditsResponse> ApplyServiceEdits(
            Proto.ApplyServiceEditsRequest request, ServerCallContext context)
        {
            store.Commit(request.IdempotencyKey, context);
            return Task.FromResult(new Proto.ApplyServiceEditsResponse());
        }
    }
}
