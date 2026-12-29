// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient : IHonuaAdminWebhookChannelsClient
{
    /// <summary>Lists pause states for all supported alert and webhook delivery channels.</summary>
    public async Task<IReadOnlyList<AlertChannelStateResponse>> ListAlertChannelsAsync(
        CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<AlertChannelStateResponse[]>(
            $"{ApiPrefix}/alerts/channels",
            HonuaAdminJsonContext.Default.ApiResponseAlertChannelStateResponseArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "ListAlertChannels");
    }

    /// <summary>Pauses delivery for the specified alert or webhook channel.</summary>
    public async Task<AlertChannelStateResponse> PauseAlertChannelAsync(
        string channel,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(channel, nameof(channel));
        var data = await PostAsync<AlertChannelStateResponse>(
            $"{ApiPrefix}/alerts/channels/{escaped}/pause",
            HonuaAdminJsonContext.Default.ApiResponseAlertChannelStateResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null alert channel state.", "PauseAlertChannel");
    }

    /// <summary>Resumes delivery for the specified alert or webhook channel.</summary>
    public async Task<AlertChannelStateResponse> ResumeAlertChannelAsync(
        string channel,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(channel, nameof(channel));
        var data = await PostAsync<AlertChannelStateResponse>(
            $"{ApiPrefix}/alerts/channels/{escaped}/resume",
            HonuaAdminJsonContext.Default.ApiResponseAlertChannelStateResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null alert channel state.", "ResumeAlertChannel");
    }

    /// <summary>Re-queues dead-lettered alert dispatches for redelivery.</summary>
    public async Task<AlertDispatchRedriveResponse> RedriveAlertDeadLettersAsync(
        int? maxCount = null,
        CancellationToken cancellationToken = default)
    {
        if (maxCount is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCount), "maxCount must be greater than zero when specified.");
        }

        var query = BuildQuery(("maxCount", maxCount?.ToString(CultureInfo.InvariantCulture)));
        var data = await PostAsync<AlertDispatchRedriveResponse>(
            $"{ApiPrefix}/alerts/dispatch/redrive{query}",
            HonuaAdminJsonContext.Default.ApiResponseAlertDispatchRedriveResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null dead-letter redrive response.", "RedriveAlertDeadLetters");
    }
}
