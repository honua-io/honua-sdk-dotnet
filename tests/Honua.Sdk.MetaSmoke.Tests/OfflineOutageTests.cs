// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Extensions;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.Testing;
using Microsoft.Extensions.DependencyInjection;
using OfflineConflictConsole;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class OfflineOutageTests : IDisposable
{
    private const string Package = "field-area";
    private const string UserValue = "user name";
    private const string LocalId = "-1";
    private static readonly int MoreSyncsThanTheAttemptLimit = new OfflineSyncEngineOptions().MaxAttempts + 2;

    private readonly ParkServer _server = new();
    private readonly HttpMessageInvoker _connection;
    private readonly LocalParks _local = new();
    private readonly AdvancingClock _clock = new();
    private readonly InMemoryChangeJournal _journal;

    public OfflineOutageTests()
    {
        _connection = new HttpMessageInvoker(_server);
        _journal = new InMemoryChangeJournal(clock: _clock);
    }

    public enum Outage
    {
        ConnectionRefused,
        NameNotResolved,
        ConnectionLost,
        Timeout,
        NotSignedIn,
        PermissionWithdrawn,
        ProxyNeedsSignIn,
        Throttled,
        ServerError,
        BadGateway,
        Unavailable,
        GatewayTimeout,
        SignInPageOfANetwork,
        RedirectToASignInPage,
    }

    [Theory]
    [EveryOutage]
    public async Task SyncAsync_LongOutageThenReconnect_SendsTheEditOnce(Outage outage, bool isNewFeature)
    {
        var engine = CreateEngine();
        await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));
        await EditLocallyAsync(FeatureProtocolIds.GeoServicesFeatureService, isNewFeature);

        await SyncThroughAsync(outage, engine, FeatureProtocolIds.GeoServicesFeatureService);
        _server.Outage = null;
        var result = await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));

        Assert.True(result.Succeeded);
        Assert.Equal(1, _server.AppliedEdits);
        Assert.Equal(1, _server.Parks.Values.Count(name => name == UserValue));
        Assert.Equal(1, _local.Names.Values.Count(name => name == UserValue));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SyncAsync_ServerStoresTheEditButItsRepliesAreLost_StoresItOnce(bool isNewFeature)
    {
        var engine = CreateEngine();
        await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));
        await EditLocallyAsync(FeatureProtocolIds.GeoServicesFeatureService, isNewFeature);
        _server.LosesRepliesToEdits = true;
        for (var sync = 0; sync < MoreSyncsThanTheAttemptLimit; sync++)
        {
            var interrupted = await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));
            Assert.Equal(1, interrupted.Push.PendingChangeCount);
            _clock.Advance(TimeSpan.FromMinutes(5));
        }

        _server.LosesRepliesToEdits = false;
        var result = await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));

        Assert.True(result.Succeeded);
        Assert.Equal(1, _server.AppliedEdits);
        Assert.Equal(1, _local.Names.Values.Count(name => name == UserValue));
    }

    [Theory]
    [InlineData(OfflineEditOperationKind.Update, OfflineConflictStrategy.ServerWins)]
    [InlineData(OfflineEditOperationKind.Update, OfflineConflictStrategy.ManualReview)]
    [InlineData(OfflineEditOperationKind.Delete, OfflineConflictStrategy.ServerWins)]
    [InlineData(OfflineEditOperationKind.Delete, OfflineConflictStrategy.ManualReview)]
    public async Task PushAsync_FirstRequestIsStillRunning_SendsTheEditAgainInsteadOfReportingAConflict(
        OfflineEditOperationKind kind, OfflineConflictStrategy strategy)
    {
        await _journal.EnqueueAsync(CreateEdit(FeatureProtocolIds.GeoServicesFeatureService, "42") with
        {
            OperationKind = kind,
            DeleteObjectIds = kind == OfflineEditOperationKind.Delete ? [42] : [],
        });
        _server.EditsKeepRunning = true;
        foreach (var retryWithin in new TimeSpan?[] { null, TimeSpan.FromSeconds(30), null })
        {
            var interrupted = await CreateEngine(retryWithin, strategy).PushAsync(Package);
            Assert.Equal((0, 1), (interrupted.Conflicts, interrupted.PendingChangeCount));
            _clock.Advance(TimeSpan.FromMinutes(5));
        }

        _server.EditsKeepRunning = false;
        var result = await CreateEngine(strategy: strategy).PushAsync(Package);

        Assert.Equal((0, 0, 1), (result.Conflicts, result.PendingChangeCount, _server.AppliedEdits));
    }

    [Fact]
    public async Task SyncAsync_ClientRetryHidesTheLostReplyOfAnAdd_SendsItToReviewWhenItsKeyHasExpired()
    {
        var engine = CreateEngine(retryWithin: TimeSpan.FromSeconds(30));
        await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));
        await EditLocallyAsync(FeatureProtocolIds.GeoServicesFeatureService, isNewFeature: true);
        _server.LosesRepliesToEdits = true;
        _server.AfterLostReply = cancellationToken => FailAsync(Outage.ConnectionRefused, cancellationToken);
        await engine.PushAsync(Package);

        _server.LosesRepliesToEdits = false;
        _server.Outage = null;
        _clock.Advance(TimeSpan.FromHours(25));
        var result = await engine.PushAsync(Package);

        Assert.Equal((1, 1), (result.Conflicts, _server.AppliedEdits));
    }

    [Theory]
    [InlineData(FeatureProtocolIds.Grpc)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService)]
    public async Task PushAsync_NewFeatureNeverReachesTheServerForDays_StaysPending(string protocol)
    {
        await EditLocallyAsync(protocol, isNewFeature: true);
        _server.Outage = cancellationToken => FailAsync(Outage.ConnectionRefused, cancellationToken);
        var engine = CreateEngine();
        for (var day = 0; day < 3; day++)
        {
            var result = await engine.PushAsync(Package);
            Assert.Equal((0, 1), (result.Conflicts, result.RetryableFailures));
            _clock.Advance(TimeSpan.FromDays(1));
        }
    }

    [Theory]
    [InlineData(FeatureProtocolIds.Grpc)]
    [InlineData(FeatureProtocolIds.OgcFeatures)]
    [InlineData(FeatureProtocolIds.Wfs)]
    public async Task SyncAsync_LongOutage_KeepsTheEditPendingOnEveryProtocol(string protocol)
    {
        foreach (var outage in Enum.GetValues<Outage>())
        {
            using var device = new OfflineOutageTests();
            device._local.Names["42"] = "server name";
            await device.EditLocallyAsync(protocol, isNewFeature: false);

            await device.SyncThroughAsync(outage, device.CreateEngine(), protocol);

            Assert.Equal((0, UserValue), (Assert.Single(await device._journal.GetUnsentAsync(Package)).AttemptCount, device._local.Names["42"]));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SyncAsync_ServerRefusesTheEdit_KeepsItUntilTheApplicationRetriesIt(bool isNewFeature)
    {
        var engine = CreateEngine();
        var result = await SyncRefusedEditAsync(engine, isNewFeature);

        Assert.False(result.Succeeded);
        Assert.Equal((0, 1), (result.Push.PendingChangeCount, result.Push.FailedChangeCount));
        Assert.Equal(UserValue, _local.Names[isNewFeature ? LocalId : "42"]);
        var failed = Assert.Single(await _journal.GetFailedAsync(Package));
        Assert.Equal("The value is not allowed.", failed.Reason);
        Assert.Equal(UserValue, failed.Edit.Feature!.Attributes["name"].GetString());

        _server.RefusesEdits = false;
        await _journal.RetryFailedAsync(failed.Edit.OperationId);
        var retried = await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));

        Assert.True(retried.Succeeded);
        Assert.Equal(1, _server.AppliedEdits);
        Assert.Contains(UserValue, _server.Parks.Values);
        Assert.Empty(await _journal.GetFailedAsync(Package));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SyncAsync_ApplicationDiscardsTheRefusedEdit_RestoresTheServersFeatures(bool isNewFeature)
    {
        var engine = CreateEngine();
        await SyncRefusedEditAsync(engine, isNewFeature);

        await _journal.DiscardAsync(Assert.Single(await _journal.GetFailedAsync(Package)).Edit.OperationId);
        var result = await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));

        Assert.True(result.Succeeded);
        Assert.Equal(new KeyValuePair<string, string>("42", "server name"), Assert.Single(_local.Names));
    }

    [Fact]
    public async Task RetryFailedAsync_EditThatReachedTheAttemptLimit_StartsANewCount()
    {
        await EditLocallyAsync(FeatureProtocolIds.GeoServicesFeatureService, isNewFeature: false);
        var operationId = Assert.Single(await _journal.GetUnsentAsync(Package)).OperationId;
        await _journal.MarkRetryAsync(new OfflineRetryCheckpoint
        {
            OperationId = operationId, PackageId = Package, SourceId = "parks", AttemptCount = new OfflineSyncEngineOptions().MaxAttempts,
        });
        var engine = CreateEngine();
        await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));
        Assert.Equal(operationId, Assert.Single(await _journal.GetFailedAsync(Package)).Edit.OperationId);

        await _journal.RetryFailedAsync(operationId);
        await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));

        Assert.Equal(UserValue, _server.Parks[42]);
    }

    public void Dispose()
    {
        _connection.Dispose();
        _server.Dispose();
    }

    private async Task<OfflineSyncRunResult> SyncRefusedEditAsync(OfflineSyncEngine engine, bool isNewFeature)
    {
        await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));
        await EditLocallyAsync(FeatureProtocolIds.GeoServicesFeatureService, isNewFeature);
        _server.RefusesEdits = true;
        await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));
        return await engine.SyncAsync(ManifestFor(FeatureProtocolIds.GeoServicesFeatureService));
    }

    private async Task SyncThroughAsync(Outage outage, OfflineSyncEngine engine, string protocol)
    {
        _server.Outage = cancellationToken => FailAsync(outage, cancellationToken);
        for (var sync = 0; sync < MoreSyncsThanTheAttemptLimit; sync++)
        {
            var result = await engine.SyncAsync(ManifestFor(protocol));

            Assert.False(result.Succeeded);
            Assert.True(result.Push.PendingChangeCount == 1, $"{protocol}, {outage}: sync {sync + 1} says that one edit is pending.");
            Assert.True(Assert.Single(result.Push.Failures).Retryable, $"{protocol}, {outage}: the outage is reported as temporary.");
            _clock.Advance(TimeSpan.FromMinutes(5));
        }
    }

    private static async Task<HttpResponseMessage> FailAsync(Outage outage, CancellationToken cancellationToken)
    {
        switch (outage)
        {
            case Outage.ConnectionRefused:
                throw new HttpRequestException(
                    HttpRequestError.ConnectionError, "Connection refused", new SocketException((int)SocketError.ConnectionRefused));
            case Outage.NameNotResolved:
                throw new HttpRequestException(HttpRequestError.NameResolutionError, "Name or service not known");
            case Outage.ConnectionLost:
                throw new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely.");
            case Outage.Timeout:
                await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
                throw new InvalidOperationException("The wait ends only when it is canceled.");
            case Outage.SignInPageOfANetwork:
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>Sign in to this network</html>") };
            default:
                return new HttpResponseMessage(StatusOf(outage));
        }
    }

    private static HttpStatusCode StatusOf(Outage outage) => outage switch
    {
        Outage.NotSignedIn => HttpStatusCode.Unauthorized,
        Outage.PermissionWithdrawn => HttpStatusCode.Forbidden,
        Outage.ProxyNeedsSignIn => HttpStatusCode.ProxyAuthenticationRequired,
        Outage.RedirectToASignInPage => HttpStatusCode.Redirect,
        Outage.Throttled => HttpStatusCode.TooManyRequests,
        Outage.ServerError => HttpStatusCode.InternalServerError,
        Outage.BadGateway => HttpStatusCode.BadGateway,
        Outage.Unavailable => HttpStatusCode.ServiceUnavailable,
        Outage.GatewayTimeout => HttpStatusCode.GatewayTimeout,
        _ => throw new ArgumentOutOfRangeException(nameof(outage), outage, "This outage has no status."),
    };

    private OfflineSyncEngine CreateEngine(
        TimeSpan? retryWithin = null, OfflineConflictStrategy strategy = OfflineConflictStrategy.ManualReview)
    {
        var services = new ServiceCollection();
        services.AddHonua(options =>
        {
            options.BaseAddress = new Uri("https://features.example.test");
            options.GrpcBaseAddress = options.BaseAddress;
            options.ApiKey = "key";
            options.EnableRetry = retryWithin is not null;
            options.Timeout = retryWithin ?? TimeSpan.FromMilliseconds(200);
            options.UseGeoServices = true;
            options.UseWfs = true;
            options.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(_connection.SendAsync);
        });
        var clients = services.BuildServiceProvider();
        return new OfflineSyncEngine(
            clients.GetServices<IHonuaFeatureQueryClient>(),
            clients.GetServices<IHonuaFeatureEditClient>(),
            new OfflineSyncStores(_local, _journal, _local) { Options = new OfflineSyncEngineOptions { Clock = _clock, ConflictStrategy = strategy } });
    }

    private Task EditLocallyAsync(string protocol, bool isNewFeature)
    {
        var id = isNewFeature ? LocalId : "42";
        _local.Names[id] = UserValue;
        return _journal.EnqueueAsync(CreateEdit(protocol, id) with
        {
            OperationKind = isNewFeature ? OfflineEditOperationKind.Add : OfflineEditOperationKind.Update,
        });
    }

    private static OfflineChangeJournalEntry CreateEdit(string protocol, string id) => new()
    {
        OperationId = "edit-1",
        PackageId = Package,
        SourceId = "parks",
        Source = SourceFor(protocol).ToFeatureSource(),
        Feature = new FeatureEditFeature
        {
            ObjectId = long.Parse(id, CultureInfo.InvariantCulture),
            Attributes = new Dictionary<string, JsonElement> { ["name"] = JsonSerializer.SerializeToElement(UserValue) },
        },
    };

    private static OfflinePackageManifest ManifestFor(string protocol) => new()
    {
        PackageId = Package,
        Sources = [new OfflineSourceDescriptor { SourceId = "parks", Source = SourceFor(protocol) }],
    };

    private static SourceDescriptor SourceFor(string protocol) => new()
    {
        Id = "parks",
        Protocol = protocol,
        Locator = protocol switch
        {
            FeatureProtocolIds.OgcFeatures => new SourceLocator { CollectionId = "parks" },
            FeatureProtocolIds.Wfs => new SourceLocator { TypeName = "honua:parks" },
            _ => new SourceLocator { ServiceId = "parks", LayerId = 0 },
        },
    };

    private sealed class EveryOutageAttribute : Xunit.Sdk.DataAttribute
    {
        public override IEnumerable<object[]> GetData(System.Reflection.MethodInfo testMethod)
            => Enum.GetValues<Outage>().SelectMany(outage => new object[][] { [outage, false], [outage, true] });
    }

    private sealed class AdvancingClock : TimeProvider
    {
        private TimeSpan _advanced;

        public void Advance(TimeSpan duration) => _advanced += duration;

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _advanced;
    }

    private sealed class LocalParks : IOfflineFeatureStore, IOfflineSyncCheckpointStore
    {
        private readonly Dictionary<string, string> _refreshIds = [];

        public Dictionary<string, string> Names { get; } = [];

        public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
        {
            foreach (var feature in page.Result.Features)
            {
                Names[feature.Id!] = feature.Attributes["name"].GetString()!;
                _refreshIds[feature.Id!] = page.RefreshId;
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
            string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFeatureKey>>(Names.Keys
                .Where(id => _refreshIds.GetValueOrDefault(id) != refreshId)
                .Select(id => new OfflineFeatureKey { Id = id })
                .ToArray());

        public Task DeleteFeaturesAsync(
            string packageId, string sourceId, IReadOnlyList<string> featureIds, IReadOnlyList<long> objectIds,
            CancellationToken cancellationToken = default)
        {
            foreach (var id in featureIds)
            {
                Names.Remove(id);
            }

            return Task.CompletedTask;
        }

        public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(
            string packageId, string sourceId, CancellationToken cancellationToken = default)
            => Task.FromResult<OfflineSyncCheckpoint?>(null);

        public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
