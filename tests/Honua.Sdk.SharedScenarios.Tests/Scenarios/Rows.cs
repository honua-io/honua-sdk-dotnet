using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>What a caller received from a read.</summary>
internal sealed class Rows
{
    private readonly List<FeatureRecord> _features = [];

    public IReadOnlyList<FeatureRecord> Features => _features;

    public IReadOnlyList<long> Ids => _features.Select(IdOf).ToArray();

    public bool HasMore { get; private set; }

    public string IdsHash => IdHash.OfNumbers(Ids);

    public static Rows Of(FeatureQueryResult result)
    {
        var rows = new Rows();
        rows.Add(result);
        return rows;
    }

    public static async Task<Rows> CollectAsync(IAsyncEnumerable<FeatureQueryResult> pages)
    {
        var rows = new Rows();
        await foreach (var page in pages.ConfigureAwait(false))
        {
            rows.Add(page);
        }

        return rows;
    }

    public void Add(FeatureQueryResult page)
    {
        _features.AddRange(page.Features);
        HasMore = page.HasMoreResults;
    }

    /// <summary>The object id of a row. WFS puts the type name in front of it.</summary>
    public static long IdOf(FeatureRecord feature)
        => long.Parse(
            (feature.Id ?? throw new InvalidOperationException("A returned row has no id.")).Split('.')[^1],
            CultureInfo.InvariantCulture);
}
