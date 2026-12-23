// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;

namespace Honua.Sdk.Abstractions.Http;

internal static class LinkPager
{
    public static async IAsyncEnumerable<TPage> ReadPagesAsync<TPage, TRequest>(
        TRequest firstRequest,
        Func<TRequest, CancellationToken, Task<LinkedPage<TPage, TRequest>>> readPage,
        int? maxPages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
        where TRequest : class
    {
        var requested = new HashSet<TRequest> { firstRequest };
        var request = firstRequest;
        long rowsRead = 0;

        for (var pageNumber = 1; ; pageNumber++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = await readPage(request, cancellationToken).ConfigureAwait(false);
            rowsRead += page.RowCount;
            if (page.ServedBy is { } servedBy)
            {
                requested.Add(servedBy);
            }

            yield return page.Page;

            if (page.CreateNextRequest is null || pageNumber == maxPages)
            {
                yield break;
            }

            var next = page.CreateNextRequest();
            if (page.RowCount == 0 || !requested.Add(next))
            {
                if (rowsRead >= page.ExpectedRows)
                {
                    yield break;
                }

                throw new InvalidOperationException(page.RowCount == 0
                    ? $"The server returned an empty page {pageNumber} but reported more results. The result is incomplete."
                    : $"Page {pageNumber} points to a page that was already read. The result is incomplete.");
            }

            request = next;
        }
    }
}

internal sealed record LinkedPage<TPage, TRequest>(TPage Page, int RowCount, Func<TRequest>? CreateNextRequest)
    where TRequest : class
{
    public long? ExpectedRows { get; init; }

    public TRequest? ServedBy { get; init; }
}
