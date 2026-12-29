using System.Runtime.CompilerServices;

namespace Honua.Sdk.SharedScenarios.Tests.Reading;

/// <summary>Reads and edits through the SDK's provider-neutral source.</summary>
internal abstract class SourceReader : LayerReader
{
    protected abstract IHonuaSource Open(int layer);

    public override Task<FeatureQueryResult> CollectAsync(int layer, SourceQuery query, CancellationToken cancellationToken)
        => Open(layer).QueryAllAsync(query, cancellationToken);

    public override IAsyncEnumerable<FeatureQueryResult> StreamAsync(
        int layer, SourceQuery query, CancellationToken cancellationToken)
        => Open(layer).QueryPagesAsync(query, cancellationToken);

    public override Task<FeatureEditResponse> EditAsync(
        int layer, FeatureEditRequest request, CancellationToken cancellationToken)
        => Open(layer).ApplyEditsAsync(request, cancellationToken);
}

/// <summary>Windows a query that the SDK does not page itself.</summary>
internal static class Windows
{
    public delegate Task<FeatureQueryResult> ReadWindow(int offset, int count, CancellationToken cancellationToken);

    public static async IAsyncEnumerable<FeatureQueryResult> ReadAsync(
        int size, ReadWindow read, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var offset = 0;
        while (true)
        {
            var window = await read(offset, size, cancellationToken).ConfigureAwait(false);
            yield return window;
            offset += window.Features.Count;
            if (window.Features.Count == 0 || !window.HasMoreResults)
            {
                yield break;
            }
        }
    }
}
