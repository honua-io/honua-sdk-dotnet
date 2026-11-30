// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Apache.Arrow;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.Arrow;

/// <summary>Apache Arrow columnar streaming extensions for <see cref="IHonuaOgcFeaturesClient"/>.</summary>
public static class OgcFeaturesArrowExtensions
{
    /// <summary>Queries an OGC API Features collection as Apache Arrow record batches; callers own disposing each batch.</summary>
    public static IAsyncEnumerable<RecordBatch> GetItemsArrowBatchesAsync(
        this IHonuaOgcFeaturesClient client,
        string collectionId,
        CancellationToken cancellationToken = default)
        => client.GetItemsArrowBatchesAsync(collectionId, null, cancellationToken);

    /// <summary>Queries an OGC API Features collection as Apache Arrow record batches; callers own disposing each batch.</summary>
    public static async IAsyncEnumerable<RecordBatch> GetItemsArrowBatchesAsync(
        this IHonuaOgcFeaturesClient client,
        string collectionId,
        OgcItemsParams? query,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(collectionId);

        var arrowQuery = (query ?? new OgcItemsParams()) with { Format = OgcFeaturesFormat.Arrow };
        var stream = await client.GetItemsStreamAsync(collectionId, arrowQuery, cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            await foreach (var batch in HonuaArrowStreamReader.ReadArrowBatchesAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                yield return batch;
            }
        }
    }
}
