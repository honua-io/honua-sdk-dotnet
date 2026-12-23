// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin;

internal static class AdminCatalogWalker
{
    internal readonly record struct Slice<T>(IReadOnlyList<T> Items, int Page, int Total);

    private sealed record PageNumber(int Value);

    internal static async Task<IReadOnlyList<T>> ReadAllAsync<T>(
        Func<int, CancellationToken, Task<Slice<T>>> readPage, CancellationToken cancellationToken)
    {
        var collected = new List<T>();
        var pages = LinkPager.ReadPagesAsync<Slice<T>, PageNumber>(
            new PageNumber(AdminCatalogQuery.DefaultPage), ReadLinkedPageAsync, maxPages: null, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            collected.AddRange(page.Items);
        }

        return collected;

        async Task<LinkedPage<Slice<T>, PageNumber>> ReadLinkedPageAsync(PageNumber request, CancellationToken token)
        {
            var page = await readPage(request.Value, token).ConfigureAwait(false);
            var isLast = collected.Count + page.Items.Count >= page.Total;
            var isOnlyPage = isLast && collected.Count == 0;
            if (page.Items.Count > 0 && page.Page < request.Value && !isOnlyPage)
            {
                throw HonuaResponseReader.Default.Invalid(
                    $"Admin catalog pagination did not advance (requested page {request.Value}, server reported page {page.Page}).");
            }

            return new(page, page.Items.Count, isLast ? null : () => new PageNumber(page.Page + 1));
        }
    }
}
