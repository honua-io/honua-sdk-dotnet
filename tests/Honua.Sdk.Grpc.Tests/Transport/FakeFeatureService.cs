// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Globalization;
using Grpc.Core;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class FakeFeatureService(ConcurrentQueue<Proto.ApplyEditsRequest> receivedEdits)
    : Proto.FeatureService.FeatureServiceBase
{
    public const string PayloadField = "payload";
    public const int StreamPageCount = 3;
    private const string PayloadBytesFilterPrefix = "payload_bytes=";

    public static string PayloadBytesFilter(int bytes)
        => PayloadBytesFilterPrefix + bytes.ToString(CultureInfo.InvariantCulture);

    public override Task<Proto.QueryFeaturesResponse> QueryFeatures(
        Proto.QueryFeaturesRequest request,
        ServerCallContext context)
    {
        var response = new Proto.QueryFeaturesResponse { ObjectIdFieldName = "OBJECTID" };
        response.Features.Add(CreateFeature(1, ParsePayloadBytes(request.Where)));
        return Task.FromResult(response);
    }

    public override async Task QueryFeaturesStream(
        Proto.QueryFeaturesRequest request,
        IServerStreamWriter<Proto.FeaturePage> responseStream,
        ServerCallContext context)
    {
        for (var pageNumber = 1; pageNumber <= StreamPageCount; pageNumber++)
        {
            var page = new Proto.FeaturePage
            {
                ObjectIdFieldName = "OBJECTID",
                IsLastPage = pageNumber == StreamPageCount,
            };
            page.Features.Add(CreateFeature(pageNumber, payloadBytes: 0));
            await responseStream.WriteAsync(page);
        }
    }

    public override Task<Proto.ApplyEditsResponse> ApplyEdits(Proto.ApplyEditsRequest request, ServerCallContext context)
    {
        receivedEdits.Enqueue(request);
        var response = new Proto.ApplyEditsResponse();
        response.UpdateResults.AddRange(request.Updates.Select(update => new Proto.EditResult { ObjectId = update.Id, Success = true }));
        return Task.FromResult(response);
    }

    private static int ParsePayloadBytes(string where)
        => where.StartsWith(PayloadBytesFilterPrefix, StringComparison.Ordinal)
            ? int.Parse(where[PayloadBytesFilterPrefix.Length..], CultureInfo.InvariantCulture)
            : 0;

    private static Proto.Feature CreateFeature(long id, int payloadBytes)
    {
        var feature = new Proto.Feature { Id = id };
        feature.Attributes[PayloadField] = new Proto.AttributeValue { StringValue = new string('x', payloadBytes) };
        return feature;
    }
}
