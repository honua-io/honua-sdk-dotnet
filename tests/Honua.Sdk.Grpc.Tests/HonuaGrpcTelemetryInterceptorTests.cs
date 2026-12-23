// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Grpc.Tests;

public sealed class HonuaGrpcTelemetryInterceptorTests
{
    private static readonly Method<string, string> UnaryMethod = new(
        MethodType.Unary,
        "geospatial.v1.FeatureService",
        "QueryFeatures",
        Marshallers.StringMarshaller,
        Marshallers.StringMarshaller);

    private static readonly Method<string, string> StreamMethod = new(
        MethodType.ServerStreaming,
        "geospatial.v1.FeatureService",
        "QueryFeaturesStream",
        Marshallers.StringMarshaller,
        Marshallers.StringMarshaller);

    // Listeners hear the whole process, and other test classes run at the same time. This value follows only the calls of this test.
    private readonly AsyncLocal<bool> _isCallOfThisTest = new();

    [Fact]
    public async Task AsyncUnaryCall_Success_EmitsSpanAndDurationMetric()
    {
        List<Activity> activities = [];
        List<double> durations = [];
        using ActivityListener activityListener = CreateActivityListener(activities);
        using MeterListener meterListener = CreateMeterListener(durations, []);

        ClientInterceptorContext<string, string> context = new(UnaryMethod, "localhost", new CallOptions());
        using AsyncUnaryCall<string> call = HonuaGrpcTelemetryInterceptor.Instance.AsyncUnaryCall(
            "req",
            context,
            (_, _) => new AsyncUnaryCall<string>(
                Task.FromResult("ok"),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { }));

        string result = await call.ResponseAsync;
        Assert.Equal("ok", result);

        Activity span = Assert.Single(activities, a => a.OperationName == "honua.grpc /geospatial.v1.FeatureService/QueryFeatures");
        Assert.Equal("grpc", span.GetTagItem("rpc.system"));
        Assert.Equal("geospatial.v1.FeatureService", span.GetTagItem("rpc.service"));
        Assert.Equal("QueryFeatures", span.GetTagItem("rpc.method"));
        Assert.Equal(0, span.GetTagItem("rpc.grpc.status_code"));
        Assert.NotEmpty(durations);
    }

    [Fact]
    public async Task AsyncUnaryCall_RpcError_MarksSpanErrorAndIncrementsErrorCounter()
    {
        List<Activity> activities = [];
        List<string> errors = [];
        using ActivityListener activityListener = CreateActivityListener(activities);
        using MeterListener meterListener = CreateMeterListener([], errors);

        ClientInterceptorContext<string, string> context = new(UnaryMethod, "localhost", new CallOptions());
        using AsyncUnaryCall<string> call = HonuaGrpcTelemetryInterceptor.Instance.AsyncUnaryCall(
            "req",
            context,
            (_, _) => new AsyncUnaryCall<string>(
                Task.FromException<string>(new RpcException(new Status(StatusCode.Unavailable, "down"))),
                Task.FromResult(new Metadata()),
                () => new Status(StatusCode.Unavailable, "down"),
                () => new Metadata(),
                () => { }));

        await Assert.ThrowsAsync<RpcException>(() => call.ResponseAsync);

        Activity span = Assert.Single(activities, a => a.OperationName == "honua.grpc /geospatial.v1.FeatureService/QueryFeatures");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal("Unavailable", span.GetTagItem("error.type"));
        Assert.Equal("Unavailable", span.StatusDescription);
        Assert.Contains("Unavailable", errors);
    }

    [Fact]
    public async Task AsyncUnaryCall_RpcErrorWithSensitiveDetail_DoesNotLeakDetailIntoSpanStatus()
    {
        const string secret = "Bearer secret-jwt-token-42";
        List<Activity> activities = [];
        using ActivityListener activityListener = CreateActivityListener(activities);

        ClientInterceptorContext<string, string> context = new(UnaryMethod, "localhost", new CallOptions());
        using AsyncUnaryCall<string> call = HonuaGrpcTelemetryInterceptor.Instance.AsyncUnaryCall(
            "req",
            context,
            (_, _) => new AsyncUnaryCall<string>(
                Task.FromException<string>(new RpcException(new Status(StatusCode.Unauthenticated, $"Rejected {secret} for alice@example.com"))),
                Task.FromResult(new Metadata()),
                () => new Status(StatusCode.Unauthenticated, $"Rejected {secret}"),
                () => new Metadata(),
                () => { }));

        await Assert.ThrowsAsync<RpcException>(() => call.ResponseAsync);

        Activity span = Assert.Single(activities, a => a.OperationName == "honua.grpc /geospatial.v1.FeatureService/QueryFeatures");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal("Unauthenticated", span.GetTagItem("error.type"));
        Assert.Equal("Unauthenticated", span.StatusDescription);
        Assert.DoesNotContain(secret, span.StatusDescription ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("alice@example.com", span.StatusDescription ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AsyncServerStreamingCall_EmitsSpanAcrossStreamLifecycle()
    {
        List<Activity> activities = [];
        List<double> durations = [];
        using ActivityListener activityListener = CreateActivityListener(activities);
        using MeterListener meterListener = CreateMeterListener(durations, []);

        ClientInterceptorContext<string, string> context = new(StreamMethod, "localhost", new CallOptions());
        using AsyncServerStreamingCall<string> call = HonuaGrpcTelemetryInterceptor.Instance.AsyncServerStreamingCall(
            "req",
            context,
            (_, _) => new AsyncServerStreamingCall<string>(
                new SingleItemStreamReader("page-1"),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { }));

        Assert.True(await call.ResponseStream.MoveNext(CancellationToken.None));
        Assert.Equal("page-1", call.ResponseStream.Current);
        Assert.False(await call.ResponseStream.MoveNext(CancellationToken.None));

        Activity span = Assert.Single(activities, a => a.OperationName == "honua.grpc /geospatial.v1.FeatureService/QueryFeaturesStream");
        Assert.Equal(0, span.GetTagItem("rpc.grpc.status_code"));
        Assert.NotEmpty(durations);
    }

    [Fact]
    public void AsyncUnaryCall_SynchronousContinuationThrow_DisposesActivityAndRecordsError()
    {
        List<Activity> stopped = [];
        List<string> errors = [];
        using ActivityListener activityListener = CreateActivityListener(stopped);
        using MeterListener meterListener = CreateMeterListener([], errors);

        FailBeforeSending();

        Activity span = Assert.Single(stopped, a => a.OperationName == "honua.grpc /geospatial.v1.FeatureService/QueryFeatures");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(nameof(ObjectDisposedException), span.GetTagItem("error.type"));
        Assert.Contains(nameof(ObjectDisposedException), errors);
    }

    [Fact]
    public async Task Listeners_RecordOnlyTheCallsOfTheirOwnTest()
    {
        List<Activity> stopped = [];
        List<string> errors = [];
        using ActivityListener activityListener = CreateActivityListener(stopped);
        using MeterListener meterListener = CreateMeterListener([], errors);

        Task callOfAnotherTest;
        using (ExecutionContext.SuppressFlow())
        {
            callOfAnotherTest = Task.Run(FailBeforeSending);
        }

        await callOfAnotherTest;
        FailBeforeSending();

        Assert.Single(stopped);
        Assert.Single(errors);
    }

    private static void FailBeforeSending()
    {
        ClientInterceptorContext<string, string> context = new(UnaryMethod, "localhost", new CallOptions());
        Assert.Throws<ObjectDisposedException>(() => HonuaGrpcTelemetryInterceptor.Instance.AsyncUnaryCall(
            "req", context, (_, _) => throw new ObjectDisposedException("GrpcChannel")));
    }

    [Fact]
    public async Task Interceptor_RestoresCallerAmbientActivityImmediatelyUponReturningCall()
    {
        using ActivityListener activityListener = CreateActivityListener([]);
        using Activity caller = new Activity("caller-op").Start();
        TaskCompletionSource<string> pending = new();

        ClientInterceptorContext<string, string> unaryContext = new(UnaryMethod, "localhost", new CallOptions());
        using AsyncUnaryCall<string> unaryCall = HonuaGrpcTelemetryInterceptor.Instance.AsyncUnaryCall(
            "req",
            unaryContext,
            (_, _) => new AsyncUnaryCall<string>(
                pending.Task,
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { }));

        Assert.Same(caller, Activity.Current);

        ClientInterceptorContext<string, string> streamContext = new(StreamMethod, "localhost", new CallOptions());
        using AsyncServerStreamingCall<string> streamCall = HonuaGrpcTelemetryInterceptor.Instance.AsyncServerStreamingCall(
            "req",
            streamContext,
            (_, _) => new AsyncServerStreamingCall<string>(
                new SingleItemStreamReader("page-1"),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { }));

        Assert.Same(caller, Activity.Current);

        pending.SetResult("done");
        Assert.Equal("done", await unaryCall.ResponseAsync);
    }

    private ActivityListener CreateActivityListener(List<Activity> activities)
    {
        _isCallOfThisTest.Value = true;
        ActivityListener listener = new()
        {
            ShouldListenTo = source => source.Name == HonuaTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (_isCallOfThisTest.Value)
                {
                    activities.Add(activity);
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private MeterListener CreateMeterListener(List<double> durations, List<string> errors)
    {
        _isCallOfThisTest.Value = true;
        MeterListener listener = new()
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
        {
            if (_isCallOfThisTest.Value && inst.Name == HonuaTelemetry.RequestDurationMetricName && HasTag(tags, "honua.sdk.protocol", "grpc"))
            {
                durations.Add(value);
            }
        });
        listener.SetMeasurementEventCallback<long>((inst, _, tags, _) =>
        {
            if (_isCallOfThisTest.Value && inst.Name == HonuaTelemetry.RequestErrorsMetricName && HasTag(tags, "honua.sdk.protocol", "grpc"))
            {
                foreach (KeyValuePair<string, object?> tag in tags)
                {
                    if (tag.Key == "error.type" && tag.Value is string errorType)
                    {
                        errors.Add(errorType);
                    }
                }
            }
        });
        listener.Start();
        return listener;
    }

    private static bool HasTag(ReadOnlySpan<KeyValuePair<string, object?>> tags, string key, string expected)
    {
        foreach (KeyValuePair<string, object?> tag in tags)
        {
            if (tag.Key == key && string.Equals(tag.Value as string, expected, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class SingleItemStreamReader(string item) : IAsyncStreamReader<string>
    {
        private bool _yielded;

        public string Current { get; private set; } = string.Empty;

        public Task<bool> MoveNext(CancellationToken cancellationToken)
        {
            if (_yielded)
            {
                return Task.FromResult(false);
            }

            _yielded = true;
            Current = item;
            return Task.FromResult(true);
        }
    }
}
