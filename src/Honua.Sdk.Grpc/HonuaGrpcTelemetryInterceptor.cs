// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Grpc;

internal sealed class HonuaGrpcTelemetryInterceptor : Interceptor
{
    public static HonuaGrpcTelemetryInterceptor Instance { get; } = new();

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        long start = Stopwatch.GetTimestamp();
        Activity? previous = Activity.Current;
        Activity? activity = StartGrpcActivity(context.Method);
        AsyncUnaryCall<TResponse> call;
        try
        {
            call = continuation(request, context);
        }
        catch (Exception ex)
        {
            RecordFailure(start, activity, ex);
            throw;
        }
        finally
        {
            Activity.Current = previous;
        }

        return new AsyncUnaryCall<TResponse>(
            ObserveUnaryAsync(call.ResponseAsync, start, activity),
            call.ResponseHeadersAsync,
            call.GetStatus,
            call.GetTrailers,
            call.Dispose);
    }

    public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncServerStreamingCallContinuation<TRequest, TResponse> continuation)
    {
        long start = Stopwatch.GetTimestamp();
        Activity? previous = Activity.Current;
        Activity? activity = StartGrpcActivity(context.Method);
        AsyncServerStreamingCall<TResponse> call;
        try
        {
            call = continuation(request, context);
        }
        catch (Exception ex)
        {
            RecordFailure(start, activity, ex);
            throw;
        }
        finally
        {
            Activity.Current = previous;
        }

        TelemetryStreamReader<TResponse> reader = new(call.ResponseStream, start, activity);

        return new AsyncServerStreamingCall<TResponse>(
            reader,
            call.ResponseHeadersAsync,
            call.GetStatus,
            call.GetTrailers,
            () =>
            {
                reader.CompleteIfNeeded();
                call.Dispose();
            });
    }

    private static Activity? StartGrpcActivity<TRequest, TResponse>(Method<TRequest, TResponse> method)
        where TRequest : class
        where TResponse : class
    {
        Activity? activity = HonuaTelemetry.StartClientActivity($"honua.grpc {method.FullName}", "grpc");
        if (activity is not null)
        {
            activity.SetTag("rpc.system", "grpc");
            activity.SetTag("rpc.service", method.ServiceName);
            activity.SetTag("rpc.method", method.Name);
        }

        return activity;
    }

    private static async Task<TResponse> ObserveUnaryAsync<TResponse>(
        Task<TResponse> inner,
        long start,
        Activity? activity)
    {
        try
        {
            TResponse response = await inner.ConfigureAwait(false);
            RecordSuccess(start, activity);
            return response;
        }
        catch (Exception ex)
        {
            RecordFailure(start, activity, ex);
            throw;
        }
    }

    private static void RecordSuccess(long start, Activity? activity)
    {
        string statusName = StatusCode.OK.ToString();
        activity?.SetTag("rpc.grpc.status_code", (int)StatusCode.OK);
        HonuaTelemetry.RecordRequestDuration(Stopwatch.GetElapsedTime(start).TotalSeconds, "grpc", statusName);
        activity?.Dispose();
    }

    private static void RecordFailure(long start, Activity? activity, Exception error)
    {
        StatusCode status = error is RpcException rpc ? rpc.StatusCode : StatusCode.Unknown;
        string statusName = status.ToString();
        activity?.SetTag("rpc.grpc.status_code", (int)status);
        HonuaTelemetry.RecordRequestDuration(Stopwatch.GetElapsedTime(start).TotalSeconds, "grpc", statusName);

        if (status != StatusCode.Cancelled)
        {
            string errorType = error is RpcException ? statusName : error.GetType().Name;
            HonuaTelemetry.RecordActivityError(activity, errorType, error.Message);
            HonuaTelemetry.RecordRequestError("grpc", errorType, statusName);
        }

        activity?.Dispose();
    }

    private sealed class TelemetryStreamReader<TResponse>(
        IAsyncStreamReader<TResponse> inner,
        long start,
        Activity? activity) : IAsyncStreamReader<TResponse>
    {
        private int _completed;

        public TResponse Current => inner.Current;

        public async Task<bool> MoveNext(CancellationToken cancellationToken)
        {
            try
            {
                bool hasNext = await inner.MoveNext(cancellationToken).ConfigureAwait(false);
                if (!hasNext)
                {
                    CompleteSuccess();
                }

                return hasNext;
            }
            catch (Exception ex)
            {
                CompleteFailure(ex);
                throw;
            }
        }

        public void CompleteIfNeeded() => CompleteSuccess();

        private void CompleteSuccess()
        {
            if (Interlocked.Exchange(ref _completed, 1) == 0)
            {
                RecordSuccess(start, activity);
            }
        }

        private void CompleteFailure(Exception error)
        {
            if (Interlocked.Exchange(ref _completed, 1) == 0)
            {
                RecordFailure(start, activity, error);
            }
        }
    }
}
