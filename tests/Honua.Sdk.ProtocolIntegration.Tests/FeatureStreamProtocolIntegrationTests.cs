using System.Text.Json;
using System.Threading.Channels;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;

namespace Honua.Sdk.ProtocolIntegration.Tests;

[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class FeatureStreamProtocolIntegrationTests(ProtocolIntegrationFixture fixture) : IAsyncLifetime
{
    private const int OtherLayerId = 1;

    private readonly ProtocolIntegrationFixture _fixture = fixture;
    private readonly List<(int LayerId, long ObjectId)> _added = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var layer in _added.ToLookup(feature => feature.LayerId, feature => feature.ObjectId))
        {
            await Edits.ApplyEditsAsync(new FeatureEditRequest { Source = Layer(layer.Key), DeleteObjectIds = [.. layer] });
        }
    }

    [ProtocolIntegrationFact]
    public async Task Subscription_AcrossADroppedConnection_ReceivesEachChangeOfItsLayerOnce()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        await using var connection = new DroppableConnection(_fixture.BaseUri);
        await using var reader = new StreamReader(CreateClient(connection.Address), Subscription, timeout.Token);
        var duplicateFilter = new FeatureStreamEventProcessor();
        await reader.NextAsync(FeatureStreamEventKind.Subscribed, timeout.Token);

        var changed = new List<long>();
        var delivered = new List<(long ObjectId, FeatureStreamEventDecision Decision)>();
        var firstOwnObjectId = await AddAsync(OtherLayerId, timeout.Token);
        for (var round = 0; round < 3; round++)
        {
            await AddAsync(OtherLayerId, timeout.Token);
            changed.Add(await AddAsync(_fixture.Options.LayerId, timeout.Token));
            changed.Add(await AddAsync(_fixture.Options.LayerId, timeout.Token));
            FeatureStreamEvent change;
            do
            {
                change = await reader.NextAsync(FeatureStreamEventKind.Insert, timeout.Token);
                delivered.Add((change.ObjectId!.Value, duplicateFilter.Process(change).Decision));
            }
            while (change.ObjectId != changed[^1]);

            connection.Drop();
        }

        // A change that an earlier test made can still arrive, because the server publishes changes after it answers the edit.
        Assert.Equal(
            changed.Select(objectId => (objectId, FeatureStreamEventDecision.Accepted)),
            delivered.Where(change => change.ObjectId >= firstOwnObjectId));
    }

    [ProtocolIntegrationFact]
    public Task Subscription_StartedAfterAStoredSequenceNumber_ReceivesOnlyLaterChanges()
        => AssertResumesAfterAsync(stored => Subscription with { StartAfterSequenceNumber = stored.SequenceNumber });

    [ProtocolIntegrationFact]
    public Task Subscription_StartedAfterAStoredSequenceToken_ReceivesOnlyLaterChanges()
        => AssertResumesAfterAsync(stored => Subscription with { StartAfterSequenceToken = stored.SequenceToken });

    private async Task AssertResumesAfterAsync(Func<FeatureStreamEvent, FeatureStreamSubscribeRequest> resume)
    {
        using var timeout = _fixture.CreateTimeoutScope();
        FeatureStreamEvent stored;
        await using (var reader = new StreamReader(CreateClient(_fixture.BaseUri), Subscription, timeout.Token))
        {
            await reader.NextAsync(FeatureStreamEventKind.Subscribed, timeout.Token);
            var added = await AddAsync(_fixture.Options.LayerId, timeout.Token);
            do
            {
                stored = await reader.NextAsync(FeatureStreamEventKind.Insert, timeout.Token);
            }
            while (stored.ObjectId != added);
        }

        var later = await AddAsync(_fixture.Options.LayerId, timeout.Token);
        await using var restarted = new StreamReader(CreateClient(_fixture.BaseUri), resume(stored), timeout.Token);

        Assert.Equal(later, (await restarted.NextAsync(FeatureStreamEventKind.Insert, timeout.Token)).ObjectId);
    }

    private FeatureStreamSubscribeRequest Subscription => new()
    {
        SubscriptionId = "watched-layer",
        Source = Layer(_fixture.Options.LayerId),
    };

    private IHonuaFeatureEditClient Edits => (IHonuaFeatureEditClient)_fixture.FeatureServerClient;

    private FeatureSource Layer(int layerId) => new() { ServiceId = _fixture.Options.ServiceName, LayerId = layerId };

    private HonuaFeatureStreamClient CreateClient(Uri address)
        => new(new HonuaFeatureStreamClientOptions
        {
            BaseAddress = address,
            ApiKey = _fixture.Options.ApiKey,
            BearerToken = _fixture.Options.BearerToken,
        });

    private async Task<long> AddAsync(int layerId, CancellationToken cancellationToken)
    {
        var response = await Edits.ApplyEditsAsync(
            new FeatureEditRequest
            {
                Source = Layer(layerId),
                Adds =
                [
                    new FeatureEditFeature
                    {
                        Attributes = new Dictionary<string, JsonElement> { ["name"] = JsonElement.Parse("\"stream test\"") },
                        Geometry = JsonElement.Parse("""{"x":-157.8,"y":21.3,"spatialReference":{"wkid":4326}}"""),
                    },
                ],
            },
            cancellationToken);
        var added = Assert.Single(response.AddResults);
        Assert.True(added.Succeeded, added.Error?.Message);
        _added.Add((layerId, added.ObjectId!.Value));
        return added.ObjectId.Value;
    }

    private sealed class StreamReader : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop;
        private readonly HonuaFeatureStreamClient _client;
        private readonly Channel<FeatureStreamEvent> _received = Channel.CreateUnbounded<FeatureStreamEvent>();
        private readonly Task _reading;

        public StreamReader(HonuaFeatureStreamClient client, FeatureStreamSubscribeRequest request, CancellationToken cancellationToken)
        {
            _client = client;
            _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _reading = ReadAsync(request, _stop.Token);
        }

        public async Task<FeatureStreamEvent> NextAsync(FeatureStreamEventKind kind, CancellationToken cancellationToken)
        {
            while (true)
            {
                var featureEvent = await _received.Reader.ReadAsync(cancellationToken);
                if (featureEvent.Kind == kind)
                {
                    return featureEvent;
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            await _reading;
            await _client.DisposeAsync();
            _stop.Dispose();
        }

        private async Task ReadAsync(FeatureStreamSubscribeRequest request, CancellationToken cancellationToken)
        {
            try
            {
                await foreach (var featureEvent in _client.SubscribeAsync(request, cancellationToken))
                {
                    _received.Writer.TryWrite(featureEvent);
                }

                _received.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                _received.Writer.TryComplete(ex);
            }
        }
    }
}
