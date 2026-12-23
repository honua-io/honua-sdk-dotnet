// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Web;
using Google.Protobuf;
using Geospatial.V1;

namespace Honua.Sdk.MetaSmoke.Tests;

internal sealed class PagedFeatureHandler(int featureCount) : HttpMessageHandler
{
    private const int GrpcRowsPerMessage = 1000;
    private const int GrpcHeaderLength = 5;

    public int RequestCount { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestCount++;
        var path = request.RequestUri!.AbsolutePath;
        var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
        var response = path switch
        {
            _ when path.Contains("QueryFeaturesStream", StringComparison.Ordinal) =>
                CreateGrpcStream(await ReadGrpcLimitAsync(request, cancellationToken)),
            _ when path.Contains("FeatureServer", StringComparison.Ordinal) =>
                CreateJson(CreateGeoServicesPage(ReadWindow(query["resultOffset"], query["resultRecordCount"]))),
            _ when path.EndsWith("/wfs", StringComparison.Ordinal) =>
                CreateJson(CreateWfsPage(ReadWindow(query["STARTINDEX"], query["COUNT"]))),
            _ => CreateJson(CreateOgcPage(ReadWindow(query["offset"], query["limit"]))),
        };
        response.RequestMessage = request;
        return response;
    }

    private (int Start, int Count) ReadWindow(string? offset, string? limit)
    {
        var start = int.Parse(offset ?? "0", CultureInfo.InvariantCulture);
        return (start, Math.Min(int.Parse(limit!, CultureInfo.InvariantCulture), featureCount - start));
    }

    private object CreateGeoServicesPage((int Start, int Count) window) => new
    {
        objectIdFieldName = "OBJECTID",
        features = Enumerable.Range(window.Start, window.Count)
            .Select(id => new { attributes = new Dictionary<string, int> { ["OBJECTID"] = id } }),
        exceededTransferLimit = window.Start + window.Count < featureCount,
    };

    private object CreateWfsPage((int Start, int Count) window) => new
    {
        type = "FeatureCollection",
        numberMatched = featureCount,
        numberReturned = window.Count,
        features = CreateGeoJsonFeatures(window),
    };

    private object CreateOgcPage((int Start, int Count) window)
    {
        var end = window.Start + window.Count;
        return new
        {
            type = "FeatureCollection",
            numberMatched = featureCount,
            numberReturned = window.Count,
            features = CreateGeoJsonFeatures(window),
            links = end < featureCount
                ? new[] { new { rel = "next", href = $"?limit={window.Count}&offset={end}" } }
                : [],
        };
    }

    private static IEnumerable<object> CreateGeoJsonFeatures((int Start, int Count) window)
        => Enumerable.Range(window.Start, window.Count)
            .Select(id => new { type = "Feature", id = $"{id}", geometry = default(object), properties = new { } });

    private static HttpResponseMessage CreateJson(object body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/geo+json"),
    };

    private static async Task<int?> ReadGrpcLimitAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
        var limit = QueryFeaturesRequest.Parser.ParseFrom(body.AsSpan(GrpcHeaderLength)).ResultRecordCountLong;
        return limit == 0 ? null : (int)limit;
    }

    private HttpResponseMessage CreateGrpcStream(int? limit)
    {
        var rowCount = Math.Min(limit ?? featureCount, featureCount);
        using var body = new MemoryStream();
        for (var start = 0; start < rowCount; start += GrpcRowsPerMessage)
        {
            var page = new FeaturePage { ObjectIdFieldName = "OBJECTID", IsLastPage = start + GrpcRowsPerMessage >= rowCount };
            page.Features.AddRange(Enumerable.Range(start, Math.Min(GrpcRowsPerMessage, rowCount - start))
                .Select(id => new Feature { Id = id }));
            WriteGrpcMessage(body, page);
        }

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Version = HttpVersion.Version20,
            Content = new ByteArrayContent(body.ToArray()),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
        response.TrailingHeaders.Add("grpc-status", "0");
        return response;
    }

    private static void WriteGrpcMessage(Stream body, FeaturePage page)
    {
        var message = page.ToByteArray();
        Span<byte> header = stackalloc byte[GrpcHeaderLength];
        BinaryPrimitives.WriteInt32BigEndian(header[1..], message.Length);
        body.Write(header);
        body.Write(message);
    }
}
