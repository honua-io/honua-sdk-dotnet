// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.OData.Internal;

// Writes the object ids of a query into its filter. The server limits how many values one filter may list.
internal static class ODataObjectIds
{
    private const string NoFeature = "ObjectId lt 0 and ObjectId gt 0";
    private static readonly IdListLimit RequestLimit = new(Count: 1000);

    public static ODataQueryOptions? InOneRequest(ODataQueryOptions? query)
        => Split(query) is [var only]
            ? only
            : throw new NotSupportedException(
                $"One OData request can name {RequestLimit.Count} object ids. Read a longer list with QueryPagesAsync or GetCountAsync.");

    public static IReadOnlyList<ODataQueryOptions?> InSeveralRequests(ODataQueryOptions? query)
    {
        var parts = Split(query);
        if (parts.Length > 1 && NeedsOneAnswer(query!))
        {
            throw new NotSupportedException(
                "This id list is too long for one request, and rows that arrive in several answers have no common order, window or total. " +
                "Leave out OrderBy, Top, Skip, Count, Apply, SkipToken, DeltaToken and TrackChanges, or select fewer ids.");
        }

        return parts;
    }

    private static ODataQueryOptions?[] Split(ODataQueryOptions? query)
        => query is { ObjectIds: { } ids }
            ? [.. LongIdList.Split(ids, RequestLimit).Select(part => WithFilter(query, part))]
            : [query];

    private static ODataQueryOptions WithFilter(ODataQueryOptions query, IReadOnlyList<long> ids)
    {
        var condition = ids.Count == 0 ? NoFeature : $"ObjectId in ({string.Join(',', ids)})";
        var filter = string.IsNullOrWhiteSpace(query.Filter) ? condition : $"({query.Filter}) and {condition}";
        return query with { Filter = filter, ObjectIds = null };
    }

    private static bool NeedsOneAnswer(ODataQueryOptions query)
        => query.OrderBy is { Count: > 0 }
            || query.Top is not null
            || query.Skip is not null
            || query.Count is true
            || query.TrackChanges
            || new[] { query.Apply, query.SkipToken, query.DeltaToken }.Any(value => !string.IsNullOrWhiteSpace(value));
}
