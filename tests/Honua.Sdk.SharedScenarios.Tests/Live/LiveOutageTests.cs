using System.Net;
using Honua.Sdk.Offline;
using Honua.Sdk.SharedScenarios.Tests.Offline;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

/// <summary>Keeps a device away from the server for longer than the attempt limit of the offline engine.</summary>
[Collection(LiveServerCollection.Name)]
[Trait("Category", "Live")]
public sealed class LiveOutageTests(LiveServer server)
{
    private const string Edited = "edited offline";

    [LiveTheory]
    [InlineData(FeatureProtocolIds.Grpc)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService)]
    public async Task Sync_LongOutageThenReconnect_DeliversTheEdit(string protocol)
    {
        using var timeout = LiveServer.CreateTimeout();
        await using var layer = await DisposableLayer.CreateAsync(server, timeout.Token);
        var network = new Network();
        await using var clients = new ClientSet(server.Environment, new ClientSettings
        {
            ApiKey = server.Environment.ApiKey,
            PrimaryHandler = () => new NetworkHandler(network)
        });
        using var device = new OfflineLayer(clients, layer.Names, new OfflineSettings { EditTransport = protocol });
        await device.DownloadAsync(timeout.Token);
        var id = device.Local.Ids.First();
        await device.QueueStatusAsync(id, Edited, timeout.Token);
        device.Local.SetStatus(id, Edited);

        network.IsRefusing = true;
        await device.SynchronizeAsync(timeout.Token);
        network.IsRefusing = false;
        network.IsSignedOut = true;
        for (var sync = 0; sync <= new OfflineSyncEngineOptions().MaxAttempts; sync++)
        {
            device.WaitForRetry();
            var result = await device.SynchronizeAsync(timeout.Token);
            Assert.Equal((1, 0), (result.Push.PendingChangeCount, result.Push.FailedChangeCount));
        }

        network.IsSignedOut = false;
        device.WaitForRetry();
        var reconnected = await device.SynchronizeAsync(timeout.Token);

        Assert.True(reconnected.Succeeded);
        Assert.Equal(1, reconnected.Push.Succeeded);
        Assert.Equal(Edited, device.Local.Status(id));
        Assert.Equal(Edited, await ReadStatusAsync(layer, id, timeout.Token));
    }

    private async Task<string?> ReadStatusAsync(DisposableLayer layer, long id, CancellationToken cancellationToken)
    {
        var client = (IHonuaFeatureQueryClient)server.Clients.FeatureServer;
        var page = await client.QueryAsync(
            new FeatureQueryRequest
            {
                Source = layer.Names.SourceFor(FeatureProtocolIds.GeoServicesFeatureService),
                FeatureIds = [id.ToString(CultureInfo.InvariantCulture)]
            },
            cancellationToken);
        return Assert.Single(page.Features).Attributes["status"].GetString();
    }

    private sealed class Network
    {
        public bool IsRefusing { get; set; }

        public bool IsSignedOut { get; set; }
    }

    private sealed class NetworkHandler(Network network) : DelegatingHandler(new SocketsHttpHandler { AllowAutoRedirect = false })
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => network switch
            {
                { IsRefusing: true } => throw new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused"),
                { IsSignedOut: true } => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized) { RequestMessage = request }),
                _ => base.SendAsync(request, cancellationToken)
            };
    }
}
