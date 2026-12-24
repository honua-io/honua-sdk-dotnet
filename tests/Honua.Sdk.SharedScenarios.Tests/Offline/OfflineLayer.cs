using System.Diagnostics.CodeAnalysis;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.SharedScenarios.Tests.Live;
using Honua.Sdk.SharedScenarios.Tests.Reading;

namespace Honua.Sdk.SharedScenarios.Tests.Offline;

internal sealed record OfflineSettings
{
    public string EditTransport { get; init; } = FeatureProtocolIds.GeoServicesFeatureService;

    /// <summary>False when the application registers an edit client that has no call with an idempotency key.</summary>
    public bool SendsIdempotencyKeys { get; init; } = true;

    public int? PageSize { get; init; }

    public OfflineSyncEngineOptions Engine { get; init; } = new();
}

/// <summary>One layer that is available offline, with its local rows and its queue of edits in files on the device.</summary>
internal sealed class OfflineLayer : IDisposable
{
    private const string Package = "conformance";
    private static readonly string[] Protocols =
    [
        FeatureProtocolIds.Grpc, FeatureProtocolIds.GeoServicesFeatureService, FeatureProtocolIds.OgcFeatures, FeatureProtocolIds.Wfs
    ];

    private readonly DirectoryInfo _device = Directory.CreateTempSubdirectory("honua-offline-");
    private readonly ManualClock _clock = new();
    private readonly ClientSet _clients;
    private readonly OfflineSettings _settings;
    private readonly OfflinePackageManifest _manifest;

    public OfflineLayer(ClientSet clients, PublishedLayer layer, OfflineSettings settings)
    {
        _clients = clients;
        _settings = settings;
        _manifest = new OfflinePackageManifest
        {
            PackageId = Package,
            Sources =
            [
                new OfflineSourceDescriptor
                {
                    SourceId = layer.Name,
                    PageSize = settings.PageSize,
                    Source = new SourceDescriptor
                    {
                        Id = layer.Name,
                        Protocol = settings.EditTransport,
                        Locator = layer.LocatorFor(settings.EditTransport)
                    }
                }
            ]
        };
        RestartApplication();
    }

    public LocalReplica Local { get; private set; }

    public EditQueue Queue { get; private set; }

    /// <summary>Called whenever a page is stored or a batch of edits is sent.</summary>
    public Action Progressed { get; set; } = () => { };

    public Task<OfflineSyncRunResult> SynchronizeAsync(CancellationToken cancellationToken)
        => Engine(_settings.Engine).SyncAsync(_manifest, cancellationToken);

    public Task<OfflinePushResult> DrainAsync(CancellationToken cancellationToken)
        => Engine(_settings.Engine).PushAsync(Package, cancellationToken);

    public void Dispose() => _device.Delete(recursive: true);

    /// <summary>Reads the rows and the queue from their files again, as an application does when it starts.</summary>
    [MemberNotNull(nameof(Local), nameof(Queue))]
    private void RestartApplication()
    {
        Local = new LocalReplica(Path.Join(_device.FullName, "rows.jsonl")) { PageStored = () => Progressed() };
        Queue = new EditQueue(Path.Join(_device.FullName, "edits.jsonl"), _clock) { BatchSent = () => Progressed() };
    }

    /// <summary>Drains again after each retry delay until nothing is queued. A queue that never empties ends after a few attempts.</summary>
    public async Task DrainUntilEmptyAsync(CancellationToken cancellationToken)
    {
        const int mostAttempts = 10;
        for (var attempt = 0; attempt < mostAttempts && Queue.UnsentCount > 0; attempt++)
        {
            await DrainAsync(cancellationToken).ConfigureAwait(false);
            WaitForRetry();
        }
    }

    /// <summary>Moves the clock of the device until an edit that was held for retry is ready.</summary>
    public void WaitForRetry() => _clock.Advance(_settings.Engine.RetryDelay);

    public async Task DownloadAsync(CancellationToken cancellationToken)
    {
        var result = await SynchronizeAsync(cancellationToken).ConfigureAwait(false);
        if (result.Pull.Failures.Count > 0)
        {
            throw new InvalidOperationException($"The download failed: {result.Pull.Failures[0].Reason}");
        }
    }

    public Task QueueStatusAsync(long objectId, string status, CancellationToken cancellationToken)
        => QueueAsync(OfflineEditOperationKind.Update, entry => entry with
        {
            Feature = new FeatureEditFeature { ObjectId = objectId, Attributes = Json.Fields(("status", status)) },
            BaseFeatures = Local.Snapshot(objectId)
        }, cancellationToken);

    public Task QueueAddAsync(FeatureEditFeature feature, CancellationToken cancellationToken)
        => QueueAsync(OfflineEditOperationKind.Add, entry => entry with { Feature = feature }, cancellationToken);

    public Task QueueDeleteAsync(IReadOnlyList<long> objectIds, CancellationToken cancellationToken)
        => QueueAsync(OfflineEditOperationKind.Delete, entry => entry with
        {
            DeleteObjectIds = objectIds,
            BaseFeatures = Local.Snapshot(objectIds)
        }, cancellationToken);

    /// <summary>Releases the edits in conflict and synchronizes again with the given winner.</summary>
    public async Task ResolveAsync(OfflineConflictStrategy winner, CancellationToken cancellationToken)
    {
        foreach (var conflict in await Queue.ListConflictsAsync(Package, cancellationToken).ConfigureAwait(false))
        {
            await Queue.ResolveConflictAsync(conflict.OperationId, cancellationToken).ConfigureAwait(false);
            await Queue.MarkPendingAsync(conflict.OperationId, cancellationToken).ConfigureAwait(false);
        }

        await Engine(_settings.Engine with { ConflictStrategy = winner }).SyncAsync(_manifest, cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<OfflineConflictEnvelope>> ConflictsAsync(CancellationToken cancellationToken)
        => Queue.ListConflictsAsync(Package, cancellationToken);

    private Task QueueAsync(
        OfflineEditOperationKind kind,
        Func<OfflineChangeJournalEntry, OfflineChangeJournalEntry> describe,
        CancellationToken cancellationToken)
        => Queue.EnqueueAsync(describe(new OfflineChangeJournalEntry
        {
            OperationId = Guid.NewGuid().ToString(),
            PackageId = Package,
            SourceId = _manifest.Sources[0].SourceId,
            Source = _manifest.Sources[0].Source.ToFeatureSource(),
            OperationKind = kind
        }), cancellationToken);

    private IEnumerable<IHonuaFeatureEditClient> EditClients => Protocols.Select(_clients.ClientFor).Cast<IHonuaFeatureEditClient>();

    private OfflineSyncEngine Engine(OfflineSyncEngineOptions options)
    {
        RestartApplication();
        return new OfflineSyncEngine(
            Protocols.Select(_clients.ClientFor).Cast<IHonuaFeatureQueryClient>(),
            _settings.SendsIdempotencyKeys
                ? EditClients
                : EditClients.Select(client => new UnkeyedEditClient(client)),
            new OfflineSyncStores(Local, Queue, Local) { ConflictStore = Queue, Options = options with { Clock = _clock } });
    }
}
