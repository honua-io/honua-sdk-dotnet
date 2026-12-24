// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Honua.Sdk.Grpc.Conversion;
using Honua.Sdk.Grpc.Models;
using Microsoft.Extensions.Options;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

/// <summary>Native gRPC <c>SceneService</c> client for canonical discovery, resolution, and typed <c>TileService</c> delivery.</summary>
public sealed class HonuaSceneGrpcClient : IHonuaSceneGrpcClient, IDisposable, IAsyncDisposable
{
    private const string ProviderName = "grpc-scenes";

    private readonly Proto.SceneService.SceneServiceClient _client;
    private readonly GrpcChannel? _ownedChannel;
    private readonly HonuaGrpcClientOptions _options;
    private readonly string? _channelTarget;
    private readonly Metadata? _metadataOverride;
    private readonly Func<HonuaSceneGrpcTileDelivery, HonuaGrpcClientOptions, IHonuaSceneTileGrpcClient>? _tileClientFactory;

    /// <summary>Creates a scene gRPC client using configured options.</summary>
    public HonuaSceneGrpcClient(IOptions<HonuaGrpcClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var opts = options.Value;
        _ownedChannel = HonuaGrpcChannelFactory.Create(
            opts,
            HonuaGrpcClientSupport.BuildServiceConfig(
                opts,
                HonuaSharedGrpcChannel.SceneServiceName,
                HonuaSharedGrpcChannel.RetryableSceneMethods));
        _client = new Proto.SceneService.SceneServiceClient(_ownedChannel.Intercept(HonuaGrpcTelemetryInterceptor.Instance));
        _options = opts;
    }

    /// <summary>Creates a scene gRPC client using a preconfigured channel.</summary>
    public HonuaSceneGrpcClient(GrpcChannel channel, HonuaGrpcClientOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channel);

        var opts = options ?? new HonuaGrpcClientOptions();
        HonuaGrpcClientOptions.ValidateTimeout(opts.Timeout);
        if (HonuaGrpcClientSupport.HasCredentials(opts))
        {
            HonuaGrpcClientSupport.ValidateAuthenticationTransport(opts, HonuaGrpcClientSupport.ResolveChannelAddress(channel));
        }

        _client = new Proto.SceneService.SceneServiceClient(channel.Intercept(HonuaGrpcTelemetryInterceptor.Instance));
        _options = opts;
        _channelTarget = channel.Target;
    }

    internal HonuaSceneGrpcClient(HonuaSharedGrpcChannel sharedChannel)
    {
        ArgumentNullException.ThrowIfNull(sharedChannel);
        _client = new Proto.SceneService.SceneServiceClient(
            sharedChannel.Channel.Intercept(HonuaGrpcTelemetryInterceptor.Instance));
        _options = sharedChannel.Options;
    }

    internal HonuaSceneGrpcClient(Proto.SceneService.SceneServiceClient client, Metadata? metadata = null)
    {
        _client = client;
        _options = new HonuaGrpcClientOptions();
        _metadataOverride = metadata ?? new Metadata();
    }

    internal HonuaSceneGrpcClient(
        Proto.SceneService.SceneServiceClient client,
        HonuaGrpcClientOptions options,
        Func<HonuaSceneGrpcTileDelivery, HonuaGrpcClientOptions, IHonuaSceneTileGrpcClient>? tileClientFactory = null)
    {
        _client = client;
        HonuaGrpcClientOptions.ValidateTimeout(options.Timeout);
        _options = options;
        _tileClientFactory = tileClientFactory;
    }

    /// <summary>Lists 3D scenes from gRPC <c>SceneService.ListScenes</c> with independent serving format and content kind.</summary>
    public async Task<HonuaSceneGrpcListResponse> ListScenesAsync(
        HonuaSceneGrpcListRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        AsyncUnaryCall<Proto.ListScenesResponse>? call = null;
        try
        {
            var deadline = CreateDeadline();
            var metadata = await BuildMetadataAsync("ListScenes", deadline, cancellationToken).ConfigureAwait(false);
            call = _client.ListScenesAsync(
                SceneGrpcProtoConverter.ToProtoListRequest(request),
                metadata,
                deadline: deadline,
                cancellationToken: cancellationToken);
            var response = await call.ResponseAsync.ConfigureAwait(false);
            return SceneGrpcProtoConverter.FromProtoListResponse(response);
        }
        catch (RpcException ex)
        {
            throw await HonuaGrpcFailures.TranslateAsync(ex, Call("ListScenes"), call?.ResponseHeadersAsync, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Gets credential-free metadata for a single 3D scene from gRPC <c>SceneService.GetScene</c>.</summary>
    public async Task<HonuaSceneGrpcMetadata> GetSceneAsync(
        string sceneId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        AsyncUnaryCall<Proto.GetSceneResponse>? call = null;
        try
        {
            var deadline = CreateDeadline();
            var metadata = await BuildMetadataAsync("GetScene", deadline, cancellationToken).ConfigureAwait(false);
            call = _client.GetSceneAsync(
                new Proto.GetSceneRequest { SceneId = sceneId.Trim() },
                metadata,
                deadline: deadline,
                cancellationToken: cancellationToken);
            var response = await call.ResponseAsync.ConfigureAwait(false);
            if (response.Scene is null)
            {
                throw SceneGrpcDeliveryValidator.InvalidContract($"SceneService.GetScene returned no metadata for scene '{sceneId}'.");
            }

            return SceneGrpcProtoConverter.FromProtoMetadata(response.Scene);
        }
        catch (RpcException ex)
        {
            throw await HonuaGrpcFailures.TranslateAsync(ex, Call("GetScene"), call?.ResponseHeadersAsync, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Resolves runtime endpoints and discriminated delivery transports from gRPC <c>SceneService.ResolveScene</c>.</summary>
    public async Task<HonuaSceneGrpcResolution> ResolveSceneAsync(
        string sceneId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        AsyncUnaryCall<Proto.ResolveSceneResponse>? call = null;
        try
        {
            var deadline = CreateDeadline();
            var metadata = await BuildMetadataAsync("ResolveScene", deadline, cancellationToken).ConfigureAwait(false);
            call = _client.ResolveSceneAsync(
                new Proto.ResolveSceneRequest { SceneId = sceneId.Trim() },
                metadata,
                deadline: deadline,
                cancellationToken: cancellationToken);
            var response = await call.ResponseAsync.ConfigureAwait(false);
            return SceneGrpcProtoConverter.FromProtoResolution(response);
        }
        catch (RpcException ex)
        {
            throw await HonuaGrpcFailures.TranslateAsync(ex, Call("ResolveScene"), call?.ResponseHeadersAsync, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Opens a bound gRPC <c>TileService</c> delivery client from a resolved <see cref="HonuaSceneGrpcTileDelivery"/>.</summary>
    public IHonuaSceneTileGrpcClient OpenTileDelivery(HonuaSceneGrpcTileDelivery delivery)
    {
        SceneGrpcDeliveryValidator.ValidateTileDelivery(delivery);
        if (_tileClientFactory is not null)
        {
            return _tileClientFactory(delivery, _options);
        }

        return new HonuaSceneTileGrpcClient(delivery, _options);
    }

    /// <summary>Disposes the underlying gRPC channel when owned by this client.</summary>
    public void Dispose() => _ownedChannel?.Dispose();

    /// <summary>Asynchronously shuts down and disposes the underlying gRPC channel when owned by this client.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_ownedChannel is not null)
        {
            await _ownedChannel.ShutdownAsync().ConfigureAwait(false);
            _ownedChannel.Dispose();
        }
    }

    private Task<Metadata> BuildMetadataAsync(string methodName, DateTime? deadline, CancellationToken cancellationToken)
        => _metadataOverride is { } metadata
            ? Task.FromResult(metadata)
            : HonuaGrpcClientSupport.BuildMetadataAsync(Call(methodName), ProviderName, deadline, cancellationToken);

    private HonuaGrpcCall Call(string methodName) => new(methodName, _options, _channelTarget);

    private DateTime CreateDeadline()
        => HonuaGrpcClientSupport.CreateDeadline(_options);
}
