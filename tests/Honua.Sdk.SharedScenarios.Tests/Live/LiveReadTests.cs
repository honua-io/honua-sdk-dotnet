using Honua.Sdk.SharedScenarios.Tests.Offline;
using Honua.Sdk.SharedScenarios.Tests.Scenarios;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

/// <summary>Reads a layer of 50,250 features completely and compares it with the answer key.</summary>
[Collection(LiveServerCollection.Name)]
[Trait("Category", "Live")]
public sealed class LiveReadTests(LiveServer server)
{
    private const int SmallPage = 500;
    private const int PageAboveTheServerLimit = 5_000;
    private static readonly PublishedLayer Layer = PublishedLayer.Points50K;

    private long ExpectedCount => server.Environment.Expected("layers.points_50k.count").GetInt64();

    private string? ExpectedIds => server.Environment.Expected("layers.points_50k.idsSha256").GetString();

    [LiveTheory]
    [InlineData(FeatureProtocolIds.Grpc)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService)]
    public async Task CountAndIdList_MatchTheAnswerKey(string protocol)
    {
        using var timeout = LiveServer.CreateTimeout();
        var client = QueryClient(protocol);
        var query = new FeatureQueryRequest { Source = Layer.SourceFor(protocol) };

        var count = await client.QueryAsync(query with { ReturnCountOnly = true }, timeout.Token);
        var ids = await client
            .QueryPagesAsync(query with { ReturnIdsOnly = true }, timeout.Token)
            .SelectMany(page => page.ObjectIds)
            .ToArrayAsync(timeout.Token);

        Assert.Equal(ExpectedCount, count.NumberMatched);
        Assert.Equal(ExpectedCount, ids.Length);
        Assert.Equal(ExpectedIds, IdHash.OfNumbers(ids));
    }

    // These protocols have no request for ids alone, so the list is a read without fields and geometry.
    [LiveTheory]
    [InlineData(FeatureProtocolIds.OgcFeatures)]
    [InlineData(FeatureProtocolIds.Wfs)]
    public async Task CountAndIdList_ReadFromPages_MatchTheAnswerKey(string protocol)
    {
        using var timeout = LiveServer.CreateTimeout();
        var query = new FeatureQueryRequest
        {
            Source = Layer.SourceFor(protocol),
            Fields = ["category"],
            IncludeGeometry = false,
            PageSize = PageAboveTheServerLimit
        };

        var first = await QueryClient(protocol).QueryAsync(query with { Limit = 1, PageSize = null }, timeout.Token);
        var rows = await Rows.CollectAsync(QueryClient(protocol).QueryPagesAsync(query, timeout.Token));

        Assert.Equal(ExpectedCount, first.NumberMatched);
        AssertComplete(rows);
    }

    [LiveTheory]
    [InlineData(FeatureProtocolIds.Grpc, SmallPage)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, SmallPage)]
    [InlineData(FeatureProtocolIds.OgcFeatures, SmallPage)]
    [InlineData(FeatureProtocolIds.Wfs, SmallPage)]
    [InlineData(FeatureProtocolIds.Grpc, PageAboveTheServerLimit)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService, PageAboveTheServerLimit)]
    [InlineData(FeatureProtocolIds.OgcFeatures, PageAboveTheServerLimit)]
    [InlineData(FeatureProtocolIds.Wfs, PageAboveTheServerLimit)]
    public async Task EveryPage_ReturnsEveryFeatureOnce(string protocol, int pageSize)
    {
        using var timeout = LiveServer.CreateTimeout();
        var query = new FeatureQueryRequest { Source = Layer.SourceFor(protocol), PageSize = pageSize };
        var rows = new Rows();
        var pages = 0;

        await foreach (var page in QueryClient(protocol).QueryPagesAsync(query, timeout.Token))
        {
            rows.Add(page);
            pages++;
        }

        AssertComplete(rows);
        // The server chooses the pages of a gRPC stream, so only its own limit is certain.
        Assert.True(pages > ExpectedCount / PageAboveTheServerLimit, $"The read used {pages} pages.");
    }

    [LiveFact]
    public async Task GrpcStream_WithASlowReader_ReturnsEveryFeatureOnce()
    {
        using var timeout = LiveServer.CreateTimeout();
        var query = new FeatureQueryRequest { Source = Layer.SourceFor(FeatureProtocolIds.Grpc), PageSize = SmallPage };
        var rows = new Rows();

        await foreach (var page in server.Clients.Grpc.QueryPagesAsync(query, timeout.Token))
        {
            rows.Add(page);
            await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
        }

        AssertComplete(rows);
    }

    [LiveTheory]
    [InlineData(FeatureProtocolIds.Grpc)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService)]
    [InlineData(FeatureProtocolIds.OgcFeatures)]
    [InlineData(FeatureProtocolIds.Wfs)]
    public async Task OfflinePull_StoresEveryFeature(string protocol)
    {
        using var timeout = LiveServer.CreateTimeout();
        using var offline = new OfflineLayer(
            server.Clients, Layer, new OfflineSettings { EditTransport = protocol, PageSize = SmallPage });

        await offline.DownloadAsync(timeout.Token);

        Assert.Equal(ExpectedCount, offline.Local.Ids.Count);
        Assert.Equal(ExpectedIds, IdHash.OfNumbers(offline.Local.Ids));
    }

    private IHonuaFeatureQueryClient QueryClient(string protocol)
        => (IHonuaFeatureQueryClient)server.Clients.ClientFor(protocol);

    private void AssertComplete(Rows rows)
    {
        Assert.Equal(ExpectedCount, rows.Features.Count);
        Assert.Equal(ExpectedIds, rows.IdsHash);
        Assert.False(rows.HasMore);
    }
}
