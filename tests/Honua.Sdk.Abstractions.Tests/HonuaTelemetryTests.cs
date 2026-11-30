// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class HonuaTelemetryTests
{
    [Fact]
    public void TelemetryConstants_MatchExpectedOpenTelemetryNames()
    {
        Assert.Equal("Honua.Sdk", HonuaTelemetry.SourceName);
        Assert.Equal("Honua.Sdk", HonuaTelemetry.MeterName);
        Assert.Equal("honua.client.request.duration", HonuaTelemetry.RequestDurationMetricName);
        Assert.Equal("honua.client.request.errors", HonuaTelemetry.RequestErrorsMetricName);
    }

    [Fact]
    public void StartClientActivity_WhenListenerAttached_EmitsClientSpanAndErrorTags()
    {
        List<Activity> started = [];
        using ActivityListener listener = new()
        {
            ShouldListenTo = source => source.Name == HonuaTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = started.Add,
        };
        ActivitySource.AddActivityListener(listener);

        using (Activity? activity = HonuaTelemetry.StartClientActivity("honua.http GET", "http"))
        {
            Assert.NotNull(activity);
            Assert.Equal(ActivityKind.Client, activity.Kind);
            Assert.Equal("http", activity.GetTagItem("honua.sdk.protocol"));

            HonuaTelemetry.RecordActivityError(activity, "503", "Service Unavailable");
            Assert.Equal(ActivityStatusCode.Error, activity.Status);
            Assert.Equal("503", activity.GetTagItem("error.type"));
        }

        Assert.Contains(started, a => a.OperationName == "honua.http GET");
    }

    [Fact]
    public void Metrics_WhenMeterListenerAttached_RecordDurationAndErrorCounts()
    {
        List<(string Instrument, double Value, Dictionary<string, object?> Tags)> durations = [];
        List<(string Instrument, long Value, Dictionary<string, object?> Tags)> errors = [];

        using MeterListener listener = new()
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == HonuaTelemetry.MeterName)
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<double>((inst, value, tags, _) =>
            durations.Add((inst.Name, value, ToTagMap(tags))));
        listener.SetMeasurementEventCallback<long>((inst, value, tags, _) =>
            errors.Add((inst.Name, value, ToTagMap(tags))));
        listener.Start();

        HonuaTelemetry.RecordRequestDuration(0.125, "http", "200");
        HonuaTelemetry.RecordRequestError("grpc", "Unavailable", "Unavailable");

        Assert.Contains(durations, d =>
            d.Instrument == HonuaTelemetry.RequestDurationMetricName
            && Math.Abs(d.Value - 0.125) < 1e-9
            && Equals(d.Tags["honua.sdk.protocol"], "http")
            && Equals(d.Tags["honua.sdk.status_code"], "200"));

        Assert.Contains(errors, e =>
            e.Instrument == HonuaTelemetry.RequestErrorsMetricName
            && e.Value == 1
            && Equals(e.Tags["honua.sdk.protocol"], "grpc")
            && Equals(e.Tags["error.type"], "Unavailable"));
    }

    [Fact]
    public void FailureReceiptSynthesis_CoversStatusOwsClientAndTransportPaths()
    {
        HonuaFailureReceipt statusReceipt = HonuaFailureReceiptFactory.FromHttpStatus(
            429,
            """{"retryAfterSeconds":12,"correlationId":"req-9"}""");
        Assert.Equal(HonuaFailureKind.Throttled, statusReceipt.Kind);
        Assert.True(statusReceipt.Retryable);
        Assert.Equal(TimeSpan.FromSeconds(12), statusReceipt.RetryAfter);
        Assert.Equal("req-9", statusReceipt.CorrelationId);

        using HttpResponseMessage owsResponse = new(HttpStatusCode.BadRequest);
        owsResponse.Headers.Add("Honua-Correlation-Id", "ows-corr-1");
        HonuaFailureReceipt owsReceipt = HonuaFailureReceiptFactory.FromOwsResponse(
            owsResponse, "<ExceptionReport/>", "MissingParameterValue");
        Assert.Equal(HonuaFailureKind.Validation, owsReceipt.Kind);
        Assert.Equal("MissingParameterValue", owsReceipt.ProtocolCode);
        Assert.Equal("MissingParameterValue", owsReceipt.Code);
        Assert.Equal("ows-corr-1", owsReceipt.CorrelationId);

        HonuaConfigurationException configEx = new("invalid");
        Assert.Equal(HonuaFailureKind.Validation, configEx.FailureKind);
        Assert.Equal("invalid_configuration", configEx.MachineCode);

        HonuaTransportException transportEx = new("network down", new HttpRequestException("refused"));
        Assert.Equal(HonuaFailureKind.Unavailable, transportEx.FailureKind);
        Assert.True(transportEx.Retryable);
        Assert.Equal("transport_failure", transportEx.MachineCode);
    }

    private static Dictionary<string, object?> ToTagMap(ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        Dictionary<string, object?> map = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, object?> tag in tags)
        {
            map[tag.Key] = tag.Value;
        }

        return map;
    }
}
