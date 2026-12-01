// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Replays persisted feature events matching optional cursor, time-range, and limit filters.</summary>
    public async Task<FeatureEventReplayResponse> ReplayFeatureEventsAsync(FeatureEventReplayQuery? query = null, CancellationToken cancellationToken = default)
    {
        var queryString = query is null
            ? string.Empty
            : BuildQuery(
                ("cursor", query.Cursor?.ToString(CultureInfo.InvariantCulture)),
                ("from", query.From?.ToString("O", CultureInfo.InvariantCulture)),
                ("to", query.To?.ToString("O", CultureInfo.InvariantCulture)),
                ("limit", query.Limit?.ToString(CultureInfo.InvariantCulture)));
        var data = await GetRawAsync<FeatureEventReplayResponse>(
            $"{ApiPrefix}/feature-events/replay{queryString}",
            HonuaAdminJsonContext.Default.FeatureEventReplayResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null feature-event replay response.", "ReplayFeatureEvents");
    }

    /// <summary>Lists active streaming subscribers.</summary>
    public async Task<SubscriberListResponse> ListStreamingSubscribersAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<SubscriberListResponse>(
            $"{ApiPrefix}/operations/streaming/subscribers",
            HonuaAdminJsonContext.Default.ApiResponseSubscriberListResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null subscriber list.", "ListStreamingSubscribers");
    }

    /// <summary>Disconnects an active streaming subscriber by identifier.</summary>
    public Task DisconnectStreamingSubscriberAsync(Guid subscriberId, CancellationToken cancellationToken = default)
        => DeleteEnvelopeAsync($"{ApiPrefix}/operations/streaming/subscribers/{subscriberId:D}", cancellationToken);
}
