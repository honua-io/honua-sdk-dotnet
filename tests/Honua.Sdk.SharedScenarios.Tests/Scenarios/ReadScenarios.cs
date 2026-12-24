using System.Diagnostics;
using Honua.Sdk.SharedScenarios.Tests.Live;
using Honua.Sdk.SharedScenarios.Tests.Offline;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>Whole-layer reads: every read path, page sizes, long reads and a path prefix.</summary>
internal static class ReadScenarios
{
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromSeconds(3);

    public static Task ReadEverythingAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("read", async () =>
        {
            var ids = await ReadIdsAsync(run, cancellationToken).ConfigureAwait(false);
            run.Observations["rowCount"] = ids.Count;
            run.Observations["distinctIdCount"] = ids.Distinct().Count();
            run.Observations["idsSha256"] = IdHash.OfNumbers(ids);
        });

    public static Task ChangePageSizeAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("read", async () =>
        {
            var pageSize = run.Case.Parameters["pageSize"].GetInt32();
            var ids = run.Case.Text("path") == "offline-download"
                ? await DownloadIdsAsync(run, pageSize, cancellationToken).ConfigureAwait(false)
                : (await Rows.CollectAsync(run.Reader.StreamAsync(
                    ConformanceLayers.Points50K, new PagedQuery(pageSize), cancellationToken)).ConfigureAwait(false)).Ids;
            run.Observations["rowCount"] = ids.Count;
            run.Observations["idsSha256"] = IdHash.OfNumbers(ids);
        });

    public static async Task ReadPastOneHundredPagesAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var received = new Rows();
        var errorKind = "none";
        var started = Stopwatch.GetTimestamp();
        try
        {
            await foreach (var page in (await StartLongReadAsync(run, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false))
            {
                received.Add(page);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            errorKind = IsLimit(exception) ? "limit" : "other";
            await run.StepAsync("read", () => Task.FromException(exception)).ConfigureAwait(false);
        }

        var duration = Stopwatch.GetElapsedTime(started);
        run.Observations["outlastedTimeout"] = duration > ShortTimeout
            && await run.Traffic.CountFaultsAsync("delay", cancellationToken).ConfigureAwait(false) > 0;
        var finished = errorKind == "none" ? received : new Rows();
        run.Observations["errorKind"] = errorKind;
        run.Observations["rowCount"] = finished.Ids.Count;
        run.Observations["distinctIdCount"] = finished.Ids.Distinct().Count();
        run.Observations["idsSha256"] = finished.IdsHash;
        run.Observations["reportedPartial"] = finished.HasMore;
        run.Observations["invalidRowCount"] = InvalidCount(run, received.Ids);
    }

    public static Task ReadUnderPathPrefixAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("read", async () =>
        {
            var clients = run.Connect(new ClientSettings
            {
                Address = run.Environment.Prefixed,
                ApiKey = run.Environment.ApiKey
            });
            try
            {
                var rows = Rows.Of(await clients.ReaderFor(run.Case.Transport)
                    .CollectAsync(ConformanceLayers.Points50K, new SourceQuery(), cancellationToken)
                    .ConfigureAwait(false));
                run.Observations["rowCount"] = rows.Ids.Count;
                run.Observations["idsSha256"] = rows.IdsHash;
            }
            finally
            {
                var requests = await run.Traffic.FirstOriginAsync(cancellationToken).ConfigureAwait(false);
                run.Observations["outsidePrefixCount"] = requests
                    .Count(request => !request.Path.StartsWith("/gis/", StringComparison.Ordinal));
            }
        });

    private static async Task<IReadOnlyList<long>> ReadIdsAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        const int layer = ConformanceLayers.Points50K;
        switch (run.Case.Text("readPath"))
        {
            case "table":
                return await run.Reader.TableIdsAsync(layer, cancellationToken).ToArrayAsync(cancellationToken).ConfigureAwait(false);
            case "stream":
                var pages = run.Reader.StreamAsync(layer, new SourceQuery(), cancellationToken);
                return (await Rows.CollectAsync(pages).ConfigureAwait(false)).Ids;
            default:
                var result = await run.Reader.CollectAsync(layer, new SourceQuery(), cancellationToken).ConfigureAwait(false);
                return Rows.Of(result).Ids;
        }
    }

    private static async Task<IReadOnlyList<long>> DownloadIdsAsync(
        ScenarioRun run, int pageSize, CancellationToken cancellationToken)
    {
        using var offline = new OfflineLayer(run.Clients, PublishedLayer.Replica, new OfflineSettings { PageSize = pageSize });
        await offline.DownloadAsync(cancellationToken).ConfigureAwait(false);
        return offline.Local.Ids.ToArray();
    }

    private static async Task<IAsyncEnumerable<FeatureQueryResult>> StartLongReadAsync(
        ScenarioRun run, CancellationToken cancellationToken)
    {
        const int layer = ConformanceLayers.Points100K;
        var pageSize = run.Case.Parameters["pageSize"];
        var usesDefaultPages = pageSize.ValueKind == JsonValueKind.String;
        switch (run.Case.Text("mode"))
        {
            case "caller-cap":
                const int callerLimit = 1000;
                return usesDefaultPages
                    ? AsPageAsync(run.Reader.CollectAsync(
                        layer, new SourceQuery { OrderBy = run.Reader.ObjectIdOrder, Limit = callerLimit }, cancellationToken))
                    : TakeRowsAsync(
                        run.Reader.StreamAsync(
                            layer, new PagedQuery(pageSize.GetInt32()) { OrderBy = run.Reader.ObjectIdOrder }, cancellationToken),
                        callerLimit);
            case "slow-stream":
                await run.Traffic.ArmAsync(
                    new { kind = "delay", milliseconds = 60, times = "until-cleared" }, cancellationToken).ConfigureAwait(false);
                var reader = run.Connect(new ClientSettings { ApiKey = run.Environment.ApiKey, Timeout = ShortTimeout })
                    .ReaderFor(run.Case.Transport);
                return Outlasting(Pages(reader), run.Case.Transport == "grpc");
            default:
                return Pages(run.Reader);
        }

        IAsyncEnumerable<FeatureQueryResult> Pages(LayerReader reader) => usesDefaultPages
            ? reader.StreamAsync(layer, new SourceQuery(), cancellationToken)
            : reader.StreamAsync(layer, new PagedQuery(pageSize.GetInt32()), cancellationToken);
    }

    private static async IAsyncEnumerable<FeatureQueryResult> AsPageAsync(Task<FeatureQueryResult> result)
    {
        yield return await result.ConfigureAwait(false);
    }

    /// <summary>Stops at the caller's limit, as an application does that sets a page size itself.</summary>
    private static async IAsyncEnumerable<FeatureQueryResult> TakeRowsAsync(
        IAsyncEnumerable<FeatureQueryResult> pages, int limit)
    {
        await foreach (var page in pages.ConfigureAwait(false))
        {
            limit -= page.Features.Count;
            yield return page;
            if (limit <= 0)
            {
                yield break;
            }
        }
    }

    /// <summary>Makes a stream that is one response outlast the timeout, by a caller that takes its time with every page.</summary>
    private static async IAsyncEnumerable<FeatureQueryResult> Outlasting(
        IAsyncEnumerable<FeatureQueryResult> pages, bool isOneResponse)
    {
        await foreach (var page in pages.ConfigureAwait(false))
        {
            if (isOneResponse)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(60)).ConfigureAwait(false);
            }

            yield return page;
        }
    }

    private static bool IsLimit(Exception exception)
        => exception is HonuaException && exception.Message.Contains("limit", StringComparison.OrdinalIgnoreCase);

    private static int InvalidCount(ScenarioRun run, IReadOnlyList<long> ids)
    {
        var first = run.Environment.Expected("layers.points_100k.firstId").GetInt64();
        var last = run.Environment.Expected("layers.points_100k.lastId").GetInt64();
        var seen = new HashSet<long>();
        return ids.Count(id => !seen.Add(id) || id < first || id > last);
    }
}
