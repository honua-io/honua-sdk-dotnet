using Honua.Sdk.Offline.Tests.Histories;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

/// <summary>Plays the first generated histories against a layer on the server, with the same faults as in memory.</summary>
[Collection(LiveServerCollection.Name)]
[Trait("Category", "Live")]
public sealed class LiveHistoryTests(LiveServer server)
{
    private const int HistoryCount = 40;

    [LiveTheory]
    [InlineData(FeatureProtocolIds.Grpc)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService)]
    public async Task GeneratedHistories_KeepEveryRuleOfOfflineSync(string protocol)
    {
        using var timeout = LiveServer.CreateTimeout();
        async Task<string?> FindBrokenRuleAsync(History history)
        {
            await using var layer = await DisposableLayer.CreateAsync(server, timeout.Token);
            return await HistoryRun.FindBrokenRuleAsync(history, new LiveHistoryServer(server, layer, protocol));
        }

        foreach (var history in Enumerable.Range(1, HistoryCount).Select(History.Generate))
        {
            if (await FindBrokenRuleAsync(history) is not null)
            {
                Assert.Fail(await HistoryRun.DescribeSmallestAsync(history, FindBrokenRuleAsync));
            }
        }
    }
}
