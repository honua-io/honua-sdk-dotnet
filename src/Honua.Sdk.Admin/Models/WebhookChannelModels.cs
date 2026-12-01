// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Canonical external identifiers for Honua alert and webhook notification channels.</summary>
public static class AlertChannelIdentifiers
{
    /// <summary>HTTP webhook delivery channel.</summary>
    public const string Webhook = "webhook";

    /// <summary>WebSocket real-time notification channel.</summary>
    public const string WebSocket = "websocket";

    /// <summary>Email notification channel.</summary>
    public const string Email = "email";

    /// <summary>Periodic digest notification channel.</summary>
    public const string Digest = "digest";

    /// <summary>Amazon SNS notification channel.</summary>
    public const string AwsSns = "aws_sns";

    /// <summary>Azure Event Grid notification channel.</summary>
    public const string AzureEventGrid = "azure_eventgrid";

    /// <summary>Slack notification channel.</summary>
    public const string Slack = "slack";

    /// <summary>Microsoft Teams notification channel.</summary>
    public const string MicrosoftTeams = "microsoft_teams";

    /// <summary>Amazon SQS notification channel.</summary>
    public const string AwsSqs = "aws_sqs";

    /// <summary>Azure Event Hub notification channel.</summary>
    public const string AzureEventHub = "azure_eventhub";
}

/// <summary>Pause state of an alert or webhook delivery channel.</summary>
public sealed class AlertChannelStateResponse
{
    /// <summary>External channel identifier (for example <c>webhook</c>, <c>slack</c>, or <c>email</c>).</summary>
    [JsonPropertyName("channel")]
    public string Channel { get; init; } = string.Empty;

    /// <summary>Whether delivery for this channel is currently paused.</summary>
    [JsonPropertyName("paused")]
    public bool Paused { get; init; }
}

/// <summary>Result returned by <c>POST /api/v1/admin/alerts/dispatch/redrive</c>.</summary>
public sealed class AlertDispatchRedriveResponse
{
    /// <summary>Number of dead-lettered dispatch entries re-queued for delivery.</summary>
    [JsonPropertyName("redriven")]
    public int Redriven { get; init; }
}
