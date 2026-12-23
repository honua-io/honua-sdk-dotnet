using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Scenarios;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Offline;

/// <summary>The rows an application keeps on the device, by object id.</summary>
internal sealed class LocalReplica : IOfflineFeatureStore, IOfflineSyncCheckpointStore
{
    private readonly SortedDictionary<long, Dictionary<string, JsonElement>> _rows = [];
    private readonly Dictionary<long, string> _refreshes = [];
    private readonly Dictionary<string, OfflineSyncCheckpoint> _checkpoints = [];

    public Action PageStored { get; set; } = () => { };

    public IReadOnlyCollection<long> Ids => _rows.Keys;

    public string RowsHash => IdHash.OfText(_rows.Select(row => string.Join('|', new[]
    {
        row.Key.ToString(CultureInfo.InvariantCulture),
        Guid.Parse(row.Value["globalid"].GetString()!).ToString("D"),
        row.Value["name"].GetString(),
        row.Value["status"].GetString(),
        Json.NumberText(row.Value["amount"])
    })));

    public string? Status(long objectId)
        => _rows.TryGetValue(objectId, out var row) ? row["status"].GetString() : null;

    /// <summary>The rows with these ids as they are now.</summary>
    public FeatureRecord[] Snapshot(params IEnumerable<long> objectIds) => objectIds
        .Where(_rows.ContainsKey)
        .Select(id => new FeatureRecord
        {
            Id = id.ToString(CultureInfo.InvariantCulture),
            Attributes = new Dictionary<string, JsonElement>(_rows[id])
        })
        .ToArray();

    public void SetStatus(long objectId, string status) => _rows[objectId]["status"] = Json.From(status);

    public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
    {
        foreach (var feature in page.Result.Features)
        {
            var id = Rows.IdOf(feature);
            _rows[id] = new(feature.Attributes);
            _refreshes[id] = page.RefreshId;
        }

        PageStored();
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
        string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<OfflineFeatureKey>>(_rows.Keys
            .Where(id => _refreshes[id] != refreshId)
            .Select(id => new OfflineFeatureKey { ObjectId = id, Id = id.ToString(CultureInfo.InvariantCulture) })
            .ToArray());

    public Task DeleteFeaturesAsync(
        string packageId,
        string sourceId,
        IReadOnlyList<string> featureIds,
        IReadOnlyList<long> objectIds,
        CancellationToken cancellationToken = default)
    {
        foreach (var id in objectIds.Concat(featureIds.Select(id => long.Parse(id, CultureInfo.InvariantCulture))))
        {
            _rows.Remove(id);
            _refreshes.Remove(id);
        }

        return Task.CompletedTask;
    }

    public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(
        string packageId, string sourceId, CancellationToken cancellationToken = default)
        => Task.FromResult(_checkpoints.GetValueOrDefault(sourceId));

    public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        _checkpoints[checkpoint.SourceId] = checkpoint;
        return Task.CompletedTask;
    }
}
