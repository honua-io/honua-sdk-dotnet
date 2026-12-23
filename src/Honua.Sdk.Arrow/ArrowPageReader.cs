// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Apache.Arrow;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.Arrow;

internal sealed class ArrowPageReader(IHonuaFeatureServerClient client, string serviceId, int layerId)
{
    private readonly HashSet<string> _readPages = new(StringComparer.Ordinal);

    // An Arrow page does not say whether more rows match, so only an empty page ends the read.
    public async Task<LinkedPage<IReadOnlyList<RecordBatch>, FeatureServerQueryParams>> ReadAsync(
        FeatureServerQueryParams query, CancellationToken cancellationToken)
    {
        var stream = await client.QueryStreamAsync(serviceId, layerId, query, cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var batches = await HonuaArrowStreamReader.ReadAllArrowBatchesAsync(stream, cancellationToken).ConfigureAwait(false);
            var rowCount = batches.Sum(batch => batch.Length);
            if (rowCount > 0 && RepeatsAPage(batches, query))
            {
                HonuaArrowStreamReader.DisposeAll(batches);
                throw HonuaResponseReader.Default.Invalid(
                    $"The source returned a page it already returned at resultOffset {query.ResultOffset}, so it ignores resultOffset. " +
                    "The result is incomplete.");
            }

            return new(batches, rowCount, rowCount == 0
                ? null
                : () => query with { ResultOffset = checked(query.ResultOffset + rowCount) });
        }
    }

    // Rows are only known to differ from each other when every field is present or the query asks for distinct rows.
    private bool RepeatsAPage(IReadOnlyList<RecordBatch> batches, FeatureServerQueryParams query)
        => (query.OutFields is null or "*" || query.ReturnDistinctValues is true) && !_readPages.Add(Fingerprint(batches));

    private static string Fingerprint(IReadOnlyList<RecordBatch> batches)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var column in batches.SelectMany(batch => batch.Arrays))
        {
            AppendBuffers(hash, column.Data);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void AppendBuffers(IncrementalHash hash, ArrayData data)
    {
        foreach (var buffer in data.Buffers)
        {
            hash.AppendData(BitConverter.GetBytes(buffer.Length));
            hash.AppendData(buffer.Span);
        }

        if (data.Dictionary is { } dictionary)
        {
            AppendBuffers(hash, dictionary);
        }

        foreach (var child in data.Children ?? [])
        {
            AppendBuffers(hash, child);
        }
    }
}
