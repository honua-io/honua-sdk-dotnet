// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Parameters for cursor-streaming trigger events recorded for an alert rule.</summary>
public sealed record AlertRuleEventStreamRequest
{
    /// <summary>Alert rule identifier whose trigger events will be streamed.</summary>
    public required long RuleId { get; init; }

    /// <summary>Optional comma-separated lifecycle status filter.</summary>
    public string? Status { get; init; }

    /// <summary>Optional maximum number of items requested per page.</summary>
    public int? PageSize { get; init; }

    /// <summary>Optional initial pagination cursor (<c>before</c>).</summary>
    public string? StartBefore { get; init; }
}

/// <summary>Cursor-paginated streaming helpers over <see cref="IHonuaAdminAlertsClient"/>.</summary>
public static class HonuaAdminAlertsExtensions
{
    /// <summary>Streams all matching trigger events for an alert rule across cursor-paginated pages.</summary>
    public static async IAsyncEnumerable<AlertRuleRecentTriggerResponse> StreamAlertRuleEventsAsync(
        this IHonuaAdminAlertsClient client,
        AlertRuleEventStreamRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);

        var cursor = request.StartBefore;
        var seenCursors = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            var page = await client.ListAlertRuleEventsAsync(
                request.RuleId,
                new AlertRuleEventsQuery { Status = request.Status, Limit = request.PageSize, Before = cursor },
                cancellationToken).ConfigureAwait(false);

            foreach (var item in page.Items)
            {
                yield return item;
            }

            if (string.IsNullOrWhiteSpace(page.NextCursor) || !seenCursors.Add(page.NextCursor))
            {
                yield break;
            }

            cursor = page.NextCursor;
        }
    }

    /// <summary>Streams all matching observability alert events across cursor-paginated pages.</summary>
    public static async IAsyncEnumerable<ObservabilityAlertEventResponse> StreamObservabilityAlertsAsync(
        this IHonuaAdminAlertsClient client,
        ObservabilityAlertsQuery? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        var current = query ?? new ObservabilityAlertsQuery();
        var seenCursors = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            var page = await client.ListObservabilityAlertsAsync(current, cancellationToken).ConfigureAwait(false);
            foreach (var item in page.Items)
            {
                yield return item;
            }

            if (string.IsNullOrWhiteSpace(page.NextCursor) || !seenCursors.Add(page.NextCursor))
            {
                yield break;
            }

            current = current with { Cursor = page.NextCursor };
        }
    }
}
