// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Web;
using Xunit;

namespace Honua.Sdk.Testing;

internal static class CrsSpellings
{
    private static readonly Dictionary<string, int?> EpsgCodes = new(StringComparer.Ordinal)
    {
        ["4326"] = 4326,
        ["EPSG:4326"] = 4326,
        ["epsg:4326"] = 4326,
        ["urn:ogc:def:crs:EPSG::4326"] = 4326,
        ["urn:ogc:def:crs:EPSG:9.9.1:4326"] = 4326,
        ["urn:x-ogc:def:crs:EPSG:4326"] = 4326,
        ["http://www.opengis.net/def/crs/EPSG/0/4326"] = 4326,
        ["https://www.opengis.net/def/crs/EPSG/0/4326"] = 4326,
        ["http://www.opengis.net/gml/srs/epsg.xml#4326"] = 4326,
        ["CRS84"] = 4326,
        ["OGC:CRS84"] = 4326,
        ["urn:ogc:def:crs:OGC:1.3:CRS84"] = 4326,
        ["http://www.opengis.net/def/crs/OGC/1.3/CRS84"] = 4326,
        ["3857"] = 3857,
        ["EPSG:3857"] = 3857,
        ["urn:ogc:def:crs:EPSG::3857"] = 3857,
        ["http://www.opengis.net/def/crs/EPSG/0/3857"] = 3857,
        ["102100"] = 3857,
        ["EPSG:102100"] = 3857,
        ["EPSG:abc"] = null,
        ["EPSG:0"] = null,
        ["EPSG:-4326"] = null,
        ["not-a-crs"] = null,
        ["http://www.opengis.net/def/crs/EPSG/0/unknown"] = null,
    };

    public static string[] UnknownNames { get; } = [.. EpsgCodes.Where(item => item.Value is null).Select(item => item.Key)];

    public static TheoryData<string, string> ForEach(params string[] methods)
    {
        var cases = new TheoryData<string, string>();
        foreach (var method in methods)
        {
            foreach (var spelling in EpsgCodes.Keys)
            {
                cases.Add(method, spelling);
            }
        }

        return cases;
    }

    public static Task AssertResolvesAsync(string spelling, IReadOnlyCollection<string> misread, Func<string, Task<string?>> send)
    {
        return misread.Contains(spelling)
            ? ExpectedFailure.WaitingOnAsync("#774", $"'{spelling}' became ", AssertAsync)
            : AssertAsync();

        async Task AssertAsync()
        {
            var expected = Describe(EpsgCodes[spelling]);
            var actual = await DescribeOutcomeAsync(spelling, send);
            Assert.True(expected == actual, $"'{spelling}' became {actual} instead of {expected}.");
        }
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
        })) { BaseAddress = new Uri("http://localhost:5000") };

        try
        {
            await call(http);
        }
        catch (Exception) when (requests > 0)
        {
        }

        return sent;
    }

    public static async Task<string?> RequireLongitudeFirstAsync(Task<string?> sentCrs)
    {
        var sent = await sentCrs;
        var ordersLatitudeFirst = sent is not null && EpsgCodes.GetValueOrDefault(sent) == 4326 &&
            (sent.Contains(":def:crs:EPSG:", StringComparison.Ordinal) || sent.Contains("/def/crs/EPSG/", StringComparison.Ordinal));
        return ordersLatitudeFirst ? $"latitude-first {sent}" : sent;
    }

    private static async Task<string> DescribeOutcomeAsync(string spelling, Func<string, Task<string?>> send)
    {
        try
        {
            var sent = await send(spelling);
            return sent is null
                ? "no CRS"
                : EpsgCodes.TryGetValue(sent, out var code) && code is not null ? Describe(code) : $"the text '{sent}'";
        }
        catch (Exception refusal) when (refusal is ArgumentException or NotSupportedException or FormatException)
        {
            return Describe(null);
        }
    }

    private static string Describe(int? epsgCode) => epsgCode is null ? "refused" : $"EPSG:{epsgCode}";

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
