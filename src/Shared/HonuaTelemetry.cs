// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Honua.Sdk.Abstractions;

/// <summary>Zero-dependency OpenTelemetry activity source and meter shared by all Honua SDK transports.</summary>
public static class HonuaTelemetry
{
    /// <summary>ActivitySource name to register with OpenTelemetry via <c>AddSource("Honua.Sdk")</c>.</summary>
    public const string SourceName = "Honua.Sdk";

    /// <summary>Meter name to register with OpenTelemetry via <c>AddMeter("Honua.Sdk")</c>.</summary>
    public const string MeterName = "Honua.Sdk";

    /// <summary>Histogram instrument name recording outbound SDK request duration in seconds.</summary>
    public const string RequestDurationMetricName = "honua.client.request.duration";

    /// <summary>Counter instrument name recording outbound SDK request errors.</summary>
    public const string RequestErrorsMetricName = "honua.client.request.errors";

    private static readonly ActivitySource Source = new(SourceName);
    private static readonly Meter SdkMeter = new(MeterName);
    private static readonly Histogram<double> RequestDuration = SdkMeter.CreateHistogram<double>(
        RequestDurationMetricName,
        unit: "s",
        description: "Duration of outbound Honua SDK client requests.");
    private static readonly Counter<long> RequestErrors = SdkMeter.CreateCounter<long>(
        RequestErrorsMetricName,
        unit: "{error}",
        description: "Number of failed outbound Honua SDK client requests.");

    /// <summary>Starts a client activity span when an OpenTelemetry listener is attached.</summary>
    public static Activity? StartClientActivity(string operationName, string protocol)
    {
        if (!Source.HasListeners())
        {
            return null;
        }

        Activity? activity = Source.StartActivity(operationName, ActivityKind.Client);
        if (activity is not null)
        {
            activity.SetTag("honua.sdk.protocol", protocol);
        }

        return activity;
    }

    /// <summary>Records an outbound SDK request duration in seconds.</summary>
    public static void RecordRequestDuration(double durationSeconds, string protocol, string? statusCode = null)
    {
        if (!RequestDuration.Enabled)
        {
            return;
        }

        TagList tags = CreateBaseTags(protocol, statusCode);
        RequestDuration.Record(durationSeconds, tags);
    }

    /// <summary>Increments the outbound SDK request error counter.</summary>
    public static void RecordRequestError(string protocol, string errorType, string? statusCode = null)
    {
        if (!RequestErrors.Enabled)
        {
            return;
        }

        TagList tags = CreateBaseTags(protocol, statusCode);
        tags.Add("error.type", errorType);
        RequestErrors.Add(1, tags);
    }

    /// <summary>Marks an active client span as failed with an OpenTelemetry error type tag.</summary>
    public static void RecordActivityError(Activity? activity, string errorType, string? description = null)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag("error.type", errorType);
        activity.SetStatus(ActivityStatusCode.Error, description);
    }

    private static TagList CreateBaseTags(string protocol, string? statusCode)
    {
        TagList tags = new()
        {
            { "honua.sdk.protocol", protocol }
        };
        if (!string.IsNullOrWhiteSpace(statusCode))
        {
            tags.Add("honua.sdk.status_code", statusCode);
        }

        return tags;
    }
}
