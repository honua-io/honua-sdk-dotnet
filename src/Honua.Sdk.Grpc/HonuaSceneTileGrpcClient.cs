// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Honua.Sdk.Grpc.Conversion;
using Honua.Sdk.Grpc.Models;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

/// <summary>Bound gRPC <c>TileService</c> client created from a resolved <see cref="HonuaSceneGrpcTileDelivery"/>.</summary>
public sealed class HonuaSceneTileGrpcClient : IHonuaSceneTileGrpcClient
{
    private const string ProviderName = "grpc-tiles";

    private readonly HonuaSceneGrpcTileDelivery _delivery;
    private readonly Proto.TileService.TileServiceClient _client;
    private readonly GrpcChannel? _ownedChannel;
    private readonly HonuaGrpcClientOptions _options;
    private readonly Metadata? _metadataOverride;

    /// <summary>Opens a bound <c>TileService</c> delivery client targeting the resolved endpoint.</summary>
    public HonuaSceneTileGrpcClient(HonuaSceneGrpcTileDelivery delivery, HonuaGrpcClientOptions? options = null)
    {
        SceneGrpcDeliveryValidator.ValidateTileDelivery(delivery);
        _delivery = delivery;
        _options = CreateDerivedOptions(delivery, options);
        _ownedChannel = HonuaGrpcChannelFactory.Create(
            _options,
            HonuaGrpcClientSupport.BuildServiceConfig(
                _options,
                HonuaSharedGrpcChannel.TileServiceName,
                HonuaSharedGrpcChannel.RetryableTileMethods));
        _client = new Proto.TileService.TileServiceClient(_ownedChannel.Intercept(HonuaGrpcTelemetryInterceptor.Instance));
    }

    internal HonuaSceneTileGrpcClient(
        HonuaSceneGrpcTileDelivery delivery,
        Proto.TileService.TileServiceClient client,
        HonuaGrpcClientOptions? options = null)
    {
        SceneGrpcDeliveryValidator.ValidateTileDelivery(delivery);
        _delivery = delivery;
        _client = client;
        _options = CreateDerivedOptions(delivery, options);
    }

    internal HonuaSceneTileGrpcClient(
        HonuaSceneGrpcTileDelivery delivery,
        Proto.TileService.TileServiceClient client,
        Metadata metadataOverride)
    {
        SceneGrpcDeliveryValidator.ValidateTileDelivery(delivery);
        _delivery = delivery;
        _client = client;
        _options = CreateDerivedOptions(delivery, source: null);
        _metadataOverride = metadataOverride;
    }

    /// <summary>Stable scene identifier bound from scene resolution.</summary>
    public string SceneId => _delivery.SceneId;

    /// <summary>Credential-free target URI selected by scene resolution.</summary>
    public Uri TargetUri => _delivery.TargetUri;

    /// <summary>Closed gRPC wire transport profile selected by scene resolution.</summary>
    public HonuaGrpcTransport TransportProfile => _delivery.TransportProfile;

    /// <summary>Fetches a single 3D tile payload for a node in the bound scene via <c>TileService.GetTile</c>.</summary>
    public async Task<HonuaSceneTile> GetTileAsync(
        string nodeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeId);

        AsyncUnaryCall<Proto.GetTileResponse>? call = null;
        try
        {
            var metadata = await BuildMetadataAsync("GetTile", cancellationToken).ConfigureAwait(false);
            call = _client.GetTileAsync(
                new Proto.GetTileRequest
                {
                    SceneId = _delivery.SceneId,
                    NodeId = nodeId.Trim(),
                },
                metadata,
                deadline: CreateDeadline(),
                cancellationToken: cancellationToken);
            var response = await call.ResponseAsync.ConfigureAwait(false);
            if (response.Tile is null)
            {
                throw SceneGrpcDeliveryValidator.InvalidContract(
                    $"TileService.GetTile returned no tile payload for node '{nodeId}' in scene '{_delivery.SceneId}'.");
            }

            return SceneGrpcProtoConverter.FromProtoTile(response.Tile);
        }
        catch (RpcException ex)
        {
            throw HonuaGrpcException.FromRpcException(
                ex,
                await HonuaGrpcException.TryGetInitialMetadataAsync(call?.ResponseHeadersAsync).ConfigureAwait(false));
        }
    }

    /// <summary>Streams 3D tile payloads for the bound scene via <c>TileService.StreamTiles</c>.</summary>
    public async IAsyncEnumerable<HonuaSceneTile> StreamTilesAsync(
        HonuaSceneTileStreamRequest? request = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        AsyncServerStreamingCall<Proto.Tile>? call = null;
        try
        {
            var metadata = await BuildMetadataAsync("StreamTiles", cancellationToken).ConfigureAwait(false);
            call = _client.StreamTiles(
                SceneGrpcProtoConverter.ToProtoStreamTilesRequest(_delivery.SceneId, request),
                metadata,
                deadline: CreateDeadline(),
                cancellationToken: cancellationToken);

            while (await MoveNextTileAsync(call, cancellationToken).ConfigureAwait(false))
            {
                yield return SceneGrpcProtoConverter.FromProtoTile(call.ResponseStream.Current);
            }
        }
        finally
        {
            call?.Dispose();
        }
    }

    /// <summary>Disposes the underlying gRPC channel opened for this delivery.</summary>
    public void Dispose() => _ownedChannel?.Dispose();

    /// <summary>Asynchronously shuts down and disposes the underlying gRPC channel opened for this delivery.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_ownedChannel is not null)
        {
            await _ownedChannel.ShutdownAsync().ConfigureAwait(false);
            _ownedChannel.Dispose();
        }
    }

    private static async Task<bool> MoveNextTileAsync(
        AsyncServerStreamingCall<Proto.Tile> call,
        CancellationToken cancellationToken)
    {
        try
        {
            return await call.ResponseStream.MoveNext(cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex)
        {
            throw HonuaGrpcException.FromRpcException(
                ex,
                await HonuaGrpcException.TryGetInitialMetadataAsync(call.ResponseHeadersAsync).ConfigureAwait(false));
        }
    }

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
        derived.EnableCompressionNegotiation = source.EnableCompressionNegotiation;
        derived.AcceptedCompressionEncodings = source.AcceptedCompressionEncodings;
        derived.MaxReceiveMessageSize = source.MaxReceiveMessageSize;
        return derived;
    }

    private Task<Metadata> BuildMetadataAsync(string methodName, CancellationToken cancellationToken)
        => HonuaGrpcClientSupport.BuildMetadataAsync(_options, ProviderName, methodName, _metadataOverride, cancellationToken);

    private DateTime CreateDeadline()
        => HonuaGrpcClientSupport.CreateDeadline(_options);
}
