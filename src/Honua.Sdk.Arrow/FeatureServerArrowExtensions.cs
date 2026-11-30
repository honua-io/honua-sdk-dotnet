// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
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

    /// <summary>Optional FeatureServer query parameters; output format is forced to Arrow.</summary>
    public FeatureServerQueryParams? Query { get; init; }
}

/// <summary>Apache Arrow columnar streaming extensions for <see cref="IHonuaFeatureServerClient"/>.</summary>
public static class FeatureServerArrowExtensions
{
    /// <summary>Queries a FeatureServer layer as Apache Arrow record batches; callers own disposing each batch.</summary>
    public static IAsyncEnumerable<RecordBatch> QueryArrowBatchesAsync(
        this IHonuaFeatureServerClient client,
        string serviceId,
        int layerId,
        CancellationToken cancellationToken = default)
        => client.QueryArrowBatchesAsync(
            new FeatureServerArrowQuery { ServiceId = serviceId, LayerId = layerId },
            cancellationToken);

    /// <summary>Queries a FeatureServer layer as Apache Arrow record batches; callers own disposing each batch.</summary>
    public static async IAsyncEnumerable<RecordBatch> QueryArrowBatchesAsync(
        this IHonuaFeatureServerClient client,
        FeatureServerArrowQuery request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.ServiceId);

        var arrowQuery = (request.Query ?? new FeatureServerQueryParams()) with { Format = FeatureServerFormat.Arrow };
        var stream = await client.QueryStreamAsync(
            request.ServiceId,
            request.LayerId,
            arrowQuery,
            cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            await foreach (var batch in HonuaArrowStreamReader.ReadArrowBatchesAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                yield return batch;
            }
        }
    }
}
