// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Abstractions.Http;

internal sealed class RequestLimits(HttpRequestMessage request, RequestTimeouts timeouts)
{
    private readonly TimeProvider _clock = timeouts.Clock ?? TimeProvider.System;
    private readonly long _started = (timeouts.Clock ?? TimeProvider.System).GetTimestamp();
    private readonly TimeSpan _silence = timeouts.Silence > TimeSpan.Zero ? timeouts.Silence : Timeout.InfiniteTimeSpan;
    private bool _totalEndsFirst;
    private bool _answered;

    public TimeSpan TimeLeft
    {
        get
        {
            var limit = timeouts.Total is { } total && (_silence == Timeout.InfiniteTimeSpan || total < _silence) ? total : _silence;
            return limit == Timeout.InfiniteTimeSpan ? TimeSpan.MaxValue : limit - _clock.GetElapsedTime(_started);
        }
    }

    public TimeSpan NextWait()
    {
        if (timeouts.Total is not { } total)
        {
            return _silence;
        }

        var elapsed = _clock.GetElapsedTime(_started);
        var remaining = elapsed < total ? total - elapsed : TimeSpan.Zero;
        _totalEndsFirst = _silence == Timeout.InfiniteTimeSpan || remaining < _silence;
        return _totalEndsFirst ? remaining : _silence;
    }

    public static bool IsRequestFailure(Exception exception) =>
        exception is OperationCanceledException or HttpRequestException or IOException or TimeoutException;

    // A credential provider of the application can fail in any way. An SDK exception already describes its failure.
    private bool IsSignInFailure(Exception exception) => exception is not HonuaException && request.IsSigningIn();

    public HttpResponseMessage Send(Func<CancellationToken, HttpResponseMessage> send, CancellationToken callerToken)
    {
        using var wait = StartWait(callerToken);
        try
        {
            return Guard(send(wait.Token));
        }
        catch (Exception ex) when (IsRequestFailure(ex) || IsSignInFailure(ex))
        {
            throw Translate(ex, callerToken);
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
        catch (Exception ex) when (IsRequestFailure(ex) || IsSignInFailure(ex))
        {
            throw Translate(ex, callerToken);
        }
    }

    public RequestWait StartWait(CancellationToken callerToken) => new(NextWait(), _clock, callerToken);

    public Exception Translate(Exception exception, CancellationToken callerToken)
    {
        if (callerToken.IsCancellationRequested)
        {
            return new OperationCanceledException("The caller canceled the request.", exception, callerToken);
        }

        if (request.IsSigningIn())
        {
            return SignInFailed(exception);
        }

        return exception is OperationCanceledException or TimeoutException
            ? Expired(exception)
            : HttpTransport.ConnectionFailed(exception, request);
    }

    public HonuaHttpException Expired(Exception exception, TimeSpan? waited = null) => new(
        _totalEndsFirst && waited is null ? DescribeTotal() : DescribeSilence(waited ?? _silence),
        HonuaHttpFailure.FromTimeout(exception, request));

    private HonuaHttpException SignInFailed(Exception exception)
    {
        var limit = _totalEndsFirst ? DescribeTotal() : $"Nothing arrived within {Format(_silence)}. {SilenceLimit}";
        var reason = exception is OperationCanceledException or TimeoutException ? limit : exception.Message;
        return new($"The sign-in for {HttpTransport.Origin(request)} failed: {reason}", HonuaHttpFailure.FromSignIn(exception, request));
    }

    private string DescribeTotal() =>
        $"The call to {HttpTransport.Origin(request)} did not finish within {Format(timeouts.Total!.Value)}. " +
        $"The client option {nameof(IHonuaClientOptions.TotalTimeout)} sets this limit.";

    private string SilenceLimit => $"The {timeouts.SilenceSetting} ({Format(_silence)}) sets this limit.";

    private string DescribeSilence(TimeSpan waited)
    {
        var origin = HttpTransport.Origin(request);
        return _answered
            ? $"{origin} sent no data for {Format(waited)}. {SilenceLimit}"
            : $"No answer from {origin} within {Format(waited)}. {SilenceLimit}";
    }

    public HonuaHttpException Paused(Exception exception) =>
        new(
            $"Requests to {HttpTransport.Origin(request)} are paused because too many of them failed. This one was not sent.",
            HonuaHttpFailure.FromClient(HonuaFailureKind.Transport, "circuit_open").AfterEarlierAttempts(request) with { InnerException = exception });

    public static string Format(TimeSpan duration) => duration < TimeSpan.FromSeconds(1)
        ? string.Create(CultureInfo.InvariantCulture, $"{duration.TotalMilliseconds:0} ms")
        : string.Create(CultureInfo.InvariantCulture, $"{duration.TotalSeconds:0.###} s");

    private HttpResponseMessage Guard(HttpResponseMessage response)
    {
        _answered = true;
        response.RequestMessage ??= request;
        response.Content = new GuardedResponseContent(response.Content, this);
        return response;
    }
}
