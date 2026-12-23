// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;

namespace Honua.Sdk.Abstractions.Http;

internal sealed class RequestLimits(HttpRequestMessage request, RequestTimeouts timeouts)
{
    private readonly long _started = Stopwatch.GetTimestamp();
    private readonly TimeSpan _silence = timeouts.Silence > TimeSpan.Zero ? timeouts.Silence : Timeout.InfiniteTimeSpan;
    private bool _totalEndsFirst;

    public TimeSpan NextWait()
    {
        if (timeouts.Total is not { } total)
        {
            return _silence;
        }

        var elapsed = Stopwatch.GetElapsedTime(_started);
        var remaining = elapsed < total ? total - elapsed : TimeSpan.Zero;
        _totalEndsFirst = _silence == Timeout.InfiniteTimeSpan || remaining < _silence;
        return _totalEndsFirst ? remaining : _silence;
    }

    public static bool IsRequestFailure(Exception exception) =>
        exception is OperationCanceledException or HttpRequestException or IOException or TimeoutException;

    public HttpResponseMessage Send(Func<CancellationToken, HttpResponseMessage> send, CancellationToken callerToken)
    {
        using var wait = StartWait(callerToken);
        try
        {
            return Guard(send(wait.Token));
        }
        catch (Exception ex) when (IsRequestFailure(ex))
        {
            throw Translate(ex, answered: false, callerToken);
        }
    }

    public async Task<HttpResponseMessage> SendAsync(
        Func<CancellationToken, Task<HttpResponseMessage>> send, CancellationToken callerToken)
    {
        using var wait = StartWait(callerToken);
        try
        {
            return Guard(await send(wait.Token).ConfigureAwait(false));
        }
        catch (Exception ex) when (IsRequestFailure(ex))
        {
            throw Translate(ex, answered: false, callerToken);
        }
    }

    public CancellationTokenSource StartWait(CancellationToken callerToken)
    {
        var wait = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
        wait.CancelAfter(NextWait());
        return wait;
    }

    public Exception Translate(Exception exception, bool answered, CancellationToken callerToken)
    {
        if (callerToken.IsCancellationRequested)
        {
            return new OperationCanceledException("The caller canceled the request.", exception, callerToken);
        }

        return exception is OperationCanceledException or TimeoutException
            ? Expired(exception, answered)
            : HttpTransport.ConnectionFailed(exception, request);
    }

    public HonuaHttpException Expired(Exception exception, bool answered, TimeSpan? waited = null) => new(
        _totalEndsFirst && waited is null ? DescribeTotal() : DescribeSilence(answered, waited ?? _silence),
        HonuaHttpFailure.FromTimeout(exception, request));

    private string DescribeTotal() =>
        $"The call to {HttpTransport.Origin(request)} did not finish within {Format(timeouts.Total!.Value)}. " +
        $"The client option {nameof(IHonuaClientOptions.TotalTimeout)} sets this limit.";

    private string DescribeSilence(bool answered, TimeSpan waited)
    {
        var origin = HttpTransport.Origin(request);
        var source = $"The {timeouts.SilenceSetting} ({Format(_silence)}) sets this limit.";
        return answered
            ? $"{origin} sent no data for {Format(waited)}. {source}"
            : $"No answer from {origin} within {Format(waited)}. {source}";
    }

    public HonuaHttpException Paused(Exception exception) =>
        new(
            $"Requests to {HttpTransport.Origin(request)} are paused because too many of them failed. This one was not sent.",
            HonuaHttpFailure.FromClient(HonuaFailureKind.Transport, "circuit_open") with { InnerException = exception });

    public static string Format(TimeSpan duration) => duration < TimeSpan.FromSeconds(1)
        ? string.Create(CultureInfo.InvariantCulture, $"{duration.TotalMilliseconds:0} ms")
        : string.Create(CultureInfo.InvariantCulture, $"{duration.TotalSeconds:0.###} s");

    private HttpResponseMessage Guard(HttpResponseMessage response)
    {
        response.RequestMessage ??= request;
        response.Content = new GuardedResponseContent(response.Content, this);
        return response;
    }
}
