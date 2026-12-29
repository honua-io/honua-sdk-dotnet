using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>One client that many callers use at once.</summary>
internal static class LoadScenarios
{
    private const int WindowSize = 100;

    public static Task ShareOneClientAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("read", async () =>
        {
            using var connections = new ConnectionMeter(run.Environment.Proxy);
            var inUseBefore = connections.Read().InUse;
            var windowCount = run.Environment.Expected("queries.windows64.windowCount").GetInt32();
            var reader = run.Reader;
            var kept = new List<Task<FeatureQueryResult>>();
            var cancelled = new List<Task>();
            for (var window = 0; window < windowCount; window++)
            {
                if (window % 2 == 0)
                {
                    kept.Add(ReadWindowAsync(reader, window, cancellationToken));
                }
                else
                {
                    cancelled.Add(ReadAndCancelAsync(reader, window, cancellationToken));
                }
            }

            try
            {
                var windows = await Task.WhenAll(kept).ConfigureAwait(false);
                run.Observations["evenWindowsIdsSha256"] = windows.Select(window => Rows.Of(window).IdsHash).ToArray();
            }
            finally
            {
                await Task.WhenAll(cancelled).ConfigureAwait(false);
            }

            var open = await connections.ReadAfterReleaseAsync(inUseBefore, cancellationToken).ConfigureAwait(false);
            if (open is { InUse: 0, Idle: 0 })
            {
                throw new InvalidOperationException("The runtime reports no connection to the server, so the count says nothing.");
            }

            run.Observations["connectionsInUse"] = open.InUse - inUseBefore;
        });

    private static Task<FeatureQueryResult> ReadWindowAsync(LayerReader reader, int window, CancellationToken cancellationToken)
        => reader.CollectAsync(
            ConformanceLayers.Points50K,
            new SourceQuery { OrderBy = reader.ObjectIdOrder, Offset = window * WindowSize, Limit = WindowSize },
            cancellationToken);

    private static async Task ReadAndCancelAsync(LayerReader reader, int window, CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var read = ReadWindowAsync(reader, window, cancellation.Token);
        await cancellation.CancelAsync().ConfigureAwait(false);
        try
        {
            await read.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The caller asked for this end.
        }
    }
}
