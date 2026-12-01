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
    /// <inheritdoc />
    public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
        FeatureQueryRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var page in QueryFeaturesStreamAsync(BuildGrpcQuery(request), cancellationToken).ConfigureAwait(false))
        {
            yield return ToFeatureQueryResult(page);
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<Models.FeaturePage> QueryFeaturesStreamAsync(
        Models.QueryFeaturesRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var protoRequest = ProtoAdapter.ToProtoRequest(request);
        var metadata = await BuildMetadataAsync("QueryFeaturesStream", cancellationToken).ConfigureAwait(false);
        var call = _client.QueryFeaturesStream(
            protoRequest,
            metadata,
            deadline: CreateDeadline(),
            cancellationToken: cancellationToken);
        IReadOnlyList<Proto.FieldDefinition>? streamFields = null;
        Proto.CoordinateTransform? streamTransform = null;
        HonuaSpatialReference? streamSpatialReference = null;
        try
        {
            while (true)
            {
                Proto.FeaturePage protoPage;
                try
                {
                    if (!await call.ResponseStream.MoveNext(cancellationToken).ConfigureAwait(false))
                    {
                        yield break;
                    }

                    protoPage = call.ResponseStream.Current;
                }
                catch (RpcException ex)
                {
                    throw HonuaGrpcException.FromRpcException(
                        ex,
                        await HonuaGrpcException.TryGetInitialMetadataAsync(call.ResponseHeadersAsync).ConfigureAwait(false));
                }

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
                var page = ProtoAdapter.FromProtoPage(protoPage, context);
                yield return page;
                if (protoPage.IsLastPage)
                {
                    yield break;
                }
            }
        }
        finally
        {
            call.Dispose();
        }
    }
}
