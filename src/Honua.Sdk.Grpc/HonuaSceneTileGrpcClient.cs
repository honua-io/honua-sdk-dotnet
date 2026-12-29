// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Grpc.Core;
using Honua.Sdk.Grpc.Conversion;
using Honua.Sdk.Grpc.Models;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

/// <summary>Bound gRPC <c>TileService</c> client created from a resolved <see cref="HonuaSceneGrpcTileDelivery"/>.</summary>
public sealed class HonuaSceneTileGrpcClient : IHonuaSceneTileGrpcClient
{
    private const string ProviderName = "grpc-tiles";

    private static readonly GrpcChannelSpec ChannelSpec = new(
        ProviderName,
        HonuaSharedGrpcChannel.TileServiceName,
        HonuaSharedGrpcChannel.RetryableTileMethods);

    private readonly HonuaSceneGrpcTileDelivery _delivery;
    private readonly Proto.TileService.TileServiceClient _client;
    private readonly HonuaGrpcClientRuntime _runtime;

    /// <summary>Opens a bound <c>TileService</c> delivery client targeting the resolved endpoint.</summary>
    public HonuaSceneTileGrpcClient(HonuaSceneGrpcTileDelivery delivery, HonuaGrpcClientOptions? options = null)
    {
        SceneGrpcDeliveryValidator.ValidateTileDelivery(delivery);
        _delivery = delivery;
        var derived = CreateDerivedOptions(delivery, options);
        _runtime = HonuaGrpcClientRuntime.FromRawOptions(derived, ChannelSpec);
        _client = new Proto.TileService.TileServiceClient(_runtime.Invoker);
    }

    internal HonuaSceneTileGrpcClient(
        HonuaSceneGrpcTileDelivery delivery,
        Proto.TileService.TileServiceClient client,
        HonuaGrpcClientOptions? options = null)
    {
        SceneGrpcDeliveryValidator.ValidateTileDelivery(delivery);
        _delivery = delivery;
        _client = client;
        _runtime = HonuaGrpcClientRuntime.ForDerivedStub(ProviderName, CreateDerivedOptions(delivery, options));
    }

    internal HonuaSceneTileGrpcClient(
        HonuaSceneGrpcTileDelivery delivery,
        Proto.TileService.TileServiceClient client,
        Metadata metadataOverride)
    {
        SceneGrpcDeliveryValidator.ValidateTileDelivery(delivery);
        _delivery = delivery;
        _client = client;
        _runtime = HonuaGrpcClientRuntime.ForDerivedStub(
            ProviderName,
            CreateDerivedOptions(delivery, source: null),
            metadataOverride);
    }

    /// <summary>Stable scene identifier bound from scene resolution.</summary>
    public string SceneId => _delivery.SceneId;

    /// <summary>Credential-free target URI selected by scene resolution.</summary>
    public Uri TargetUri => _delivery.TargetUri;

    /// <summary>Closed gRPC wire transport profile selected by scene resolution.</summary>
    public HonuaGrpcTransport TransportProfile => _delivery.TransportProfile;

    /// <summary>Fetches a single 3D tile payload for a node in the bound scene via <c>TileService.GetTile</c>.</summary>
    public Task<HonuaSceneTile> GetTileAsync(
        string nodeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeId);
        var protoRequest = new Proto.GetTileRequest
        {
            SceneId = _delivery.SceneId,
            NodeId = nodeId.Trim(),
        };
        return _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<Proto.GetTileResponse, HonuaSceneTile>(
                "GetTile",
                (metadata, deadline, token) => _client.GetTileAsync(protoRequest, metadata, deadline: deadline, cancellationToken: token),
                response =>
                {
                    if (response.Tile is null)
                    {
                        throw SceneGrpcDeliveryValidator.InvalidContract(
                            $"TileService.GetTile returned no tile payload for node '{nodeId}' in scene '{_delivery.SceneId}'.");
                    }

                    return SceneGrpcProtoConverter.FromProtoTile(response.Tile);
                }),
            cancellationToken);
    }

    /// <summary>Streams 3D tile payloads for the bound scene via <c>TileService.StreamTiles</c>.</summary>
    public async IAsyncEnumerable<HonuaSceneTile> StreamTilesAsync(
        HonuaSceneTileStreamRequest? request = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var deadline = _runtime.CreateStreamDeadline();
        var metadata = await _runtime.BuildMetadataAsync("StreamTiles", deadline, cancellationToken).ConfigureAwait(false);
        var protoRequest = SceneGrpcProtoConverter.ToProtoStreamTilesRequest(_delivery.SceneId, request);
        var context = _runtime.Call("StreamTiles");
        using var call = await HonuaGrpcClientSupport.OpenStreamAsync(
            () => _client.StreamTiles(protoRequest, metadata, deadline, cancellationToken),
            context,
            cancellationToken).ConfigureAwait(false);

        while (await HonuaGrpcStream.ReadNextAsync(call, context, cancellationToken).ConfigureAwait(false) is { } tile)
        {
            yield return SceneGrpcProtoConverter.FromProtoTile(tile);
        }
    }

    /// <summary>Disposes the underlying gRPC channel opened for this delivery.</summary>
    public void Dispose() => _runtime.Dispose();

    /// <summary>Asynchronously shuts down and disposes the underlying gRPC channel opened for this delivery.</summary>
    public ValueTask DisposeAsync() => _runtime.DisposeAsync();

    private static HonuaGrpcClientOptions CreateDerivedOptions(
        HonuaSceneGrpcTileDelivery delivery,
        HonuaGrpcClientOptions? source)
    {
        var derived = new HonuaGrpcClientOptions
        {
            BaseAddress = delivery.TargetUri,
            Transport = delivery.TransportProfile,
        };
        if (source is null)
        {
            return derived;
        }

        source.RequireTileOrigin(delivery.TargetUri);
        derived.ApiKey = source.ApiKey;
        derived.ApiKeyProvider = source.ApiKeyProvider;
        derived.BearerToken = source.BearerToken;
        derived.BearerTokenProvider = source.BearerTokenProvider;
        derived.AccessTokenProvider = source.AccessTokenProvider;
        derived.AuthenticationScopes = source.AuthenticationScopes;
        derived.AuthenticationAudience = source.AuthenticationAudience;
        derived.AuthenticationDiagnostics = source.AuthenticationDiagnostics;
        derived.PrimaryHttpMessageHandlerFactory = source.PrimaryHttpMessageHandlerFactory;
        derived.EnableRetry = source.EnableRetry;
        derived.MaxRetryAttempts = source.MaxRetryAttempts;
        derived.Timeout = source.Timeout;
        derived.TotalTimeout = source.TotalTimeout;
        derived.EnableCompressionNegotiation = source.EnableCompressionNegotiation;
        derived.AcceptedCompressionEncodings = source.AcceptedCompressionEncodings;
        derived.MaxReceiveMessageSize = source.MaxReceiveMessageSize;
        return derived;
    }
}
