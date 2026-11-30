// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class HttpTelemetryPipelineTests
{
    [Fact]
    public async Task SharedHttpPipeline_EmitsActivityAndMetricsOnSuccessAndError()
    {
        List<Activity> activities = [];
        int httpDurations = 0;
        List<string> errorTypes = [];

        using ActivityListener activityListener = CreateActivityListener(activities);
        using MeterListener meterListener = CreateHttpMeterListener(() => httpDurations++, errorTypes.Add);
        using ServiceProvider provider = BuildCoveragesProvider();

        IHonuaOgcCoveragesClient client = provider.GetRequiredService<IHonuaOgcCoveragesClient>();
        _ = await client.GetLandingPageAsync();
        await Assert.ThrowsAsync<HonuaCoveragesException>(() => client.GetLandingPageAsync());

        Assert.Contains(activities, a =>
            a.OperationName == "honua.http GET"
            && Equals(a.GetTagItem("http.response.status_code"), 200)
            && Equals(a.GetTagItem("server.address"), "honua.example.com"));

        Assert.Contains(activities, a =>
            a.OperationName == "honua.http GET"
            && Equals(a.GetTagItem("http.response.status_code"), 404)
            && a.Status == ActivityStatusCode.Error
            && Equals(a.GetTagItem("error.type"), "404"));

        Assert.True(httpDurations >= 2);
        Assert.Contains("404", errorTypes);
    }

    private static ActivityListener CreateActivityListener(List<Activity> activities)
    {
        ActivityListener listener = new()
        {
            ShouldListenTo = source => source.Name == HonuaTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Add,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static MeterListener CreateHttpMeterListener(Action onDuration, Action<string> onError)
    {
        MeterListener listener = new();
        listener.InstrumentPublished = (inst, ml) =>
        {
            if (inst.Meter.Name == HonuaTelemetry.MeterName) ml.EnableMeasurementEvents(inst);
        };
        listener.SetMeasurementEventCallback<double>((inst, _, tags, _) =>
        {
            if (inst.Name == HonuaTelemetry.RequestDurationMetricName && IsHttp(tags)) onDuration();
        });
        listener.SetMeasurementEventCallback<long>((inst, _, tags, _) =>
        {
            if (inst.Name == HonuaTelemetry.RequestErrorsMetricName && IsHttp(tags) && TryGetErrorType(tags) is { } err)
            {
                onError(err);
            }
        });
        listener.Start();
        return listener;
    }

    private static ServiceProvider BuildCoveragesProvider()
    {
        int calls = 0;
        ServiceCollection services = new();
        services.AddHonuaCoverages(options =>
        {
            options.BaseAddress = new Uri("https://honua.example.com");
            options.EnableRetry = false;
            options.PrimaryHttpMessageHandlerFactory = () => new RecordingHttpMessageHandler(_ =>
                ++calls == 1
                    ? RecordingHttpMessageHandler.JsonResponse("""{"title":"Coverages","links":[]}""")
                    : RecordingHttpMessageHandler.JsonResponse("""{"title":"Not Found"}""", HttpStatusCode.NotFound));
        });
        return services.BuildServiceProvider();
    }

    private static bool IsHttp(ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        foreach (KeyValuePair<string, object?> tag in tags)
        {
            if (tag.Key == "honua.sdk.protocol" && string.Equals(tag.Value as string, "http", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string? TryGetErrorType(ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        foreach (KeyValuePair<string, object?> tag in tags)
        {
            if (tag.Key == "error.type")
            {
                return tag.Value as string;
            }
        }

        return null;
    }
}
