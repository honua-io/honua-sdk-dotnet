// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Abstractions.Http;

internal sealed class RequestLimits(
    HttpRequestMessage request, TimeSpan timeout, string setting = "client option " + nameof(IHonuaClientOptions.Timeout))
{
    public TimeSpan Wait { get; } = timeout > TimeSpan.Zero ? timeout : Timeout.InfiniteTimeSpan;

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
        wait.CancelAfter(Wait);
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

    public HonuaHttpException Expired(Exception exception, bool answered, TimeSpan? waited = null)
    {
        var origin = HttpTransport.Origin(request);
        var wait = Format(waited ?? Wait);
        var source = $"The {setting} ({Format(Wait)}) sets this limit.";
        return new HonuaHttpException(
            answered ? $"{origin} sent no data for {wait}. {source}" : $"No answer from {origin} within {wait}. {source}",
            HonuaHttpFailure.FromTimeout(exception, request));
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
