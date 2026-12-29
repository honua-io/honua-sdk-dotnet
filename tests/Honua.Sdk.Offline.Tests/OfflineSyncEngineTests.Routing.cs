// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Theory]
    [InlineData(FeatureProtocolIds.Wfs)]
    [InlineData(FeatureProtocolIds.Grpc)]
    public async Task SyncAsync_SourcesOfTwoProtocols_SendsEachRequestToItsOwnClient(string registeredFirst)
    {
        var wfs = new ProtocolClient(FeatureProtocolIds.Wfs);
        var grpc = new KeyedProtocolClient(FeatureProtocolIds.Grpc);
        ProtocolClient[] clients = registeredFirst == wfs.ProviderName ? [wfs, grpc] : [grpc, wfs];
        var journal = new ClaimingChangeJournal([EditOf(WfsSource, "op-wfs"), EditOf(GrpcSource, "op-grpc")]);

        var result = await SyncThroughServicesAsync(clients, journal, WfsSource, GrpcSource);

        Assert.True(result.Succeeded);
        Assert.Equal(["edit city:parks", "query city:parks"], wfs.Requests);
        Assert.Equal(["keyed edit trees", "query trees"], grpc.Requests);
    }

    [Fact]
    public async Task SyncAsync_ServiceSourceOfAnUnnamedEdit_UsesTheProtocolOfTheManifest()
    {
        var geoServices = new ProtocolClient(FeatureProtocolIds.GeoServicesFeatureServer);
        var grpc = new KeyedProtocolClient(FeatureProtocolIds.Grpc);
        var source = GrpcSource with
        {
            Source = GrpcSource.Source with { Protocol = FeatureProtocolIds.GeoServicesFeatureService },
        };
        var journal = new ClaimingChangeJournal([EditOf(source, "op-a")]);

        var result = await SyncThroughServicesAsync([geoServices, grpc], journal, source);

        Assert.True(result.Succeeded);
        Assert.Equal(["edit trees", "query trees"], geoServices.Requests);
        Assert.Empty(grpc.Requests);
    }

    [Fact]
    public async Task PushAsync_UnnamedEditThatTwoClientsCanServe_ThrowsAndReleasesTheClaim()
    {
        var geoServices = new ProtocolClient(FeatureProtocolIds.GeoServicesFeatureServer);
        var grpc = new KeyedProtocolClient(FeatureProtocolIds.Grpc);
        var journal = new ClaimingChangeJournal([EditOf(GrpcSource, "op-a")]);
        var engine = CreateRoutingEngine([geoServices, grpc], journal);

        var error = await Assert.ThrowsAsync<HonuaConfigurationException>(() => engine.PushAsync(PackageId));

        Assert.Contains(nameof(FeatureSource.Protocol), error.Message, StringComparison.Ordinal);
        Assert.Empty(geoServices.Requests.Concat(grpc.Requests));
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-a"));
    }

    [Fact]
    public async Task PullAsync_OneSourceHasNoClient_ThrowsBeforeAnyRequest()
    {
        var wfs = new ProtocolClient(FeatureProtocolIds.Wfs);
        var engine = CreateRoutingEngine([wfs], new FakeChangeJournal());

        var error = await Assert.ThrowsAsync<HonuaConfigurationException>(
            () => engine.PullAsync(CreateRoutingManifest(WfsSource, GrpcSource)));

        Assert.Contains("'grpc'", error.Message, StringComparison.Ordinal);
        Assert.Empty(wfs.Requests);
    }

    [Fact]
    public async Task SyncAsync_OneSourceHasNoQueryClient_ThrowsBeforeAnyEditIsSent()
    {
        var wfs = new ProtocolClient(FeatureProtocolIds.Wfs);
        var engine = CreateRoutingEngine([wfs], new ClaimingChangeJournal([EditOf(WfsSource, "op-wfs")]));

        await Assert.ThrowsAsync<HonuaConfigurationException>(
            () => engine.SyncAsync(CreateRoutingManifest(WfsSource, GrpcSource)));

        Assert.Empty(wfs.Requests);
    }

    [Fact]
    public async Task PushAsync_ALaterEditHasNoClient_ThrowsBeforeAnyEditIsSent()
    {
        var wfs = new ProtocolClient(FeatureProtocolIds.Wfs);
        var journal = new ClaimingChangeJournal([EditOf(WfsSource, "op-wfs"), EditOf(GrpcSource, "op-grpc")]);
        var engine = CreateEngine(wfs, wfs, new FakeOfflineStore(), journal, options: new OfflineSyncEngineOptions { BatchSize = 1 });

        await Assert.ThrowsAsync<HonuaConfigurationException>(() => engine.PushAsync(PackageId));

        Assert.Empty(wfs.Requests);
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-wfs"));
    }

    [Fact]
    public async Task PullAsync_TwoSourcesShareAnIdentifier_ThrowsBeforeAnyRequest()
    {
        var wfs = new ProtocolClient(FeatureProtocolIds.Wfs);
        var engine = CreateRoutingEngine([wfs], new FakeChangeJournal());

        await Assert.ThrowsAsync<ArgumentException>(
            "manifest", () => engine.PullAsync(CreateRoutingManifest(WfsSource, WfsSource)));

        Assert.Empty(wfs.Requests);
    }

    [Fact]
    public async Task AddHonuaOffline_ClientsRegisteredOnlyByProtocol_AreUsed()
    {
        var wfs = new ProtocolClient(FeatureProtocolIds.Wfs);
        var services = CreateServices(new FakeChangeJournal());
        services.AddKeyedSingleton<IHonuaFeatureQueryClient>(FeatureProtocolIds.Wfs, wfs);
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<OfflineSyncEngine>().PullAsync(CreateRoutingManifest(WfsSource));

        Assert.Equal(["query city:parks"], wfs.Requests);
    }

    private static OfflineSourceDescriptor WfsSource { get; } =
        CreateSource(FeatureProtocolIds.Wfs, new SourceLocator { TypeName = "city:parks" });

    private static OfflineSourceDescriptor GrpcSource { get; } =
        CreateSource(FeatureProtocolIds.Grpc, new SourceLocator { ServiceId = "trees", LayerId = 0 });

    private static OfflineSourceDescriptor CreateSource(string protocol, SourceLocator locator) => new()
    {
        SourceId = protocol,
        Source = new SourceDescriptor { Id = protocol, Protocol = protocol, Locator = locator },
    };

    private static OfflinePackageManifest CreateRoutingManifest(params OfflineSourceDescriptor[] sources)
        => new() { PackageId = PackageId, Sources = sources };

    private static OfflineChangeJournalEntry EditOf(OfflineSourceDescriptor source, string operationId)
        => UpdateName(operationId, 1, "changed") with
        {
            SourceId = source.SourceId,
            Source = new FeatureSource
            {
                TypeName = source.Source.Locator.TypeName,
                ServiceId = source.Source.Locator.ServiceId,
                LayerId = source.Source.Locator.LayerId,
            },
        };

    private static OfflineSyncEngine CreateRoutingEngine(ProtocolClient[] clients, IOfflineChangeJournal journal)
    {
        var store = new FakeOfflineStore();
        return new OfflineSyncEngine(clients, clients, new OfflineSyncStores(store, journal, store));
    }

    private static async Task<OfflineSyncRunResult> SyncThroughServicesAsync(
        ProtocolClient[] clients, IOfflineChangeJournal journal, params OfflineSourceDescriptor[] sources)
    {
        var services = CreateServices(journal);
        foreach (var client in clients)
        {
            services.AddSingleton<IHonuaFeatureQueryClient>(client);
            services.AddSingleton<IHonuaFeatureEditClient>(client);
        }

        await using var provider = services.BuildServiceProvider();
        return await provider.GetRequiredService<IOfflineSyncRunner>().SyncAsync(CreateRoutingManifest(sources));
    }

    private static ServiceCollection CreateServices(IOfflineChangeJournal journal)
    {
        var services = new ServiceCollection();
        var store = new FakeOfflineStore();
        services.AddSingleton<IOfflineFeatureStore>(store);
        services.AddSingleton<IOfflineSyncCheckpointStore>(store);
        services.AddSingleton(journal);
        services.AddHonuaOffline();
        return services;
    }

    private class ProtocolClient(string protocol) : IHonuaFeatureQueryClient, IHonuaFeatureEditClient
    {
        public string ProviderName => protocol;

        public FeatureEditCapabilities EditCapabilities { get; } = new() { SupportsUpdates = true };

        public List<string> Requests { get; } = [];

        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
            FeatureQueryRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            Requests.Add($"query {NameOf(request.Source)}");
            yield return ServerPage([1]);
        }

        public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
            => AcceptEdit("edit", request);

        protected Task<FeatureEditResponse> AcceptEdit(string operation, FeatureEditRequest request)
        {
            Requests.Add($"{operation} {NameOf(request.Source)}");
            return Task.FromResult(new FeatureEditResponse { UpdateResults = [new FeatureEditResult { Succeeded = true }] });
        }

        private static string? NameOf(FeatureSource source) => source.TypeName ?? source.ServiceId;
    }

    private sealed class KeyedProtocolClient(string protocol) : ProtocolClient(protocol), IHonuaIdempotentFeatureEditClient
    {
        public Task<FeatureEditResponse> ApplyIdempotentEditsAsync(
            FeatureEditRequest request, string idempotencyKey, CancellationToken cancellationToken = default)
            => AcceptEdit("keyed edit", request);
    }
}
