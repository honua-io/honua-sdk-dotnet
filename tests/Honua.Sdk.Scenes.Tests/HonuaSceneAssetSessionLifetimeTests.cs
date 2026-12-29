using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Scenes;
using static Honua.Sdk.Scenes.Tests.SceneContractTestHelpers;

namespace Honua.Sdk.Scenes.Tests;

/// <summary>Callers that wait for the access token or for an asset always get an answer.</summary>
public sealed class HonuaSceneAssetSessionLifetimeTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly Uri Tile = new("https://maps.example.test/scenes/protected-campus/tile.b3dm");

    [Fact]
    public async Task Dispose_EndsEveryRequestThatWaitsForTheToken()
    {
        var endpoint = new AccessEndpoint { Answers = false };
        var session = await endpoint.CreateSessionAsync();
        using var http = new HttpClient(session.CreateMessageHandler());
        Task[] waiting =
        [
            session.FetchAssetAsync(Tile),
            session.FetchAssetAsync("tile.b3dm"),
            session.EnsureAccessAsync(),
            session.RefreshAccessAsync(),
            http.GetAsync(Tile),
        ];
        await endpoint.Asked.Task.WaitAsync(Patience);

        session.Dispose();

        foreach (var request in waiting)
        {
            var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => request.WaitAsync(Patience));
            Assert.Contains("disposed", failure.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task CancellationOrTimeoutAfterDispose_StillEndsTheRequest()
    {
        var endpoint = new AccessEndpoint { Answers = false };
        var session = await endpoint.CreateSessionAsync();
        using var http = new HttpClient(session.CreateMessageHandler()) { Timeout = TimeSpan.FromMilliseconds(300) };
        using var caller = new CancellationTokenSource();
        var first = session.EnsureAccessAsync();
        Task[] waiting = [session.FetchAssetAsync(Tile, cancellationToken: caller.Token), http.GetAsync(Tile)];
        await endpoint.Asked.Task.WaitAsync(Patience);

        session.Dispose();
        await caller.CancelAsync();

        foreach (var request in waiting.Append(first))
        {
            var failure = await Record.ExceptionAsync(() => request.WaitAsync(Patience));
            Assert.True(failure is HonuaHttpException or OperationCanceledException, failure?.ToString());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(true, HttpStatusCode.NotFound)]
    [InlineData(false)]
    public async Task FailingAccessEndpoint_IsAskedOnceWhileTheTokenIsValid(bool answers, HttpStatusCode status = HttpStatusCode.ServiceUnavailable)
    {
        var endpoint = new AccessEndpoint();
        using var session = await endpoint.CreateSessionAsync();
        await session.EnsureAccessAsync();
        endpoint.Time.Advance(TimeSpan.FromMinutes(8));
        (endpoint.Answers, endpoint.Status, endpoint.Requests) = (answers, status, 0);

        var tiles = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => session.FetchAssetAsync(Tile))).WaitAsync(Patience);
        using var later = await session.FetchAssetAsync(Tile).WaitAsync(Patience);

        Assert.All(tiles, static tile => Assert.Equal(HttpStatusCode.OK, tile.StatusCode));
        Assert.Equal(1, endpoint.Requests);
        Assert.Equal(HonuaSceneAssetSessionStatus.Active, session.GetSnapshot().Status);

        endpoint.Time.Advance(TimeSpan.FromSeconds(31));
        (endpoint.Answers, endpoint.Status) = (true, HttpStatusCode.OK);
        Assert.Equal(2, (await session.EnsureAccessAsync()).Generation);
    }

    [Fact]
    public async Task HangingExplicitRefresh_DoesNotHoldBackAssetsWhoseTokenIsValid()
    {
        var endpoint = new AccessEndpoint();
        using var session = await endpoint.CreateSessionAsync();
        await session.EnsureAccessAsync();
        endpoint.Time.Advance(TimeSpan.FromMinutes(8));
        endpoint.Answers = false;
        var refresh = session.RefreshAccessAsync();

        using var tile = await session.FetchAssetAsync(Tile).WaitAsync(Patience);

        Assert.Equal(HttpStatusCode.OK, tile.StatusCode);
        Assert.False(refresh.IsCompleted);
        endpoint.Release.SetResult();
        Assert.Equal(2, (await refresh.WaitAsync(Patience)).Generation);
    }

    [Fact]
    public async Task TotalTimeout_CoversAllRedirectsOfOneAsset()
    {
        var endpoint = new AccessEndpoint { TotalTimeout = TimeSpan.FromMilliseconds(600) };
        endpoint.Asset = async cancellationToken =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
            return RedirectResponse(HttpStatusCode.Found, Tile);
        };
        using var session = await endpoint.CreateSessionAsync();

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync(Tile).WaitAsync(Patience));

        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
    }

    [Fact]
    public async Task FailingAccessEndpoint_WithoutAValidToken_FailsEveryWaiterWithOneRequest()
    {
        var endpoint = new AccessEndpoint { Answers = false, Status = HttpStatusCode.ServiceUnavailable };
        using var session = await endpoint.CreateSessionAsync();
        var tiles = Enumerable.Range(0, 5).Select(_ => session.FetchAssetAsync(Tile)).ToArray();
        await endpoint.Asked.Task.WaitAsync(Patience);

        endpoint.Release.SetResult();

        foreach (var tile in tiles)
        {
            var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => tile.WaitAsync(Patience));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failure.StatusCode);
        }

        Assert.Equal(1, endpoint.Requests);
        Assert.Equal(HonuaSceneAssetSessionStatus.Expired, session.GetSnapshot().Status);
    }

    [Fact]
    public async Task ExplicitRefresh_AsksAgainAfterARefreshAlreadyUnderWay()
    {
        var endpoint = new AccessEndpoint { Answers = false };
        using var session = await endpoint.CreateSessionAsync();
        var first = session.EnsureAccessAsync();
        await endpoint.Asked.Task.WaitAsync(Patience);
        var explicitRefresh = session.RefreshAccessAsync();

        endpoint.Release.SetResult();

        await first.WaitAsync(Patience);
        Assert.Equal(2, (await explicitRefresh.WaitAsync(Patience)).Generation);
        Assert.Equal(2, endpoint.Requests);
    }

    [Fact]
    public async Task CanceledRefresh_RestoresTheStatusAndEndsTheAccessRequest()
    {
        var endpoint = new AccessEndpoint();
        using var session = await endpoint.CreateSessionAsync();
        await session.EnsureAccessAsync();
        endpoint.Answers = false;
        using var caller = new CancellationTokenSource();
        var refresh = session.RefreshAccessAsync(caller.Token);
        Assert.Equal(HonuaSceneAssetSessionStatus.Refreshing, session.GetSnapshot().Status);

        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh);
        await endpoint.Aborted.Task.WaitAsync(Patience);
        Assert.Equal(HonuaSceneAssetSessionStatus.Active, session.GetSnapshot().Status);
    }

    public static TheoryData<Exception> CallbackErrors() =>
        [new InvalidOperationException("The callback failed."), new OperationCanceledException("The callback failed.")];

    [Theory]
    [MemberData(nameof(CallbackErrors))]
    public async Task CallbackThatThrowsOnANewToken_FailsTheWaitingCallAndKeepsTheToken(Exception error)
    {
        var time = new MutableTimeProvider(BaseNow);
        var failures = 0;
        var endpoint = new AccessEndpoint
        {
            Time = time,
            OnSnapshotChanged = snapshot =>
            {
                if (snapshot.Status == HonuaSceneAssetSessionStatus.Active && failures++ == 0)
                {
                    throw error;
                }
            },
        };
        using var session = await endpoint.CreateSessionAsync();

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync(Tile).WaitAsync(Patience));
        using var tile = await session.EnsureAccessAsync().WaitAsync(Patience) is { Generation: 1 }
            ? await session.FetchAssetAsync(Tile).WaitAsync(Patience)
            : null;

        Assert.Contains("The callback failed.", failure.Message, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, tile?.StatusCode);
        Assert.Equal(1, endpoint.Requests);
    }

    [Fact]
    public async Task OneCallerThatGivesUp_DoesNotEndTheRefreshForTheOthers()
    {
        var endpoint = new AccessEndpoint { Answers = false };
        using var session = await endpoint.CreateSessionAsync();
        using var caller = new CancellationTokenSource();
        var impatient = session.EnsureAccessAsync(caller.Token);
        var patient = session.EnsureAccessAsync();

        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => impatient);
        endpoint.Release.SetResult();

        Assert.Equal(1, (await patient.WaitAsync(Patience)).Generation);
        Assert.Equal(1, endpoint.Requests);
    }

    [Fact]
    public async Task StalledAssetOnAnotherHost_NamesThatHost()
    {
        var cdn = new Uri("https://cdn.example.test/tile.b3dm");
        var asked = 0;
        var endpoint = new AccessEndpoint { Timeout = TimeSpan.FromMilliseconds(300), AllowOtherHosts = true };
        endpoint.Asset = async cancellationToken =>
        {
            if (asked++ > 0)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return RedirectResponse(HttpStatusCode.Found, cdn);
        };
        using var session = await endpoint.CreateSessionAsync();

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync(Tile).WaitAsync(Patience));

        Assert.Contains(cdn.Host, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Tile.Host, failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StalledAsset_EndsAfterTheClientTimeout(bool sendsHeaders)
    {
        var endpoint = new AccessEndpoint { Timeout = TimeSpan.FromMilliseconds(300) };
        endpoint.Asset = async cancellationToken =>
        {
            if (!sendsHeaders)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new SilentStream()) };
        };
        using var session = await endpoint.CreateSessionAsync();

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(async () =>
        {
            using var response = await session.FetchAssetAsync(Tile).WaitAsync(Patience);
            await response.Content.ReadAsByteArrayAsync().WaitAsync(Patience);
        });

        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
        Assert.Contains("300 ms", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretToken, failure.ToString(), StringComparison.Ordinal);
    }

    private sealed class AccessEndpoint
    {
        public MutableTimeProvider Time { get; init; } = new(BaseNow);

        public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(100);

        public TimeSpan? TotalTimeout { get; init; }

        public bool Answers { get; set; } = true;

        public bool AllowOtherHosts { get; init; }

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public int Requests;

        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Aborted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Action<HonuaSceneAssetSessionSnapshot>? OnSnapshotChanged { get; init; }

        public Func<CancellationToken, Task<HttpResponseMessage>> Asset { get; set; } =
            static _ => Task.FromResult(JsonResponse("{}"));

        public async Task<HonuaSceneAssetSession> CreateSessionAsync()
        {
            var http = new HttpClient(new RecordingHandler(AnswerAsync)) { BaseAddress = new Uri("https://maps.example.test") };
            var client = new HonuaSceneClient(http, new HonuaSceneClientOptions { BaseAddress = http.BaseAddress, Timeout = Timeout, TotalTimeout = TotalTimeout });
            var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
            return client.CreateAssetSession(resolution, resolution.Endpoints[0], new HonuaSceneAssetSessionOptions
            {
                TimeProvider = Time,
                AllowUnauthenticatedOutOfScopeRequests = AllowOtherHosts,
                OnSnapshotChanged = OnSnapshotChanged,
                AssetInnerHandler = new RecordingHandler((_, cancellationToken) => Asset(cancellationToken)),
            });
        }

        private async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json"));
            }

            Interlocked.Increment(ref Requests);
            Asked.TrySetResult();
            if (!Answers)
            {
                await HoldAsync(cancellationToken);
            }

            return Status == HttpStatusCode.OK ? JsonResponse(Envelope()) : new HttpResponseMessage(Status);
        }

        private async Task HoldAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Release.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Aborted.TrySetResult();
                throw;
            }
        }

        private string Envelope() => $$"""
            {
              "sceneId": "protected-campus",
              "token": "{{SecretToken}}",
              "expiresAt": "{{Time.GetUtcNow().AddMinutes(15):O}}",
              "refreshAfter": "{{Time.GetUtcNow().AddMinutes(7):O}}",
              "allowedMethods": ["GET"],
              "contractVersion": "2026-08-v1",
              "transports": [{ "kind": "header", "name": "X-Honua-Token", "valueTemplate": "{token}", "preferred": true }],
              "assetScopes": [{ "scheme": "https", "host": "maps.example.test", "port": 443, "pathPrefix": "/scenes/protected-campus/" }]
            }
            """;
    }

    private sealed class SilentStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
