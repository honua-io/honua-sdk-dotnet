// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Admin operations client for alert webhook/notification channels and dead-letter redrive.</summary>
public interface IHonuaAdminWebhookChannelsClient
{
    /// <summary>Lists pause states for all supported alert and webhook delivery channels.</summary>
    Task<IReadOnlyList<AlertChannelStateResponse>> ListAlertChannelsAsync(CancellationToken cancellationToken = default);

    /// <summary>Pauses delivery for the specified alert or webhook channel.</summary>
    Task<AlertChannelStateResponse> PauseAlertChannelAsync(string channel, CancellationToken cancellationToken = default);

    /// <summary>Resumes delivery for the specified alert or webhook channel.</summary>
    Task<AlertChannelStateResponse> ResumeAlertChannelAsync(string channel, CancellationToken cancellationToken = default);

    /// <summary>Re-queues dead-lettered alert dispatches for redelivery.</summary>
    Task<AlertDispatchRedriveResponse> RedriveAlertDeadLettersAsync(int? maxCount = null, CancellationToken cancellationToken = default);
}
