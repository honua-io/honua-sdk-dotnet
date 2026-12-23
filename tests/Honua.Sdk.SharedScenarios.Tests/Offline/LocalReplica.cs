using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Scenarios;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Offline;

/// <summary>The rows an application keeps in a file on the device, by object id.</summary>
internal sealed class LocalReplica : IOfflineFeatureStore, IOfflineSyncCheckpointStore
{
    private readonly ChangeLog<StoredRow> _file;
    private readonly SortedDictionary<long, Dictionary<string, JsonElement>> _rows = [];
    private readonly Dictionary<long, string> _refreshes = [];
    private readonly Dictionary<string, OfflineSyncCheckpoint> _checkpoints = [];

    public LocalReplica(string path)
    {
        _file = new ChangeLog<StoredRow>(path);
        foreach (var row in _file.ReadAll())
        {
            Apply(row);
        }
    }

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

    public void SetStatus(long objectId, string status)
        => Save([new StoredRow(objectId, new(_rows[objectId]) { ["status"] = Json.From(status) }, _refreshes[objectId])]);

    public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
    {
        Save(page.Result.Features.Select(feature => new StoredRow(Rows.IdOf(feature), new(feature.Attributes), page.RefreshId)).ToArray());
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
        Save(objectIds
            .Concat(featureIds.Select(id => long.Parse(id, CultureInfo.InvariantCulture)))
            .Select(id => new StoredRow(id, Attributes: null, RefreshId: null))
            .ToArray());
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

    private void Save(StoredRow[] rows)
    {
        _file.Append(rows);
        foreach (var row in rows)
        {
            Apply(row);
        }
    }

    private void Apply(StoredRow row)
    {
        _rows.Remove(row.Id);
        _refreshes.Remove(row.Id);
        if (row is { Attributes: { } attributes, RefreshId: { } refreshId })
        {
            _rows[row.Id] = attributes;
            _refreshes[row.Id] = refreshId;
        }
    }

    /// <summary>A row as it is after a change, without attributes when it was deleted.</summary>
    private sealed record StoredRow(long Id, Dictionary<string, JsonElement>? Attributes, string? RefreshId);
}
