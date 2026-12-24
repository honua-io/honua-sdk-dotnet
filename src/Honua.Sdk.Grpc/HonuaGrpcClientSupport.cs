// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Grpc.Net.Client;
using Grpc.Net.Client.Configuration;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Grpc;

internal static class HonuaGrpcClientSupport
{
    private const double BackoffMultiplier = 2;
    private static readonly TimeSpan InitialBackoff = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(5);

    public static TimeSpan RetryDelay(int attempt)
        => TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, (long)(InitialBackoff.Ticks * Math.Pow(BackoffMultiplier, attempt - 1))));

    public static ServiceConfig BuildServiceConfig(
        HonuaGrpcClientOptions options,
        string serviceName,
        IReadOnlyList<string> retryableMethods)
    {
        var serviceConfig = new ServiceConfig();

        if (options.EnableRetry && retryableMethods.Count > 0)
        {
            var methodConfig = new MethodConfig
            {
                RetryPolicy = new RetryPolicy
                {
                    MaxAttempts = options.MaxRetryAttempts,
                    InitialBackoff = InitialBackoff,
                    MaxBackoff = MaxBackoff,
                    BackoffMultiplier = BackoffMultiplier,
                    RetryableStatusCodes =
                    {
                        StatusCode.Unavailable,
                        StatusCode.Internal,
                        StatusCode.Unknown
                    }
                }
            };

            foreach (var method in retryableMethods)
            {
                methodConfig.Names.Add(new MethodName { Service = serviceName, Method = method });
            }

            serviceConfig.MethodConfigs.Add(methodConfig);
        }

        return serviceConfig;
    }

    public static async Task<Metadata> BuildMetadataAsync(
        HonuaGrpcCall call,
        string providerName,
        DateTime? deadline,
        CancellationToken cancellationToken)
    {
        var context = HonuaAuthenticationSupport.CreateGrpcRequest(call.Options, providerName, call.Method);
        using var wait = new RequestWait(SignInTime(call.Options, deadline), TimeProvider.System, cancellationToken);
        try
        {
            // An application's own provider can ignore the token, so the wait for it ends without it.
            return await SignInAsync(call.Options, context, wait.Token).WaitAsync(wait.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException canceled) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The caller canceled the request.", canceled, cancellationToken);
        }
        catch (Exception failure) when (RequestLimits.IsRequestFailure(failure))
        {
            var reason = wait.IsCancellationRequested ? "It did not finish within the time limit of the client options." : failure.Message;
            throw new HonuaHttpException($"The sign-in for the gRPC call {call.Method} failed: {reason}", HonuaHttpFailure.FromSignIn(failure));
        }
    }

    private static TimeSpan SignInTime(HonuaGrpcClientOptions options, DateTime? deadline)
    {
        var untilDeadline = deadline - DateTime.UtcNow ?? options.Timeout;
        return TimeSpan.FromTicks(Math.Clamp(untilDeadline.Ticks, 0, options.Timeout.Ticks));
    }

    private static async Task<Metadata> SignInAsync(
        HonuaGrpcClientOptions options, HonuaAuthenticationRequest context, CancellationToken cancellationToken)
    {
        var metadata = new Metadata();
        var apiKey = await HonuaAuthenticationSupport.ResolveApiKeyAsync(options, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(apiKey))
        {
            metadata.Add("x-api-key", apiKey);
        }

        var accessToken = await HonuaAuthenticationSupport.ResolveAccessTokenAsync(
            options,
            context,
            cancellationToken).ConfigureAwait(false);
        if (accessToken is not null && !string.IsNullOrWhiteSpace(accessToken.Token))
        {
            var tokenType = string.IsNullOrWhiteSpace(accessToken.TokenType) ? "Bearer" : accessToken.TokenType;
            metadata.Add("authorization", $"{tokenType} {accessToken.Token}");
        }

        if (options.EnableCompressionNegotiation && !string.IsNullOrWhiteSpace(options.AcceptedCompressionEncodings))
        {
            metadata.Add("grpc-accept-encoding", options.AcceptedCompressionEncodings);
        }

        await HonuaAuthenticationSupport.EmitCredentialAppliedDiagnosticAsync(
            options,
            context,
            hasApiKey: !string.IsNullOrWhiteSpace(apiKey),
            authorizationScheme: accessToken?.TokenType,
            hasAuthorization: accessToken is not null && !string.IsNullOrWhiteSpace(accessToken.Token),
            cancellationToken).ConfigureAwait(false);

        return metadata;
    }

    public static async Task<AsyncServerStreamingCall<TResponse>> OpenStreamAsync<TResponse>(
        Func<AsyncServerStreamingCall<TResponse>> open,
        HonuaGrpcCall call,
        CancellationToken cancellationToken)
    {
        try
        {
            return open();
        }
        catch (RpcException ex)
        {
            throw await HonuaGrpcFailures.TranslateAsync(ex, call, responseHeaders: null, cancellationToken).ConfigureAwait(false);
        }
    }

    public static DateTime CreateDeadline(HonuaGrpcClientOptions options)
        => DateTime.UtcNow.Add(options.TotalTimeout < options.Timeout ? options.TotalTimeout.Value : options.Timeout);

    public static DateTime? CreateStreamDeadline(HonuaGrpcClientOptions options)
        => options.TotalTimeout is { } total && total < DateTime.MaxValue - DateTime.UtcNow ? DateTime.UtcNow.Add(total) : null;

    public static void ValidateAuthenticationTransport(HonuaGrpcClientOptions options, Uri address)
    {
        if (!HasCredentials(options))
        {
            return;
        }

        if (HonuaGrpcClientOptions.RequiresHttpsForAuthentication(address))
        {
            throw new Honua.Sdk.Abstractions.HonuaConfigurationException(
                "Refusing to send gRPC credentials over an insecure connection. Use HTTPS, " +
                "or use loopback HTTP only for local development.");
        }
    }

    public static bool HasCredentials(HonuaGrpcClientOptions options)
        => HonuaAuthenticationSupport.HasCredentialSource(options);

    // GrpcChannel.Target exposes only the authority without a scheme, so preconfigured
    // non-loopback channels cannot be verified as TLS without private reflection; fail closed.
    public static Uri ResolveChannelAddress(GrpcChannel channel)
    {
        if (Uri.TryCreate(channel.Target, UriKind.Absolute, out var targetAddress) &&
            IsHttpOrHttps(targetAddress))
        {
            return targetAddress;
        }

        if (Uri.TryCreate(Uri.UriSchemeHttp + Uri.SchemeDelimiter + channel.Target, UriKind.Absolute, out var loopback) &&
            loopback.IsLoopback)
        {
            return loopback;
        }

        throw new Honua.Sdk.Abstractions.HonuaConfigurationException(
            "Refusing to send gRPC credentials over a preconfigured non-loopback GrpcChannel whose transport scheme cannot be verified without reflection. " +
            "Use the IOptions<HonuaGrpcClientOptions> constructor so the SDK verifies HTTPS, or attach credentials directly via CallCredentials on the channel.");
    }

    private static bool IsHttpOrHttps(Uri uri)
        => string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
           string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
}
