// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Grpc.Core;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Geometry;
using Honua.Sdk.Grpc.Conversion;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    /// <summary>Executes a provider-neutral feature query and streams pages over gRPC.</summary>
    public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
        FeatureQueryRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ReturnCountOnly is true || request.ReturnExtentOnly is true)
        {
            yield return await QueryAsync(request, cancellationToken).ConfigureAwait(false);
            yield break;
        }

        if (request.ReturnIdsOnly is true)
        {
            await foreach (var page in QueryIdPagesAsync(request, cancellationToken).ConfigureAwait(false))
            {
                yield return page;
            }

            yield break;
        }

        await foreach (var page in QueryFeaturesStreamAsync(BuildGrpcQuery(request), cancellationToken).ConfigureAwait(false))
        {
            yield return ToFeatureQueryResult(page);
        }
    }

    private async IAsyncEnumerable<FeatureQueryResult> QueryIdPagesAsync(
        FeatureQueryRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var firstIds = new HashSet<long>();
        while (true)
        {
            var page = await QueryAsync(request, cancellationToken).ConfigureAwait(false);
            if (page.ObjectIds.Count > 0 && !firstIds.Add(page.ObjectIds[0]))
            {
                throw new InvalidOperationException("gRPC returned a repeated object ID page.");
            }

            yield return page;
            if (!page.HasMoreResults)
            {
                yield break;
            }

            if (page.ObjectIds.Count == 0)
            {
                throw new InvalidOperationException("gRPC indicated more results without returning any object IDs.");
            }

            request = request with { Offset = checked((request.Offset ?? 0) + page.ObjectIds.Count) };
        }
    }

    /// <summary>Executes a gRPC feature query and streams results as feature pages.</summary>
    public async IAsyncEnumerable<Models.FeaturePage> QueryFeaturesStreamAsync(
        Models.QueryFeaturesRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var protoRequest = ProtoAdapter.ToProtoRequest(request);
        var metadata = await BuildMetadataAsync("QueryFeaturesStream", cancellationToken).ConfigureAwait(false);
        using var call = _client.QueryFeaturesStream(
            protoRequest,
            metadata,
            deadline: CreateDeadline(),
            cancellationToken: cancellationToken);
        IReadOnlyList<Proto.FieldDefinition>? streamFields = null;
        Proto.CoordinateTransform? streamTransform = null;
        HonuaSpatialReference? streamSpatialReference = null;

        while (await MoveNextStreamPageAsync(call, cancellationToken).ConfigureAwait(false) is { } protoPage)
        {
            if (protoPage.Fields.Count > 0)
            {
                streamFields = protoPage.Fields;
            }

            if (protoPage.CoordinateTransform is not null)
            {
                streamTransform = protoPage.CoordinateTransform;
            }

            if (protoPage.SpatialReference is not null)
            {
                streamSpatialReference = GrpcGeometryConverter.ReadSpatialReference(protoPage.SpatialReference);
            }

            var context = new ProtoAdapter.FeatureDecodeContext(streamFields, streamTransform, streamSpatialReference);
            yield return ProtoAdapter.FromProtoPage(protoPage, context);
            if (protoPage.IsLastPage)
            {
                yield break;
            }
        }
    }

    private static async Task<Proto.FeaturePage?> MoveNextStreamPageAsync(
        AsyncServerStreamingCall<Proto.FeaturePage> call,
        CancellationToken cancellationToken)
    {
        try
        {
            return await call.ResponseStream.MoveNext(cancellationToken).ConfigureAwait(false)
                ? call.ResponseStream.Current
                : null;
        }
        catch (RpcException ex)
        {
            throw HonuaGrpcException.FromRpcException(
                ex,
                await HonuaGrpcException.TryGetInitialMetadataAsync(call.ResponseHeadersAsync).ConfigureAwait(false));
        }
    }
}
