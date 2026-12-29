// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Grpc.Core;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Geometry;
using Honua.Sdk.Grpc.Conversion;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    /// <summary>Executes a provider-neutral feature query and streams pages over gRPC.</summary>
    public IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken = default)
        => ReadRequestedPagesAsync(request, cancellationToken).TakeRequestedAsync(request, cancellationToken);

    private IAsyncEnumerable<FeatureQueryResult> ReadRequestedPagesAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parts = SplitLongIdList(request);
        return parts.Length > 1 && ReadsRows(request)
            ? LongIdList.ReadPartsAsync(request, parts, ReadQueryPagesAsync, cancellationToken)
            : ReadQueryPagesAsync(parts is [var whole] ? whole : request, cancellationToken);
    }

    private async IAsyncEnumerable<FeatureQueryResult> ReadQueryPagesAsync(
        FeatureQueryRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!ReadsRows(request))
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

        string? streamCrs = null;
        await foreach (var page in QueryFeaturesStreamAsync(BuildStreamQuery(request), cancellationToken).ConfigureAwait(false))
        {
            var result = ToFeatureQueryResult(page);
            streamCrs = result.Crs ?? streamCrs;
            foreach (var part in (result with { Crs = streamCrs }).SplitInto(request.PageSize))
            {
                yield return part;
            }
        }
    }

    // The server rejects a stream limit above its record maximum, so a larger limit is counted here.
    // The row after the limit shows whether more rows match.
    private static Models.QueryFeaturesRequest BuildStreamQuery(FeatureQueryRequest request)
    {
        var isCountedHere = request.Limit >= request.PageSize || request.Limit >= ServerMaximumRecordCount;
        return BuildGrpcQuery(request) with { Limit = isCountedHere ? null : request.Limit + 1 };
    }

    private IAsyncEnumerable<FeatureQueryResult> QueryIdPagesAsync(FeatureQueryRequest request, CancellationToken cancellationToken)
    {
        var seenIds = new HashSet<long>();
        return LinkPager.ReadPagesAsync<FeatureQueryResult, FeatureQueryRequest>(request, ReadPageAsync, maxPages: null, cancellationToken);

        async Task<LinkedPage<FeatureQueryResult, FeatureQueryRequest>> ReadPageAsync(FeatureQueryRequest pageRequest, CancellationToken token)
        {
            var page = await QueryAsync(pageRequest, token).ConfigureAwait(false);
            if (page.ObjectIds.Any(id => !seenIds.Add(id)))
            {
                throw HonuaGrpcFailures.IncompleteResponse("The server returned an object ID twice. The result is incomplete.");
            }

            return new(page, page.ObjectIds.Count, page.HasMoreResults ? NextPage : null)
            {
                CreateIncompleteFailure = HonuaGrpcFailures.IncompleteResponse,
            };

            FeatureQueryRequest NextPage() => pageRequest with { Offset = checked((pageRequest.Offset ?? 0) + page.ObjectIds.Count) };
        }
    }

    /// <summary>Executes a gRPC feature query and streams results as feature pages.</summary>
    public async IAsyncEnumerable<Models.FeaturePage> QueryFeaturesStreamAsync(
        Models.QueryFeaturesRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var protoRequest = ProtoAdapter.ToProtoRequest(request);
        var deadline = HonuaGrpcClientSupport.CreateStreamDeadline(_options);
        var metadata = await BuildMetadataAsync("QueryFeaturesStream", deadline, cancellationToken).ConfigureAwait(false);
        var context = Call("QueryFeaturesStream");
        using var call = await HonuaGrpcClientSupport.OpenStreamAsync(
            () => _client.QueryFeaturesStream(protoRequest, metadata, deadline, cancellationToken),
            context,
            cancellationToken).ConfigureAwait(false);
        IReadOnlyList<Proto.FieldDefinition>? streamFields = null;
        Proto.CoordinateTransform? streamTransform = null;
        HonuaSpatialReference? streamSpatialReference = null;

        while (await HonuaGrpcStream.ReadNextAsync(call, context, cancellationToken).ConfigureAwait(false) is { } protoPage)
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

            var decoding = new ProtoAdapter.FeatureDecodeContext(streamFields, streamTransform, streamSpatialReference);
            yield return ProtoAdapter.FromProtoPage(protoPage, decoding);
            if (protoPage.IsLastPage)
            {
                yield break;
            }
        }

        throw new HonuaGrpcException(
            StatusCode.Unavailable, "The feature stream closed before its last page. The result is incomplete.");
    }
}
