// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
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

    private static readonly GrpcChannelSpec ChannelSpec = new(
        ProviderName,
        HonuaSharedGrpcChannel.SceneServiceName,
        HonuaSharedGrpcChannel.RetryableSceneMethods);

    private readonly Proto.SceneService.SceneServiceClient _client;
    private readonly HonuaGrpcClientRuntime _runtime;
    private readonly Func<HonuaSceneGrpcTileDelivery, HonuaGrpcClientOptions, IHonuaSceneTileGrpcClient>? _tileClientFactory;

    internal GrpcChannel? OwnedChannel => _runtime.OwnedChannel;

    /// <summary>Creates a scene gRPC client using configured options.</summary>
    public HonuaSceneGrpcClient(IOptions<HonuaGrpcClientOptions> options)
    {
        _runtime = HonuaGrpcClientRuntime.FromOptions(options, ChannelSpec);
        _client = new Proto.SceneService.SceneServiceClient(_runtime.Invoker);
    }

    /// <summary>Creates a scene gRPC client using a preconfigured channel.</summary>
    public HonuaSceneGrpcClient(GrpcChannel channel, HonuaGrpcClientOptions? options = null)
    {
        _runtime = HonuaGrpcClientRuntime.FromChannel(channel, options, ProviderName);
        _client = new Proto.SceneService.SceneServiceClient(_runtime.Invoker);
    }

    internal HonuaSceneGrpcClient(HonuaSharedGrpcChannel sharedChannel)
    {
        _runtime = HonuaGrpcClientRuntime.FromShared(sharedChannel, ProviderName);
        _client = new Proto.SceneService.SceneServiceClient(_runtime.Invoker);
    }

    internal HonuaSceneGrpcClient(Proto.SceneService.SceneServiceClient client, Metadata? metadata = null)
    {
        _client = client;
        _runtime = HonuaGrpcClientRuntime.ForMetadataStub(ProviderName, metadata);
    }

    internal HonuaSceneGrpcClient(
        Proto.SceneService.SceneServiceClient client,
        HonuaGrpcClientOptions options,
        Func<HonuaSceneGrpcTileDelivery, HonuaGrpcClientOptions, IHonuaSceneTileGrpcClient>? tileClientFactory = null)
    {
        _client = client;
        _runtime = HonuaGrpcClientRuntime.ForOptionsStub(ProviderName, options);
        _tileClientFactory = tileClientFactory;
    }

    /// <summary>Lists 3D scenes from gRPC <c>SceneService.ListScenes</c> with independent serving format and content kind.</summary>
    public Task<HonuaSceneGrpcListResponse> ListScenesAsync(
        HonuaSceneGrpcListRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var protoRequest = SceneGrpcProtoConverter.ToProtoListRequest(request);
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.ListScenesResponse, HonuaSceneGrpcListResponse>(
                "ListScenes",
                (metadata, deadline, token) => _client.ListScenesAsync(protoRequest, metadata, deadline: deadline, cancellationToken: token),
                SceneGrpcProtoConverter.FromProtoListResponse),
            cancellationToken);
    }

    /// <summary>Gets credential-free metadata for a single 3D scene from gRPC <c>SceneService.GetScene</c>.</summary>
    public Task<HonuaSceneGrpcMetadata> GetSceneAsync(
        string sceneId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);
        var protoRequest = new Proto.GetSceneRequest { SceneId = sceneId.Trim() };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.GetSceneResponse, HonuaSceneGrpcMetadata>(
                "GetScene",
                (metadata, deadline, token) => _client.GetSceneAsync(protoRequest, metadata, deadline: deadline, cancellationToken: token),
                response =>
                {
                    if (response.Scene is null)
                    {
                        throw SceneGrpcDeliveryValidator.InvalidContract($"SceneService.GetScene returned no metadata for scene '{sceneId}'.");
                    }

                    return SceneGrpcProtoConverter.FromProtoMetadata(response.Scene);
                }),
            cancellationToken);
    }

    /// <summary>Resolves runtime endpoints and discriminated delivery transports from gRPC <c>SceneService.ResolveScene</c>.</summary>
    public Task<HonuaSceneGrpcResolution> ResolveSceneAsync(
        string sceneId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);
        var protoRequest = new Proto.ResolveSceneRequest { SceneId = sceneId.Trim() };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.ResolveSceneResponse, HonuaSceneGrpcResolution>(
                "ResolveScene",
                (metadata, deadline, token) => _client.ResolveSceneAsync(protoRequest, metadata, deadline: deadline, cancellationToken: token),
                SceneGrpcProtoConverter.FromProtoResolution),
            cancellationToken);
    }

    /// <summary>Opens a bound gRPC <c>TileService</c> delivery client from a resolved <see cref="HonuaSceneGrpcTileDelivery"/>.</summary>
    public IHonuaSceneTileGrpcClient OpenTileDelivery(HonuaSceneGrpcTileDelivery delivery)
    {
        SceneGrpcDeliveryValidator.ValidateTileDelivery(delivery);
        if (_tileClientFactory is not null)
        {
            return _tileClientFactory(delivery, _runtime.Options);
        }

        return new HonuaSceneTileGrpcClient(delivery, _runtime.Options);
    }

    /// <summary>Disposes the underlying gRPC channel when owned by this client.</summary>
    public void Dispose() => _runtime.Dispose();

    /// <summary>Asynchronously shuts down and disposes the underlying gRPC channel when owned by this client.</summary>
    public ValueTask DisposeAsync() => _runtime.DisposeAsync();
}
