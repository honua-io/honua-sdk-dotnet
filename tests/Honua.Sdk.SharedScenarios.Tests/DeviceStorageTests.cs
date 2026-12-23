using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.SharedScenarios.Tests.Offline;
using Honua.Sdk.SharedScenarios.Tests.Reading;

namespace Honua.Sdk.SharedScenarios.Tests;

public sealed class DeviceStorageTests : IDisposable
{
    private readonly DirectoryInfo _device = Directory.CreateTempSubdirectory("honua-device-");
    private readonly ManualClock _clock = new();

    public void Dispose() => _device.Delete(recursive: true);

    [Fact]
    public async Task Rows_AreTheSameAfterARestart()
    {
        var rows = OpenRows();
        await rows.SaveFeaturesAsync(PageOf(1, 2));
        rows.SetStatus(2, "edited");
        await rows.DeleteFeaturesAsync("package", "source", [], [1]);

        var reopened = OpenRows();

        Assert.Equal([2L], reopened.Ids);
        Assert.Equal("edited", reopened.Status(2));
    }

    [Fact]
    public async Task ClaimedEdit_IsReadyAgainAfterARestart()
    {
        var queue = OpenQueue();
        await queue.EnqueueAsync(Edit);
        Assert.Single(await queue.GetPendingAsync("package", 10));
        Assert.Empty(await queue.GetPendingAsync("package", 10));

        var reopened = Assert.Single(await OpenQueue().GetPendingAsync("package", 10));

        Assert.Equal("closed", reopened.Feature!.Attributes["status"].GetString());
    }

    [Fact]
    public async Task EditWithARetryTime_WaitsForTheClock()
    {
        var queue = OpenQueue();
        await queue.EnqueueAsync(Edit);
        await queue.MarkRetryAsync(new OfflineRetryCheckpoint
        {
            OperationId = Edit.OperationId,
            PackageId = "package",
            SourceId = "source",
            AttemptCount = 3,
            RetryAfterUtc = _clock.GetUtcNow().AddMinutes(1)
        });

        Assert.Empty(await OpenQueue().GetPendingAsync("package", 10));
        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(3, Assert.Single(await OpenQueue().GetPendingAsync("package", 10)).AttemptCount);
    }

    private static OfflineChangeJournalEntry Edit { get; } = new()
    {
        OperationId = "edit",
        PackageId = "package",
        SourceId = "source",
        Source = new FeatureSource { ServiceId = "parks", LayerId = 0 },
        OperationKind = OfflineEditOperationKind.Update,
        Feature = new FeatureEditFeature { ObjectId = 1, Attributes = Json.Fields(("status", "closed")) }
    };

    private static OfflineFeaturePage PageOf(params long[] ids) => new()
    {
        PackageId = "package",
        SourceId = "source",
        Source = new SourceDescriptor { Id = "source", Protocol = FeatureProtocolIds.Grpc, Locator = new SourceLocator() },
        RefreshId = "refresh",
        Result = new FeatureQueryResult
        {
            Features = ids.Select(id => new FeatureRecord
            {
                Id = id.ToString(CultureInfo.InvariantCulture),
                Attributes = Json.Fields(("status", "open"))
            }).ToArray()
        }
    };

    private LocalReplica OpenRows() => new(Path.Join(_device.FullName, "rows.jsonl"));

    private EditQueue OpenQueue() => new(Path.Join(_device.FullName, "edits.jsonl"), _clock);
}
