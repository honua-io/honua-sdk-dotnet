// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Testing;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class CrsSpellingTableTests
{
    private static readonly Dictionary<string, CrsWireForm> Requests = new()
    {
        ["gRPC query output CRS"] = CrsWireForm.NumericCode,
        ["gRPC query box CRS"] = CrsWireForm.NumericCode,
    };

    public static TheoryData<string, string> RequestsAndSpellings() => CrsSpellingTable.ForEach(Requests.Keys);

    [Theory]
    [MemberData(nameof(RequestsAndSpellings))]
    public Task EverySpelling_IsSentAsTheSameCrsOrRefused(string request, string spelling)
        => CrsSpellingTable.AssertSentAsync(spelling, Requests[request], crs => SendAsync(request, crs));

    private static Task<string?> SendAsync(string request, string crs) => request switch
    {
        "gRPC query output CRS" => SentCrsAsync(
            new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 }, OutputCrs = crs }, sent => sent.OutSr),
        "gRPC query box CRS" => SentCrsAsync(
            new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 }, Bbox = BoxIn(crs) }, sent => sent.SpatialFilter.SpatialReference),
        _ => throw new InvalidOperationException($"No request is defined for {request}."),
    };

    private static FeatureBoundingBox BoxIn(string crs) => new FeatureBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4, Crs = crs };

    private static async Task<string?> SentCrsAsync(
        FeatureQueryRequest request, Func<Proto.QueryFeaturesRequest, Proto.SpatialReference?> select)
    {
        Proto.QueryFeaturesRequest? sent = null;
        var service = new Mock<Proto.FeatureService.FeatureServiceClient>();
        service
            .Setup(client => client.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>((message, _, _, _) => sent = message)
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "captured")));

        try
        {
            await new HonuaGrpcClient(service.Object).QueryAsync(request);
        }
        catch (Exception) when (sent is not null)
        {
            // The stub server refuses every request; the test reads only what was sent.
        }

        var reference = select(sent!);
        return reference switch
        {
            null => null,
            { Wkid: not 0 } => reference.Wkid.ToString(),
            _ => reference.Wkt,
        };
    }
}
