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

    public OfflineSyncEngineOptions Engine { get; init; } = new() { RetryDelay = TimeSpan.Zero };
}

/// <summary>One layer that is available offline, with its local rows and its queue of edits.</summary>
internal sealed class OfflineLayer(ClientSet clients, PublishedLayer layer, OfflineSettings settings)
{
    private const string Package = "conformance";
    private static readonly string[] Protocols =
    [
        FeatureProtocolIds.Grpc, FeatureProtocolIds.GeoServicesFeatureService, FeatureProtocolIds.OgcFeatures, FeatureProtocolIds.Wfs
    ];

    private readonly OfflinePackageManifest _manifest = new()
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

    public LocalReplica Local { get; } = new();

    public EditQueue Queue { get; } = new();

    public Task<OfflineSyncRunResult> SynchronizeAsync(CancellationToken cancellationToken)
        => Engine(settings.Engine).SyncAsync(_manifest, cancellationToken);

    public Task<OfflinePushResult> DrainAsync(CancellationToken cancellationToken)
        => Engine(settings.Engine).PushAsync(Package, cancellationToken);

    /// <summary>Drains again until nothing is queued. A queue that never empties ends after a few attempts.</summary>
    public async Task DrainUntilEmptyAsync(CancellationToken cancellationToken)
    {
        const int mostAttempts = 10;
        for (var attempt = 0; attempt < mostAttempts && Queue.UnsentCount > 0; attempt++)
        {
            await DrainAsync(cancellationToken).ConfigureAwait(false);
        }
    }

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

        await Engine(settings.Engine with { ConflictStrategy = winner }).SyncAsync(_manifest, cancellationToken).ConfigureAwait(false);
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

    private IEnumerable<IHonuaFeatureEditClient> EditClients => Protocols.Select(clients.ClientFor).Cast<IHonuaFeatureEditClient>();

    private OfflineSyncEngine Engine(OfflineSyncEngineOptions options) => new(
        Protocols.Select(clients.ClientFor).Cast<IHonuaFeatureQueryClient>(),
        settings.SendsIdempotencyKeys
            ? EditClients
            : EditClients.Select(client => new UnkeyedEditClient(client)),
        new OfflineSyncStores(Local, Queue, Local) { ConflictStore = Queue, Options = options });
}
