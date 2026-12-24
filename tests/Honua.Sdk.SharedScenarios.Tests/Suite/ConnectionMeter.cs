using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>Counts the open connections to one origin with the runtime's own metric.</summary>
internal sealed class ConnectionMeter : IDisposable
{
    private static readonly TimeSpan LongestRelease = TimeSpan.FromSeconds(5);

    private readonly MeterListener _listener = new();
    private readonly Uri _origin;
    private ConnectionCount _count = new(0, 0);

    public ConnectionMeter(Uri origin)
    {
        _origin = origin;
        _listener.InstrumentPublished = static (instrument, listener) =>
        {
            if (instrument is { Meter.Name: "System.Net.Http", Name: "http.client.open_connections" })
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>(Add);
        _listener.Start();
    }

    public ConnectionCount Read()
    {
        _count = new ConnectionCount(0, 0);
        _listener.RecordObservableInstruments();
        return _count;
    }

    /// <summary>Counts once the reads have let go of their connections, which happens shortly after they end, or after a few seconds.</summary>
    public async Task<ConnectionCount> ReadAfterReleaseAsync(long expectedInUse, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var count = Read();
        while (count.InUse > expectedInUse && Stopwatch.GetElapsedTime(started) < LongestRelease)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken).ConfigureAwait(false);
            count = Read();
        }

        return count;
    }

    public void Dispose() => _listener.Dispose();

    private void Add(Instrument instrument, long connections, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
    {
        var labels = tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value?.ToString());
        if (labels["server.address"] != _origin.Host || labels["server.port"] != _origin.Port.ToString(CultureInfo.InvariantCulture))
        {
            return;
        }

        _count = labels["http.connection.state"] == "active"
            ? _count with { InUse = _count.InUse + connections }
            : _count with { Idle = _count.Idle + connections };
    }
}

/// <summary>Connections that a request holds, and those that are open without one.</summary>
internal sealed record ConnectionCount(long InUse, long Idle);
