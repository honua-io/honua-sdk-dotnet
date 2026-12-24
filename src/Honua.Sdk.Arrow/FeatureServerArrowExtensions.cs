// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Apache.Arrow;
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
    public static IAsyncEnumerable<RecordBatch> QueryArrowBatchesAsync(
        this IHonuaFeatureServerClient client,
        FeatureServerArrowQuery request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.ServiceId);

        var query = request.Query ?? new FeatureServerQueryParams();
        var reader = new ArrowPageReader<FeatureServerQueryParams>(new(
            (page, cancellation) => client.QueryStreamAsync(request.ServiceId, request.LayerId, page, cancellation),
            static page => page.ResultOffset ?? 0,
            static (page, offset) => page with { ResultOffset = offset },
            // Equal pages of chosen fields can hold different rows, unless the query asks for distinct ones.
            static page => page.OutFields is null or "*" || page.ReturnDistinctValues is true));
        return reader.ReadBatchesAsync(
            query with { Format = FeatureServerFormat.Arrow, ResultOffset = query.ResultOffset ?? 0 }, query.MaxPages, cancellationToken);
    }
}
