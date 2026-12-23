// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Runtime.CompilerServices;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.OData.Internal;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.OData;

public sealed partial class HonuaODataClient
{
    /// <summary>Streams the pages of a query by following same-origin <c>@odata.nextLink</c> cursors.</summary>
    public async IAsyncEnumerable<ODataEntityPage> QueryPagesAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var parts = ODataObjectIds.InSeveralRequests(query);
        var pages = parts is [var only]
            ? ReadPagesAsync(entitySet, only, _options.MaxAutoPages, cancellationToken)
            : ReadPartsAsync(entitySet, parts, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            yield return page;
        }
    }

    // A next link continues one part of the list, so a page of a longer list does not offer it.
    private async IAsyncEnumerable<ODataEntityPage> ReadPartsAsync(
        string entitySet, IReadOnlyList<ODataQueryOptions?> parts, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pagesRead = 0;
        ODataEntityPage? unreturned = null;
        for (var index = 0; index < parts.Count; index++)
        {
            await foreach (var page in ReadPagesAsync(entitySet, parts[index], maxPages: null, cancellationToken).ConfigureAwait(false))
            {
                if (unreturned is not null && page.Entities.Count > 0)
                {
                    yield return unreturned with { HasMoreResults = true };
                    unreturned = null;
                }

                unreturned ??= page with { NextLink = null, HasMoreResults = false };
                if (++pagesRead == _options.MaxAutoPages)
                {
                    yield return unreturned with { HasMoreResults = page.NextLink is not null || index < parts.Count - 1 };
                    yield break;
                }
            }
        }

        if (unreturned is not null)
        {
            yield return unreturned;
        }
    }

    /// <summary>Retrieves the raw matching entity count from <c>/$count</c>.</summary>
    public async Task<long> GetCountAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default)
    {
        long count = 0;
        foreach (var part in ODataObjectIds.InSeveralRequests(query))
        {
            var uri = ODataUriBuilder.BuildCountUri(_basePath, entitySet, part);
            count += part is not null && ODataBatchRead.IsTooLong(uri, Address)
                ? await ReadCountOfPageAsync(entitySet, part, cancellationToken).ConfigureAwait(false)
                : await ReadCountAsync(uri, cancellationToken).ConfigureAwait(false);
        }

        return count;
    }

    private async Task<long> ReadCountAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation(ODataVersionHeader, ODataVersionValue);
        request.Headers.Accept.ParseAdd("text/plain");
        var (_, body) = await SendAndReadStringAsync(request, cancellationToken).ConfigureAwait(false);
        var trimmed = body.Trim();
        return long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
            ? count
            : throw ODataResponseParser.Reader.Invalid($"Invalid OData $count response: '{trimmed}'.", body);
    }

    // The server does not answer /$count in a batch.
    private async Task<long> ReadCountOfPageAsync(string entitySet, ODataQueryOptions query, CancellationToken cancellationToken)
    {
        var countOnly = query with { Count = true, Top = 0, Skip = null, OrderBy = null };
        var page = await QueryEntitiesAsync(entitySet, countOnly, cancellationToken).ConfigureAwait(false);
        return page.Count ?? throw ODataResponseParser.Reader.Invalid("The OData response does not state the count that was asked for.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var batch = ODataBatchRead.WrapTooLong(request, Address);
        if (batch is null)
        {
            return await _http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        }

        using var response = await _http.SendOrFailAsync(batch, cancellationToken).ConfigureAwait(false);
        var body = await ReadBoundedStringAsync(response, cancellationToken).ConfigureAwait(false);
        ODataResponseParser.EnsureSuccess(response, body);
        return ODataBatchRead.Unwrap(response, body);
    }
}
