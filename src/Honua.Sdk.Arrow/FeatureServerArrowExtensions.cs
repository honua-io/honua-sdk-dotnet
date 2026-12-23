// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Apache.Arrow;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.Arrow;

/// <summary>Query specification for streaming Apache Arrow record batches from a GeoServices FeatureServer layer.</summary>
public sealed record FeatureServerArrowQuery
{
    /// <summary>FeatureServer service identifier.</summary>
    public required string ServiceId { get; init; }

    /// <summary>Layer identifier within the FeatureServer service.</summary>
    public required int LayerId { get; init; }

    /// <summary>Optional query parameters; the format is Arrow, <c>ResultRecordCount</c> is the page size and <c>MaxPages</c> ends the read early.</summary>
    public FeatureServerQueryParams? Query { get; init; }
}

/// <summary>Apache Arrow columnar streaming extensions for <see cref="IHonuaFeatureServerClient"/>.</summary>
public static class FeatureServerArrowExtensions
{
    /// <summary>Reads every matching row of a FeatureServer layer as Apache Arrow record batches; callers own disposing each batch.</summary>
    public static IAsyncEnumerable<RecordBatch> QueryArrowBatchesAsync(
        this IHonuaFeatureServerClient client,
        string serviceId,
        int layerId,
        CancellationToken cancellationToken = default)
        => client.QueryArrowBatchesAsync(
            new FeatureServerArrowQuery { ServiceId = serviceId, LayerId = layerId },
            cancellationToken);

    /// <summary>Reads every matching row of a FeatureServer layer as Apache Arrow record batches; callers own disposing each batch.</summary>
    public static async IAsyncEnumerable<RecordBatch> QueryArrowBatchesAsync(
        this IHonuaFeatureServerClient client,
        FeatureServerArrowQuery request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.ServiceId);

        var query = request.Query ?? new FeatureServerQueryParams();
        var firstPage = query with { Format = FeatureServerFormat.Arrow, ResultOffset = query.ResultOffset ?? 0 };
        var reader = new ArrowPageReader(client, request.ServiceId, request.LayerId);
        var pages = LinkPager.ReadPagesAsync<IReadOnlyList<RecordBatch>, FeatureServerQueryParams>(
            firstPage, reader.ReadAsync, query.MaxPages, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            var yielded = 0;
            try
            {
                while (yielded < page.Count)
                {
                    yield return page[yielded++];
                }
            }
            finally
            {
                foreach (var unread in page.Skip(yielded))
                {
                    unread.Dispose();
                }
            }
        }
    }
}
