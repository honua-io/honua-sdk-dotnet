// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Testing;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class CrsSpellingTests
{
    private static readonly CrsMisread[] MisreadByFeatureQuery =
    [
        new("the text 'EPSG:abc'", "EPSG:abc"),
        new("the text ''", "EPSG:0"),
        new("the text '-4326'", "EPSG:-4326"),
        new("the text 'not-a-crs'", "not-a-crs"),
        new("the text 'http://www.opengis.net/def/crs/EPSG/0/unknown'", "http://www.opengis.net/def/crs/EPSG/0/unknown"),
    ];

    private static readonly Dictionary<string, CrsMisread[]> Misreads = new()
    {
        ["gRPC query output CRS"] = MisreadByFeatureQuery,
        ["gRPC query box CRS"] = MisreadByFeatureQuery,
    };

    public static TheoryData<string, string> MethodsAndSpellings() => CrsSpellings.ForEach(
        "gRPC query output CRS",
        "gRPC query box CRS");

    [Theory]
    [MemberData(nameof(MethodsAndSpellings))]
    public Task EverySpelling_MeansTheSameCrsOrIsRefused(string method, string spelling)
        => CrsSpellings.AssertResolvesAsync(
            spelling, Misreads.GetValueOrDefault(method, []), crs => SendAsync(method, crs));

    private static Task<string?> SendAsync(string method, string crs) => method switch
    {
        "gRPC query output CRS" => SentCrsAsync(
            new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 }, OutputCrs = crs }, sent => sent.OutSr),
        "gRPC query box CRS" => SentCrsAsync(
            new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 }, Bbox = BoxIn(crs) }, sent => sent.SpatialFilter.SpatialReference),
        _ => throw new InvalidOperationException($"No request is defined for {method}."),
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

        var failure = await Record.ExceptionAsync(() => new HonuaGrpcClient(service.Object).QueryAsync(request));
        if (sent is null)
        {
            throw failure ?? new InvalidOperationException("No query was sent.");
        }

        var reference = select(sent);
        return reference switch
        {
            null => null,
            { Wkid: not 0 } => reference.Wkid.ToString(),
            _ => reference.Wkt,
        };
    }
}
