// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Web;
using Xunit;

namespace Honua.Sdk.Testing;

internal enum CrsWireForm
{
    NumericCode,
    ShortCode,
    WmsCode,
    LongitudeFirstUri,
    AxisOrderPreservingUri,
}

internal sealed record CrsSpelling(int EpsgCode, bool LatitudeFirst = false, bool OgcName = false);

internal static class CrsSpellingTable
{
    private const string Crs84Uri = "http://www.opengis.net/def/crs/OGC/1.3/CRS84";

    private static readonly CrsSpelling Longitude4326 = new(4326);
    private static readonly CrsSpelling Latitude4326 = new(4326, LatitudeFirst: true);
    private static readonly CrsSpelling OgcCrs84 = new(4326, OgcName: true);
    private static readonly CrsSpelling WebMercator = new(3857);

    public static IReadOnlyDictionary<string, CrsSpelling?> Spellings { get; } = new Dictionary<string, CrsSpelling?>
    {
        ["4326"] = Longitude4326,
        ["EPSG:4326"] = Longitude4326,
        ["epsg:4326"] = Longitude4326,
        [" EPSG:4326 "] = Longitude4326,
        ["EPSG: 4326"] = Longitude4326,
        ["WKID:4326"] = Longitude4326,
        ["http://www.opengis.net/gml/srs/epsg.xml#4326"] = Longitude4326,
        ["https://epsg.io/4326"] = Longitude4326,
        ["http://spatialreference.org/ref/epsg/4326/"] = Longitude4326,
        ["GEOGCS[\"WGS 84\",DATUM[\"WGS_1984\"],UNIT[\"degree\",0.0174532925199433,AUTHORITY[\"EPSG\",\"9122\"]],AUTHORITY[\"EPSG\",\"4326\"]]"] = Longitude4326,
        ["urn:ogc:def:crs:EPSG::4326"] = Latitude4326,
        ["urn:ogc:def:crs:EPSG:9.9.1:4326"] = Latitude4326,
        ["urn:x-ogc:def:crs:EPSG:4326"] = Latitude4326,
        ["URN:OGC:DEF:CRS:EPSG::4326"] = Latitude4326,
        ["http://www.opengis.net/def/crs/EPSG/0/4326"] = Latitude4326,
        ["https://www.opengis.net/def/crs/EPSG/0/4326"] = Latitude4326,
        ["<http://www.opengis.net/def/crs/EPSG/0/4326>"] = Latitude4326,
        ["CRS84"] = OgcCrs84,
        ["OGC:CRS84"] = OgcCrs84,
        ["CRS:84"] = OgcCrs84,
        ["urn:ogc:def:crs:OGC:1.3:CRS84"] = OgcCrs84,
        ["urn:ogc:def:crs:OGC::CRS84"] = OgcCrs84,
        ["urn:ogc:def:crs:OGC:CRS84"] = OgcCrs84,
        ["urn:ogc:def:crs:OGC:2:84"] = OgcCrs84,
        [Crs84Uri] = OgcCrs84,
        ["https://www.opengis.net/def/crs/OGC/0/CRS84"] = OgcCrs84,
        ["3857"] = WebMercator,
        ["EPSG:3857"] = WebMercator,
        ["urn:ogc:def:crs:EPSG::3857"] = WebMercator,
        ["http://www.opengis.net/def/crs/EPSG/0/3857"] = WebMercator,
        ["102100"] = WebMercator,
        ["EPSG:102100"] = WebMercator,
        ["ESRI:102100"] = WebMercator,
        ["102113"] = WebMercator,
        ["900913"] = WebMercator,
        ["EPSG:3785"] = WebMercator,
        ["PROJCRS[\"WGS 84 / Pseudo-Mercator\",BASEGEOGCRS[\"WGS 84\",ID[\"EPSG\",4326]],ID[\"EPSG\",3857]]"] = WebMercator,
        ["EPSG:abc"] = null,
        ["EPSG:0"] = null,
        ["EPSG:-4326"] = null,
        ["-4326"] = null,
        ["EPSG:4326:9"] = null,
        ["not-a-crs"] = null,
        ["urn:ogc:def:crs:EPSG::"] = null,
        ["http://www.opengis.net/def/crs/EPSG/0/unknown"] = null,
    };

    public static TheoryData<string, string> ForEach(IEnumerable<string> requests)
    {
        var cases = new TheoryData<string, string>();
        foreach (var request in requests)
        {
            foreach (var spelling in Spellings.Keys)
            {
                cases.Add(request, spelling);
            }
        }

        return cases;
    }

    public static async Task AssertSentAsync(string spelling, CrsWireForm form, Func<string, Task<string?>> send)
    {
        if (Spellings[spelling] is { } expected)
        {
            Assert.Equal(Describe(expected, form), await send(spelling));
            return;
        }

        var refusal = await Assert.ThrowsAnyAsync<ArgumentException>(() => send(spelling));
        Assert.Contains(spelling, refusal.Message);
    }

    public static async Task<string?> SentParameterAsync(string parameter, Func<HttpClient, Task> call)
    {
        var requests = 0;
        string? sent = null;
        using var http = new HttpClient(new CapturingHandler(async request =>
        {
            requests++;
            var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
            var form = HttpUtility.ParseQueryString(request.Content is null ? "" : await request.Content.ReadAsStringAsync());
            sent = query[parameter] ?? form[parameter];
        }))
        { BaseAddress = new Uri("http://localhost:5000") };

        try
        {
            await call(http);
        }
        catch (Exception) when (requests > 0)
        {
            // The stub server refuses every request; the test reads only what was sent.
        }

        return sent;
    }

    private static string Describe(CrsSpelling expected, CrsWireForm form) => form switch
    {
        CrsWireForm.NumericCode => $"{expected.EpsgCode}",
        CrsWireForm.ShortCode => $"EPSG:{expected.EpsgCode}",
        CrsWireForm.WmsCode => expected.OgcName ? "CRS:84" : $"EPSG:{expected.EpsgCode}",
        _ when expected.EpsgCode == 4326 && !(expected.LatitudeFirst && form == CrsWireForm.AxisOrderPreservingUri) => Crs84Uri,
        _ => $"http://www.opengis.net/def/crs/EPSG/0/{expected.EpsgCode}",
    };

    private sealed class CapturingHandler(Func<HttpRequestMessage, Task> capture) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await capture(request);
            return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{}") };
        }
    }
}
