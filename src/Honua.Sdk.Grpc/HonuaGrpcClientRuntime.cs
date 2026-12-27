// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Grpc;

internal sealed record GrpcUnaryRpcSpec<TProtoResponse, TResult>(
    string MethodName,
    Func<Metadata, DateTime, CancellationToken, AsyncUnaryCall<TProtoResponse>> Invoke,
    Func<TProtoResponse, TResult> Convert);

internal sealed record GrpcChannelSpec(
    string ProviderName,
    string ServiceName,
    IReadOnlyList<string> RetryableMethods);

internal sealed class HonuaGrpcClientRuntime : IDisposable, IAsyncDisposable
{
    private readonly string _providerName;
    private readonly GrpcChannel? _ownedChannel;
    private readonly string? _channelTarget;
    private readonly Metadata? _metadataOverride;
    private readonly CallInvoker? _invoker;

    private HonuaGrpcClientRuntime(HonuaGrpcClientOptions options, GrpcChannelSpec spec)
    {
        var serviceConfig = HonuaGrpcClientSupport.BuildServiceConfig(options, spec.ServiceName, spec.RetryableMethods);
        _providerName = spec.ProviderName;
        Options = options;
        _ownedChannel = HonuaGrpcChannelFactory.Create(options, serviceConfig);
        _invoker = _ownedChannel.Intercept(HonuaGrpcTelemetryInterceptor.Instance);
    }

    private HonuaGrpcClientRuntime(
        string providerName,
        HonuaGrpcClientOptions options,
        RuntimeChannelState state)
    {
        _providerName = providerName;
        Options = options;
        _channelTarget = state.ChannelTarget;
        _metadataOverride = state.MetadataOverride;
        _invoker = state.Invoker;
    }

    public HonuaGrpcClientOptions Options { get; }

    public GrpcChannel? OwnedChannel => _ownedChannel;

    public CallInvoker Invoker => _invoker
        ?? throw new InvalidOperationException("This gRPC client runtime was initialized with an explicit client stub.");

    public static HonuaGrpcClientRuntime FromOptions(
        IOptions<HonuaGrpcClientOptions> options,
        GrpcChannelSpec spec)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new HonuaGrpcClientRuntime(options.Value, spec);
    }

    public static HonuaGrpcClientRuntime FromRawOptions(
        HonuaGrpcClientOptions options,
        GrpcChannelSpec spec)
        => new(options, spec);

    public static HonuaGrpcClientRuntime FromChannel(
        GrpcChannel channel,
        HonuaGrpcClientOptions? options,
        string providerName)
    {
        ArgumentNullException.ThrowIfNull(channel);

        var resolvedOptions = options ?? new HonuaGrpcClientOptions();
        HonuaGrpcClientOptions.ValidateTimeout(resolvedOptions.Timeout);
        if (HonuaGrpcClientSupport.HasCredentials(resolvedOptions))
        {
            HonuaGrpcClientSupport.ValidateAuthenticationTransport(
                resolvedOptions,
                HonuaGrpcClientSupport.ResolveChannelAddress(channel));
        }

        var state = new RuntimeChannelState(
            ChannelTarget: channel.Target,
            MetadataOverride: null,
            Invoker: channel.Intercept(HonuaGrpcTelemetryInterceptor.Instance));
        return new HonuaGrpcClientRuntime(providerName, resolvedOptions, state);
    }

    public static HonuaGrpcClientRuntime FromShared(
        HonuaSharedGrpcChannel sharedChannel,
        string providerName)
    {
        ArgumentNullException.ThrowIfNull(sharedChannel);
        var state = new RuntimeChannelState(
            ChannelTarget: null,
            MetadataOverride: null,
            Invoker: sharedChannel.Channel.Intercept(HonuaGrpcTelemetryInterceptor.Instance));
        return new HonuaGrpcClientRuntime(providerName, sharedChannel.Options, state);
    }

    public static HonuaGrpcClientRuntime ForMetadataStub(string providerName, Metadata? metadata)
        => new(
            providerName,
            new HonuaGrpcClientOptions(),
            new RuntimeChannelState(ChannelTarget: null, MetadataOverride: metadata ?? new Metadata(), Invoker: null));

    public static HonuaGrpcClientRuntime ForOptionsStub(string providerName, HonuaGrpcClientOptions options)
    {
        HonuaGrpcClientOptions.ValidateTimeout(options.Timeout);
        return new(
            providerName,
            options,
            new RuntimeChannelState(ChannelTarget: null, MetadataOverride: null, Invoker: null));
    }

    public static HonuaGrpcClientRuntime ForDerivedStub(
        string providerName,
        HonuaGrpcClientOptions options,
        Metadata? metadataOverride = null)
        => new(
            providerName,
            options,
            new RuntimeChannelState(ChannelTarget: null, MetadataOverride: metadataOverride, Invoker: null));

    public Task<TResult> ExecuteUnaryAsync<TProtoResponse, TResult>(
        GrpcUnaryRpcSpec<TProtoResponse, TResult> spec,
        CancellationToken cancellationToken)
        => ExecuteUnaryAsync(spec, CreateDeadline(), cancellationToken);

    public async Task<TResult> ExecuteUnaryAsync<TProtoResponse, TResult>(
        GrpcUnaryRpcSpec<TProtoResponse, TResult> spec,
        DateTime deadline,
        CancellationToken cancellationToken)
    {
        AsyncUnaryCall<TProtoResponse>? call = null;
        try
        {
            var metadata = await BuildMetadataAsync(spec.MethodName, deadline, cancellationToken).ConfigureAwait(false);
            call = spec.Invoke(metadata, deadline, cancellationToken);
            var response = await call.ResponseAsync.ConfigureAwait(false);
            return spec.Convert(response);
        }
        catch (RpcException ex)
        {
            throw await HonuaGrpcFailures.TranslateAsync(ex, Call(spec.MethodName), call?.ResponseHeadersAsync, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public Task<Metadata> BuildMetadataAsync(string methodName, DateTime? deadline, CancellationToken cancellationToken)
        => _metadataOverride is { } metadata
            ? Task.FromResult(metadata)
            : HonuaGrpcClientSupport.BuildMetadataAsync(Call(methodName), _providerName, deadline, cancellationToken);

    public HonuaGrpcCall Call(string methodName) => new(methodName, Options, _channelTarget);

    public DateTime CreateDeadline() => HonuaGrpcClientSupport.CreateDeadline(Options);

    public DateTime? CreateStreamDeadline() => HonuaGrpcClientSupport.CreateStreamDeadline(Options);

    public void Dispose() => _ownedChannel?.Dispose();

    public async ValueTask DisposeAsync()
    {
        if (_ownedChannel is not null)
        {
            await _ownedChannel.ShutdownAsync().ConfigureAwait(false);
            _ownedChannel.Dispose();
        }
    }

    private readonly record struct RuntimeChannelState(
        string? ChannelTarget,
        Metadata? MetadataOverride,
        CallInvoker? Invoker);
}
