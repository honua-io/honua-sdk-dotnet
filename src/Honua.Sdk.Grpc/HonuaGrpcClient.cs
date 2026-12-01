// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Honua.Sdk.Abstractions.Features;
using Microsoft.Extensions.Options;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

/// <summary>gRPC client for the Honua FeatureService.</summary>
public sealed partial class HonuaGrpcClient :
    IHonuaGrpcFeatureClient,
    IFeatureReplicaPageClient,
    IHonuaFeatureQueryClient,
    IHonuaIdempotentFeatureEditClient,
    IHonuaFeatureDescriptorClient,
    IHonuaFeatureAttachmentClient,
    IDisposable,
    IAsyncDisposable
{
    private const string FeatureServiceName = "geospatial.v1.FeatureService";
    private const string UnsupportedQueryFacetReason =
        "gRPC FeatureService does not expose time-filter or grouped-statistics having facets yet; " +
        "route these queries through an attachment/query-capable provider (for example GeoServices FeatureServer) " +
        "or the GP feature gateway.";

    private static readonly FeatureEditCapabilities GrpcEditCapabilities = new()
    {
        SupportsAdds = true,
        SupportsUpdates = true,
        SupportsDeletes = true,
        SupportsRollbackOnFailure = true,
        NativeSurface = "grpc FeatureService.ApplyEdits"
    };
    private static readonly FeatureAttachmentCapabilities GrpcAttachmentCapabilities = new()
    {
        SupportsList = true,
        SupportsDownload = false,
        SupportsAdd = true,
        SupportsUpdate = true,
        SupportsDelete = true,
        NativeSurface = "grpc FeatureService attachments"
    };
    private static readonly FeatureQueryCapabilities GrpcQueryCapabilities = new()
    {
        SupportsTimeFilter = false,
        SupportsStatistics = true,
        SupportsGroupBy = true,
        SupportsHaving = false,
        NativeSurface = "grpc FeatureService.QueryFeatures",
        UnsupportedReason = UnsupportedQueryFacetReason,
    };

    private readonly Proto.FeatureService.FeatureServiceClient _client;
    private readonly GrpcChannel? _ownedChannel;
    private readonly HonuaGrpcClientOptions _options;
    private readonly Metadata? _metadataOverride;

    /// <summary>Creates a new gRPC client using the provided options.</summary>
    public HonuaGrpcClient(IOptions<HonuaGrpcClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var opts = options.Value;
        var address = HonuaGrpcClientOptions.ParseAndValidateAddress(opts);
        HonuaGrpcClientOptions.ValidateTimeout(opts.Timeout);
        HonuaGrpcClientSupport.ValidateAuthenticationTransport(opts, address);

        var channelOptions = new GrpcChannelOptions
        {
            UnsafeUseInsecureChannelCallCredentials =
                HonuaGrpcClientSupport.HasCredentials(opts) && HonuaGrpcClientOptions.IsLocalDevelopmentHttp(address),
            ServiceConfig = HonuaGrpcClientSupport.BuildServiceConfig(
                opts,
                FeatureServiceName,
                [
                    "QueryFeatures",
                    "DownloadReplicaPage",
                    "QueryFeaturesStream",
                    "DescribeService",
                    "DescribeLayer",
                    "QueryRelatedRecords",
                    "ListAttachments",
                    "GetAttachmentUrl"
                ])
        };
        if (opts.PrimaryHttpMessageHandlerFactory is { } primaryHandlerFactory)
        {
            channelOptions.HttpHandler = primaryHandlerFactory();
        }

        _ownedChannel = GrpcChannel.ForAddress(address, channelOptions);
        _client = new Proto.FeatureService.FeatureServiceClient(_ownedChannel.Intercept(HonuaGrpcTelemetryInterceptor.Instance));
        _options = opts;
    }

    /// <summary>Creates a new gRPC client using a pre-configured channel.</summary>
    public HonuaGrpcClient(GrpcChannel channel, HonuaGrpcClientOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channel);

        var opts = options ?? new HonuaGrpcClientOptions();
        HonuaGrpcClientOptions.ValidateTimeout(opts.Timeout);
        if (HonuaGrpcClientSupport.HasCredentials(opts))
        {
            HonuaGrpcClientSupport.ValidateAuthenticationTransport(opts, HonuaGrpcClientSupport.ResolveChannelAddress(channel));
        }

        _client = new Proto.FeatureService.FeatureServiceClient(channel.Intercept(HonuaGrpcTelemetryInterceptor.Instance));
        _options = opts;
    }

    internal HonuaGrpcClient(HonuaSharedGrpcChannel sharedChannel)
    {
        ArgumentNullException.ThrowIfNull(sharedChannel);
        _client = new Proto.FeatureService.FeatureServiceClient(
            sharedChannel.Channel.Intercept(HonuaGrpcTelemetryInterceptor.Instance));
        _options = sharedChannel.Options;
    }

    internal HonuaGrpcClient(Proto.FeatureService.FeatureServiceClient client, Metadata? metadata = null)
    {
        _client = client;
        _options = new HonuaGrpcClientOptions();
        _metadataOverride = metadata ?? new Metadata();
    }

    internal HonuaGrpcClient(Proto.FeatureService.FeatureServiceClient client, HonuaGrpcClientOptions options)
    {
        _client = client;
        HonuaGrpcClientOptions.ValidateTimeout(options.Timeout);
        _options = options;
    }

    /// <inheritdoc />
    public string ProviderName => "grpc";

    /// <inheritdoc />
    public FeatureEditCapabilities EditCapabilities => GrpcEditCapabilities;

    /// <inheritdoc />
    public FeatureAttachmentCapabilities AttachmentCapabilities => GrpcAttachmentCapabilities;

    /// <inheritdoc />
    public FeatureQueryCapabilities QueryCapabilities => GrpcQueryCapabilities;

    /// <inheritdoc />
    public void Dispose()
    {
        _ownedChannel?.Dispose();
    }

    /// <summary>Asynchronously shuts down and disposes the owned gRPC channel, if any.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_ownedChannel is not null)
        {
            await _ownedChannel.ShutdownAsync().ConfigureAwait(false);
            _ownedChannel.Dispose();
        }
    }

    private sealed record UnaryRpcSpec<TProtoResponse, TResult>(
        string MethodName,
        Func<Metadata, DateTime, CancellationToken, AsyncUnaryCall<TProtoResponse>> Invoke,
        Func<TProtoResponse, TResult> Convert);

    private async Task<TResult> ExecuteUnaryAsync<TProtoResponse, TResult>(
        UnaryRpcSpec<TProtoResponse, TResult> spec,
        CancellationToken cancellationToken)
    {
        AsyncUnaryCall<TProtoResponse>? call = null;
        try
        {
            var metadata = await BuildMetadataAsync(spec.MethodName, cancellationToken).ConfigureAwait(false);
            call = spec.Invoke(metadata, CreateDeadline(), cancellationToken);
            var protoResponse = await call.ResponseAsync.ConfigureAwait(false);
            return spec.Convert(protoResponse);
        }
        catch (RpcException ex)
        {
            throw HonuaGrpcException.FromRpcException(
                ex,
                await HonuaGrpcException.TryGetInitialMetadataAsync(call?.ResponseHeadersAsync).ConfigureAwait(false));
        }
    }

    private async Task<Metadata> BuildMetadataAsync(string methodName, CancellationToken cancellationToken)
        => await HonuaGrpcClientSupport.BuildMetadataAsync(
            _options,
            "grpc",
            methodName,
            _metadataOverride,
            cancellationToken).ConfigureAwait(false);

    private DateTime CreateDeadline()
        => HonuaGrpcClientSupport.CreateDeadline(_options);

    private static List<string> BuildDiscoveredCapabilities()
        => FeatureCapabilities.All
            .Where(FeatureProtocolCapabilities.DefaultsFor(FeatureProtocolIds.Grpc).Contains)
            .ToList();

    private static SourceSchema BuildSourceSchema(Models.QueryFeaturesResponse response, Models.Extent? extent)
    {
        var objectIdField = string.IsNullOrWhiteSpace(response.ObjectIdFieldName) ? null : response.ObjectIdFieldName;
        var globalIdField = string.IsNullOrWhiteSpace(response.GlobalIdFieldName) ? null : response.GlobalIdFieldName;
        return new SourceSchema
        {
            Fields = response.Fields.Select(ToSourceField).ToList(),
            PrimaryKey = objectIdField,
            ObjectIdField = objectIdField,
            GlobalIdField = globalIdField,
            GeometryType = ToSourceGeometryType(response.GeometryType),
            Extent = extent is not null ? ToFeatureBoundingBox(extent) : null,
            SpatialReference = FormatSpatialReference(response.SpatialReference),
            EditCapabilities = GrpcEditCapabilities,
            AttachmentCapabilities = GrpcAttachmentCapabilities,
        };
    }

    private static SourceField ToSourceField(Models.FieldDefinition field)
        => new()
        {
            Name = field.Name,
            Alias = string.IsNullOrWhiteSpace(field.Alias) ? null : field.Alias,
            Type = field.FieldType.ToString(),
            Nullable = field.Nullable,
            Length = field.Length > 0 ? field.Length : null,
            Required = !field.Nullable,
        };

    private static FeatureSpatialGeometryType ToSourceGeometryType(Models.GeometryType geometryType)
        => geometryType switch
        {
            Models.GeometryType.Point => FeatureSpatialGeometryType.Point,
            Models.GeometryType.MultiPoint => FeatureSpatialGeometryType.MultiPoint,
            Models.GeometryType.LineString or Models.GeometryType.MultiLineString => FeatureSpatialGeometryType.Polyline,
            Models.GeometryType.Polygon or Models.GeometryType.MultiPolygon => FeatureSpatialGeometryType.Polygon,
            _ => FeatureSpatialGeometryType.Unspecified,
        };

    private static string? FormatSpatialReference(Models.SpatialReference? spatialReference)
    {
        if (spatialReference is null)
        {
            return null;
        }

        if (spatialReference.Wkid > 0)
        {
            return spatialReference.VcsWkid > 0
                ? string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"EPSG:{spatialReference.Wkid}+{spatialReference.VcsWkid}")
                : string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"EPSG:{spatialReference.Wkid}");
        }

        return string.IsNullOrWhiteSpace(spatialReference.Wkt) ? null : spatialReference.Wkt;
    }
}
