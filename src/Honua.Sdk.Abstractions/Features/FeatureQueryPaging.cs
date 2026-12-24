// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;

namespace Honua.Sdk.Abstractions.Features;

internal static class FeatureQueryPaging
{
    public static int? RowsPerPage(this FeatureQueryBase query)
        => query is { PageSize: { } pageSize, Limit: { } limit }
            ? Math.Min(pageSize, limit)
            : query.PageSize ?? query.Limit;

    public static async IAsyncEnumerable<FeatureQueryResult> TakeRequestedAsync(
        this IAsyncEnumerable<FeatureQueryResult> pages,
        FeatureQueryBase query,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = query.Limit;
        if (remaining is <= 0)
        {
            yield break;
        }

        var pagesRead = 0;
        await foreach (var page in pages.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return remaining is { } budget ? page.TrimTo(budget) : page;
            remaining -= Math.Max(page.Features.Count, page.ObjectIds.Count);
            pagesRead++;
            if (remaining is <= 0 || pagesRead == query.MaxPages)
            {
                yield break;
            }
        }
    }

    public static async Task<FeatureQueryResult> CollectRowsAsync(
        this IAsyncEnumerable<FeatureQueryResult> pages, string providerName, CancellationToken cancellationToken)
    {
        var features = new List<FeatureRecord>();
        var objectIds = new List<long>();
        var result = new FeatureQueryResult { ProviderName = providerName, Features = features, ObjectIds = objectIds };
        await foreach (var page in pages.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            features.AddRange(page.Features);
            objectIds.AddRange(page.ObjectIds);
            result = result with
            {
                ProviderName = page.ProviderName,
                NumberMatched = result.NumberMatched ?? page.NumberMatched,
                NumberReturned = features.Count,
                ObjectIdFieldName = result.ObjectIdFieldName ?? page.ObjectIdFieldName,
                Extent = result.Extent ?? page.Extent,
                Crs = result.Crs ?? page.Crs,
                HasMoreResults = page.HasMoreResults
            };
        }

        return result;
    }

    public static IEnumerable<FeatureQueryResult> SplitInto(this FeatureQueryResult page, int? pageSize)
    {
        if (pageSize is not { } size || page.Features.Count <= size)
        {
            return [page];
        }

        return page.Features.Chunk(size).Select((features, index) => page with
        {
            Features = features,
            NumberReturned = features.Length,
            HasMoreResults = page.HasMoreResults || (index + 1) * size < page.Features.Count,
        });
    }

    public static FeatureQueryResult TrimTo(this FeatureQueryResult page, int limit)
    {
        if (page.Features.Count <= limit && page.ObjectIds.Count <= limit)
        {
            return page;
        }

        return page with
        {
            Features = page.Features.Take(limit).ToArray(),
            ObjectIds = page.ObjectIds.Take(limit).ToArray(),
            NumberReturned = Math.Min(page.Features.Count, limit),
            HasMoreResults = true
        };
    }
}
