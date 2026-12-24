// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Apache.Arrow;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.Arrow;

/// <summary>Apache Arrow columnar streaming extensions for <see cref="IHonuaOgcFeaturesClient"/>.</summary>
public static class OgcFeaturesArrowExtensions
{
    /// <summary>Reads every item of an OGC API Features collection as Apache Arrow record batches; callers own disposing each batch.</summary>
    public static IAsyncEnumerable<RecordBatch> GetItemsArrowBatchesAsync(
        this IHonuaOgcFeaturesClient client,
        string collectionId,
        CancellationToken cancellationToken = default)
        => client.GetItemsArrowBatchesAsync(collectionId, null, cancellationToken);

    /// <summary>Reads every matching item of an OGC API Features collection as Apache Arrow record batches; callers own disposing each batch.</summary>
    public static IAsyncEnumerable<RecordBatch> GetItemsArrowBatchesAsync(
        this IHonuaOgcFeaturesClient client,
        string collectionId,
        OgcItemsParams? query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(collectionId);

        var firstPage = (query ?? new OgcItemsParams()) with { Format = OgcFeaturesFormat.Arrow };
        var reader = new ArrowPageReader<OgcItemsParams>(new(
            (page, cancellation) => client.GetItemsStreamAsync(collectionId, page, cancellation),
            static page => page.Offset ?? 0,
            static (page, offset) => page with { Offset = offset },
            // OGC API Features does not define an offset, so a server may ignore it and return the first page forever.
            static _ => true));
        return reader.ReadBatchesAsync(firstPage, firstPage.MaxPages, cancellationToken);
    }
}
