// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Apache.Arrow;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Arrow;

internal sealed record ArrowPageSource<TQuery>(
    Func<TQuery, CancellationToken, Task<Stream>> OpenPageAsync,
    Func<TQuery, int> OffsetOf,
    Func<TQuery, int, TQuery> StartAt,
    Func<TQuery, bool> RowsDiffer)
    where TQuery : class;

internal sealed class ArrowPageReader<TQuery>(ArrowPageSource<TQuery> source)
    where TQuery : class
{
    private readonly HashSet<string> _readPages = new(StringComparer.Ordinal);

    public async IAsyncEnumerable<RecordBatch> ReadBatchesAsync(
        TQuery firstPage, int? maxPages, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pages = LinkPager.ReadPagesAsync<IReadOnlyList<RecordBatch>, TQuery>(firstPage, ReadAsync, maxPages, cancellationToken);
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
                HonuaArrowStreamReader.DisposeAll(page.Skip(yielded));
            }
        }
    }

    // An Arrow page does not say whether more rows match, so only an empty page ends the read.
    private async Task<LinkedPage<IReadOnlyList<RecordBatch>, TQuery>> ReadAsync(
        TQuery query, CancellationToken cancellationToken)
    {
        var stream = await source.OpenPageAsync(query, cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var batches = await HonuaArrowStreamReader.ReadAllArrowBatchesAsync(stream, cancellationToken).ConfigureAwait(false);
            var rowCount = batches.Sum(batch => batch.Length);
            if (rowCount > 0 && RepeatsAPage(batches, query))
            {
                HonuaArrowStreamReader.DisposeAll(batches);
                throw HonuaResponseReader.Default.Invalid(
                    $"The source returned a page it already returned at offset {source.OffsetOf(query)}, so it ignores the offset. " +
                    "The result is incomplete.");
            }

            return new(batches, rowCount, rowCount == 0
                ? null
                : () => source.StartAt(query, checked(source.OffsetOf(query) + rowCount)));
        }
    }

    // Rows are only known to differ from each other when every field is present or the query asks for distinct rows.
    private bool RepeatsAPage(IReadOnlyList<RecordBatch> batches, TQuery query)
        => source.RowsDiffer(query) && !_readPages.Add(Fingerprint(batches));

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
