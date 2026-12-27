// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Grpc.Net.Client;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Geometry;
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
    private const string GrpcProviderName = "grpc";
    private const string UnsupportedQueryFacetReason =
        "gRPC FeatureService does not support time filters, statistics, group-by or having clauses; " +
        "query the GeoServices FeatureServer (enable UseGeoServices) or route through IHonuaFeatureGateway, " +
        "which sends these queries to a capable provider.";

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
        SupportsStatistics = false,
        SupportsGroupBy = false,
        SupportsHaving = false,
        NativeSurface = "grpc FeatureService.QueryFeatures",
        UnsupportedReason = UnsupportedQueryFacetReason,
    };

    private static readonly GrpcChannelSpec ChannelSpec = new(
        GrpcProviderName,
        HonuaSharedGrpcChannel.FeatureServiceName,
        HonuaSharedGrpcChannel.RetryableFeatureMethods);

    private readonly Proto.FeatureService.FeatureServiceClient _client;
    private readonly HonuaGrpcClientRuntime _runtime;
    private HonuaGrpcClientOptions _options => _runtime.Options;

    internal GrpcChannel? OwnedChannel => _runtime.OwnedChannel;

    /// <summary>Creates a new gRPC client using the provided options.</summary>
    public HonuaGrpcClient(IOptions<HonuaGrpcClientOptions> options)
    {
        _runtime = HonuaGrpcClientRuntime.FromOptions(options, ChannelSpec);
        _client = new Proto.FeatureService.FeatureServiceClient(_runtime.Invoker);
    }

    /// <summary>Creates a new gRPC client using a pre-configured channel.</summary>
    public HonuaGrpcClient(GrpcChannel channel, HonuaGrpcClientOptions? options = null)
    {
        _runtime = HonuaGrpcClientRuntime.FromChannel(channel, options, GrpcProviderName);
        _client = new Proto.FeatureService.FeatureServiceClient(_runtime.Invoker);
    }

    internal HonuaGrpcClient(HonuaSharedGrpcChannel sharedChannel)
    {
        _runtime = HonuaGrpcClientRuntime.FromShared(sharedChannel, GrpcProviderName);
        _client = new Proto.FeatureService.FeatureServiceClient(_runtime.Invoker);
    }

    internal HonuaGrpcClient(Proto.FeatureService.FeatureServiceClient client, Metadata? metadata = null)
    {
        _client = client;
        _runtime = HonuaGrpcClientRuntime.ForMetadataStub(GrpcProviderName, metadata);
    }

    internal HonuaGrpcClient(Proto.FeatureService.FeatureServiceClient client, HonuaGrpcClientOptions options)
    {
        _client = client;
        _runtime = HonuaGrpcClientRuntime.ForOptionsStub(GrpcProviderName, options);
    }

    /// <inheritdoc />
    public string ProviderName => GrpcProviderName;

    /// <inheritdoc />
    public FeatureEditCapabilities EditCapabilities => GrpcEditCapabilities;

    /// <inheritdoc />
    public FeatureAttachmentCapabilities AttachmentCapabilities => GrpcAttachmentCapabilities;

    /// <inheritdoc />
    public FeatureQueryCapabilities QueryCapabilities => GrpcQueryCapabilities;

    /// <inheritdoc />
    public void Dispose() => _runtime.Dispose();

    /// <summary>Asynchronously shuts down and disposes the owned gRPC channel, if any.</summary>
    public ValueTask DisposeAsync() => _runtime.DisposeAsync();

    private sealed record UnaryRpcSpec<TProtoResponse, TResult>(
        string MethodName,
        Func<Metadata, DateTime, CancellationToken, AsyncUnaryCall<TProtoResponse>> Invoke,
        Func<TProtoResponse, TResult> Convert);

    private Task<TResult> ExecuteUnaryAsync<TProtoResponse, TResult>(
        UnaryRpcSpec<TProtoResponse, TResult> spec,
        CancellationToken cancellationToken)
        => _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<TProtoResponse, TResult>(spec.MethodName, spec.Invoke, spec.Convert),
            cancellationToken);

    private Task<TResult> ExecuteUnaryAsync<TProtoResponse, TResult>(
        UnaryRpcSpec<TProtoResponse, TResult> spec,
        DateTime deadline,
        CancellationToken cancellationToken)
        => _runtime.ExecuteUnaryAsync(
            new GrpcUnaryRpcSpec<TProtoResponse, TResult>(spec.MethodName, spec.Invoke, spec.Convert),
            deadline,
            cancellationToken);

    private Task<Metadata> BuildMetadataAsync(string methodName, DateTime? deadline, CancellationToken cancellationToken)
        => _runtime.BuildMetadataAsync(methodName, deadline, cancellationToken);

    private HonuaGrpcCall Call(string methodName) => _runtime.Call(methodName);

    private DateTime CreateDeadline() => _runtime.CreateDeadline();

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
            EditCapabilities = UndeclaredEditCapabilities,
            AttachmentCapabilities = UndeclaredAttachmentCapabilities,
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

        if (HonuaSpatialReference.LabelFor(spatialReference.Wkid, spatialReference.LatestWkid) is { } label)
        {
            return spatialReference.VcsWkid > 0
                ? HonuaSpatialReference.Parse(label).WithVerticalWkid(spatialReference.VcsWkid).Identifier
                : label;
        }

        return string.IsNullOrWhiteSpace(spatialReference.Wkt) ? null : spatialReference.Wkt;
    }
}
