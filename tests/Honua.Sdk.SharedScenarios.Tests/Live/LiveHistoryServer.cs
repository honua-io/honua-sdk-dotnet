using Honua.Sdk.Offline.Tests.Histories;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Scenarios;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

/// <summary>A disposable layer as the server of a history. The other user edits it over gRPC.</summary>
internal sealed class LiveHistoryServer(LiveServer server, DisposableLayer layer, string protocol) : IHistoryServer
{
    private readonly FeatureSource _otherUser = layer.Names.SourceFor(FeatureProtocolIds.Grpc);

    public IHonuaFeatureQueryClient QueryClient => (IHonuaFeatureQueryClient)server.Clients.ClientFor(protocol);

    public IHonuaIdempotentFeatureEditClient EditClient => (IHonuaIdempotentFeatureEditClient)server.Clients.ClientFor(protocol);

    public SourceDescriptor Source { get; } = new()
    {
        Id = layer.Names.Name,
        Protocol = protocol,
        Locator = layer.Names.LocatorFor(protocol)
    };

    public async Task<IReadOnlyDictionary<string, HistoryRow>> ReadAsync(CancellationToken cancellationToken)
    {
        var pages = server.Clients.Grpc.QueryPagesAsync(new FeatureQueryRequest { Source = _otherUser }, cancellationToken);
        var rows = await Rows.CollectAsync(pages).ConfigureAwait(false);
        return rows.Features.ToDictionary(row => Rows.IdOf(row).ToString(CultureInfo.InvariantCulture), HistoryRow.From);
    }

    public Task UpdateAsync(string id, string field, string value, CancellationToken cancellationToken)
        => EditAsync(new FeatureEditRequest
        {
            Source = _otherUser,
            Updates = [new FeatureEditFeature { Id = id, Attributes = Json.Fields((field, value)) }]
        }, cancellationToken);

    public Task DeleteAsync(string id, CancellationToken cancellationToken)
        => EditAsync(new FeatureEditRequest { Source = _otherUser, DeleteIds = [id] }, cancellationToken);

    private async Task EditAsync(FeatureEditRequest request, CancellationToken cancellationToken)
    {
        var receipt = await server.Clients.Grpc.ApplyEditsAsync(request, cancellationToken).ConfigureAwait(false);
        if (!receipt.Succeeded)
        {
            throw new InvalidOperationException("The server refused the edit of the other user.");
        }
    }
}
