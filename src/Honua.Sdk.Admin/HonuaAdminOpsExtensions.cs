// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Streaming helpers over the operations client.</summary>
public static class HonuaAdminOpsExtensions
{
    private const string Operation = "StreamOperateEvents";

    // The most events the server returns for one request.
    private const int LargestPage = 200;

    // The server picks the jobs of a page by the time they were created, but dates each by the time it finished.
    /// <summary>Streams matching timeline events, newest first, in pages of 200; with more than 200 jobs, one that ran for long can be missing.</summary>
    public static async IAsyncEnumerable<OperateEvent> StreamOperateEventsAsync(
        this IHonuaAdminOpsClient client,
        OperateEventQuery? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        var request = (query ?? new OperateEventQuery()) with { PageSize = LargestPage };
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            var page = await client.ListOperateEventsAsync(request, cancellationToken).ConfigureAwait(false);
            RequireEverySource(page);

            var added = page.Items.Where(item => seen.Add(item.EventId)).ToList();
            foreach (var item in added)
            {
                yield return item;
            }

            if (!HasMore(page))
            {
                yield break;
            }

            if (added.Count == 0)
            {
                throw new HonuaAdminOperationException(
                    "The server has more events at one instant than it returns in a page, so the older events cannot be read.",
                    Operation);
            }

            // The end of the window is exclusive, so it stays just after the oldest event to keep others of the same instant.
            request = request with { To = page.Items.Min(item => item.OccurredAt).AddMicroseconds(1) };
        }
    }

    private static bool HasMore(OperateEventPageResponse page)
        => page.EvidencePosture?.Sources.Any(source => source.Coverage is { HasMore: true } or { Truncated: true })
            ?? page.Items.Count >= LargestPage;

    private static void RequireEverySource(OperateEventPageResponse page)
    {
        if (page.PartialResult)
        {
            var reasons = page.SourceErrors is { Count: > 0 } errors
                ? string.Join("; ", errors.Select(error => $"{error.Key}: {error.Value}"))
                : "the server gave no reason";
            throw new HonuaAdminOperationException($"The timeline is incomplete ({reasons}).", Operation);
        }
    }
}
