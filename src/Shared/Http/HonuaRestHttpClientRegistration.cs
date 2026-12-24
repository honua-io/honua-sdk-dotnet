// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;

namespace Honua.Sdk.Internal.Http;

/// <summary>
/// Shared registration helper that applies the primary HTTP message handler and the
/// standard resilience pipeline that every Honua REST typed-client uses. Compiled as
/// linked source into each REST package (it depends on
/// <c>Microsoft.Extensions.Http.Resilience</c>, which the zero-dependency
/// <c>Honua.Sdk.Abstractions</c> contracts package deliberately does not reference),
/// so the security-relevant no-redirect default and the resilience/timeout math live
/// in exactly one place rather than being copy-pasted across the REST
/// <c>ServiceCollectionExtensions</c>.
/// </summary>
internal static class HonuaRestHttpClientRegistration
{
    public static IHttpClientBuilder ConfigureHonuaRestHttpClient<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        this IHttpClientBuilder httpBuilder,
        TOptions snapshot,
        HonuaRetryRules? retryRules = null)
        where TOptions : class, IHonuaClientOptions
    {
        ArgumentNullException.ThrowIfNull(httpBuilder);
        ArgumentNullException.ThrowIfNull(snapshot);
        return ConfigureRestTransport(
            httpBuilder,
            sp => (IHonuaClientOptions?)sp.GetService<IOptions<TOptions>>()?.Value ?? snapshot,
            retryRules);
    }

    public static IHttpClientBuilder ConfigureNamedHonuaRestHttpClient<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        this IHttpClientBuilder httpBuilder,
        string optionsName,
        HonuaNamedHttpOptions<TOptions> registration)
        where TOptions : class, IHonuaClientOptions
    {
        ArgumentNullException.ThrowIfNull(httpBuilder);
        ArgumentNullException.ThrowIfNull(registration.Snapshot);
        return ConfigureRestTransport(
            httpBuilder,
            sp => (IHonuaClientOptions?)sp.GetService<IOptionsMonitor<TOptions>>()?.Get(optionsName) ?? registration.Snapshot,
            registration.RetryRules);
    }

    public static IHttpClientBuilder ConfigureHonuaRestHttpClient(
        this IHttpClientBuilder httpBuilder,
        IHonuaClientOptions options,
        HonuaRetryRules? retryRules = null)
    {
        ArgumentNullException.ThrowIfNull(httpBuilder);
        ArgumentNullException.ThrowIfNull(options);
        return ConfigureRestTransport(httpBuilder, _ => options, retryRules);
    }

    private static IHttpClientBuilder ConfigureRestTransport(
        IHttpClientBuilder httpBuilder,
        Func<IServiceProvider, IHonuaClientOptions> resolveOptions,
        HonuaRetryRules? retryRules)
    {
        httpBuilder.ConfigureHttpClient(client => client.Timeout = Timeout.InfiniteTimeSpan);
        httpBuilder.ConfigurePrimaryHttpMessageHandler(sp =>
            (resolveOptions(sp).PrimaryHttpMessageHandlerFactory
                ?? HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler)());
        httpBuilder.ConfigureAdditionalHttpMessageHandlers(static (handlers, _) => KeepFirstSignIn(handlers));
        var pipeline = new RestPipeline(httpBuilder.Name);
        if (httpBuilder.Services.Any(service => service.ServiceType == typeof(RestPipeline) && pipeline.Equals(service.ImplementationInstance)))
        {
            return httpBuilder;
        }

        httpBuilder.Services.AddSingleton(pipeline);
        httpBuilder.AddResilienceHandler("honua-standard", (builder, context) =>
        {
            var effective = resolveOptions(context.ServiceProvider);
            if (!effective.EnableRetry)
            {
                return;
            }

            ConfigureResilienceStrategies(builder, effective, retryRules);
        });

        // Outside the sign-in, so that its time counts too.
        httpBuilder.ConfigureAdditionalHttpMessageHandlers((handlers, sp) =>
        {
            handlers.Insert(0, new HonuaRequestGuardHandler(resolveOptions(sp), sp.GetService<RequestClock>()));
            handlers.Insert(0, new HonuaTelemetryHandler());
        });
        return httpBuilder;
    }

    // A module that is registered again adds its sign-in again. The options of the last registration apply to the first.
    private static void KeepFirstSignIn(IList<DelegatingHandler> handlers)
    {
        foreach (var repeated in handlers.Where(static handler => handler is IRequestSignInHandler).Skip(1).ToArray())
        {
            handlers.Remove(repeated);
            repeated.Dispose();
        }
    }

    private static void ConfigureResilienceStrategies(
        ResiliencePipelineBuilder<HttpResponseMessage> builder,
        IHonuaClientOptions options,
        HonuaRetryRules? retryRules)
    {
        var retry = new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = options.MaxRetryAttempts - 1,
            UseJitter = true,
        };
        if (retryRules is not { } rules)
        {
            retry.ShouldHandle = args => ValueTask.FromResult(
                !IsExplicitlyNonRetryable(args.Outcome.Result)
                && HttpClientResiliencePredicates.IsTransient(args.Outcome));
            retry.DisableForUnsafeHttpMethods();
        }
        else
        {
            rules.Configure(retry);
        }

        ReturnAnswersThatAskForTooLongAWait(retry);
        var attemptTimeout = HonuaResilienceTimeouts.AttemptTimeout(options.Timeout);
        var mayRepeat = retryRules?.MayRepeat ?? IsSafe;
        retry.OnRetry = RememberAttemptThatMayHaveCommitted;
        builder
            .AddRetry(retry)
            .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                SamplingDuration = HonuaResilienceTimeouts.SamplingDuration(options.Timeout),
                ShouldHandle = args => ValueTask.FromResult(
                    !IsExplicitlyNonRetryable(args.Outcome.Result)
                    && HttpClientResiliencePredicates.IsTransient(args.Outcome)),
            })
            .AddTimeout(new HttpTimeoutStrategyOptions
            {
                TimeoutGenerator = args => ValueTask.FromResult(
                    mayRepeat(args.Context.GetRequestMessage()) ? attemptTimeout : Timeout.InfiniteTimeSpan),
            });
    }

    private static bool IsSafe(HttpRequestMessage? request)
        => request is null || request.Method == HttpMethod.Get || request.Method == HttpMethod.Head
            || request.Method == HttpMethod.Options || request.Method == HttpMethod.Trace;

    private static ValueTask RememberAttemptThatMayHaveCommitted(OnRetryArguments<HttpResponseMessage> attempt)
    {
        var mayHaveCommitted = attempt.Outcome.Result is { } answer
            ? answer.StatusCode == HttpStatusCode.Conflict || HttpWriteOutcome.LeavesOutcomeUnknown((int)answer.StatusCode)
            : attempt.Outcome.Exception is { } failure && !HonuaHttpFailure.NeverReachedServer(failure);
        if (mayHaveCommitted)
        {
            attempt.Context.GetRequestMessage()?.MarkReplyLost();
        }

        return ValueTask.CompletedTask;
    }

    private static void ReturnAnswersThatAskForTooLongAWait(HttpRetryStrategyOptions retry)
    {
        var (shouldRetry, delayOf) = (retry.ShouldHandle, retry.DelayGenerator);
        retry.ShouldHandle = async args =>
        {
            if (!await shouldRetry(args).ConfigureAwait(false))
            {
                return false;
            }

            var delay = delayOf is null ? null : await delayOf(new(args.Context, args.Outcome, args.AttemptNumber)).ConfigureAwait(false);
            return delay is null || (delay <= HonuaClientOptionsValidation.LongestTimer
                && delay < HonuaRequestGuardHandler.TimeLeft(args.Context.GetRequestMessage()));
        };
    }

    internal static bool IsExplicitlyNonRetryable(HttpResponseMessage? response)
        => TryParseRetryableHeader(response) == false;

    internal static bool? TryParseRetryableHeader(HttpResponseMessage? response)
    {
        if (response is null)
        {
            return null;
        }

        var raw = (GetFirstHeaderValue(response, "Honua-Retryable")
            ?? GetFirstHeaderValue(response, "Honua-Error-Retryable"))?.Trim();
        if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase) ? false : null;
    }

    private static string? GetFirstHeaderValue(HttpResponseMessage response, string name)
    {
        if (!response.Headers.TryGetValues(name, out var values))
        {
            return null;
        }

        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private sealed class HonuaTelemetryHandler : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            long start = Stopwatch.GetTimestamp();
            using Activity? activity = StartHttpActivity(request);

            try
            {
                HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
                RecordHttpResponse(start, activity, response);
                return response;
            }
            catch (Exception ex)
            {
                HonuaTelemetry.RecordRequestDuration(Stopwatch.GetElapsedTime(start).TotalSeconds, "http");
                if (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    string errorType = ex.GetType().Name;
                    HonuaTelemetry.RecordActivityError(activity, errorType, errorType);
                    HonuaTelemetry.RecordRequestError("http", errorType);
                }

                throw;
            }
        }

        private static Activity? StartHttpActivity(HttpRequestMessage request)
        {
            string method = request.Method.Method;
            Activity? activity = HonuaTelemetry.StartClientActivity($"honua.http {method}", "http");
            if (activity is not null)
            {
                activity.SetTag("http.request.method", method);
                if (!string.IsNullOrWhiteSpace(request.RequestUri?.Host))
                {
                    activity.SetTag("server.address", request.RequestUri.Host);
                }
            }

            return activity;
        }

        private static void RecordHttpResponse(long start, Activity? activity, HttpResponseMessage response)
        {
            int status = (int)response.StatusCode;
            string statusText = status.ToString(CultureInfo.InvariantCulture);
            activity?.SetTag("http.response.status_code", status);
            HonuaTelemetry.RecordRequestDuration(Stopwatch.GetElapsedTime(start).TotalSeconds, "http", statusText);

            if (status >= 400)
            {
                HonuaTelemetry.RecordActivityError(activity, statusText, response.ReasonPhrase);
                HonuaTelemetry.RecordRequestError("http", statusText, statusText);
            }
        }
    }
}

internal sealed record RestPipeline(string ClientName);

internal readonly record struct HonuaRetryRules(Action<HttpRetryStrategyOptions> Configure, Func<HttpRequestMessage?, bool> MayRepeat);

internal readonly record struct HonuaNamedHttpOptions<TOptions>(
    TOptions Snapshot,
    HonuaRetryRules? RetryRules = null);
