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
            if (page.ServedBy is { } servedBy && !servedBy.Equals(request) && !requested.Add(servedBy))
            {
                throw page.CreateIncompleteFailure(AlreadyRead($"Page {pageNumber} was redirected"));
            }

            yield return page.Page;

            if (page.CreateNextRequest is null || pageNumber >= maxPages)
            {
                yield break;
            }

            var next = page.CreateNextRequest();
            var isUnexpectedlyEmpty = page.RowCount == 0 && !page.MayBeEmpty;
            if (isUnexpectedlyEmpty || !requested.Add(next))
            {
                if (rowsRead >= page.ExpectedRows)
                {
                    yield break;
                }

                throw page.CreateIncompleteFailure(isUnexpectedlyEmpty
                    ? $"The server returned an empty page {pageNumber} but reported more results. The result is incomplete."
                    : AlreadyRead($"Page {pageNumber} points"));
            }

            request = next;
        }
    }

    private static string AlreadyRead(string linkedFrom)
        => $"{linkedFrom} to a page that was already read. The result is incomplete.";
}

internal sealed record LinkedPage<TPage, TRequest>(TPage Page, int RowCount, Func<TRequest>? CreateNextRequest)
    where TRequest : class
{
    public long? ExpectedRows { get; init; }

    public TRequest? ServedBy { get; init; }

    public bool MayBeEmpty { get; init; }

    public Func<string, HonuaException> CreateIncompleteFailure { get; init; } = static message => HonuaResponseReader.Default.Invalid(message);
}
