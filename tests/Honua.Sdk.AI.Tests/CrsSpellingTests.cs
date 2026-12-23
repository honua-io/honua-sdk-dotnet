// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Testing;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class CrsSpellingTests
{
    private static readonly Dictionary<string, CrsMisread[]> Misreads = new()
    {
        ["Agent query over GeoServices REST"] =
        [
            new("refused", "urn:x-ogc:def:crs:EPSG:4326", "http://www.opengis.net/gml/srs/epsg.xml#4326"),
        ],
        ["Agent query over the native source"] = CrsSpellings.UnknownNamesSentAsText,
    };

    public static TheoryData<string, string> MethodsAndSpellings() => CrsSpellings.ForEach(
        "Agent query over GeoServices REST",
        "Agent query over the native source");

    [Theory]
    [MemberData(nameof(MethodsAndSpellings))]
    public Task EverySpelling_MeansTheSameCrsOrIsRefused(string method, string spelling)
        => CrsSpellings.AssertResolvesAsync(
            spelling, Misreads.GetValueOrDefault(method, []), crs => SendAsync(method, crs));

    private static Task<string?> SendAsync(string method, string crs) => method switch
    {
        "Agent query over GeoServices REST" => SentToFeatureServerAsync(crs),
        "Agent query over the native source" => SentToSourceAsync(crs),
        _ => throw new InvalidOperationException($"No request is defined for {method}."),
    };

    private static async Task<string?> SentToFeatureServerAsync(string crs)
    {
        FeatureServerQueryParams? sent = null;
        var client = new Mock<IHonuaFeatureServerClient>();
        client.Setup(c => c.QueryAsync("parcels", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .Callback<string, int, FeatureServerQueryParams, CancellationToken>((_, _, query, _) => sent = query)
            .ReturnsAsync(new FeatureServerQueryResponse());

        await QueryAsync(new HonuaAgentClients { FeatureServerClient = client.Object }, crs);
        return sent?.OutSR?.ToString();
    }

    private static async Task<string?> SentToSourceAsync(string crs)
    {
        SourceQuery? sent = null;
        var source = new Mock<IHonuaSource>();
        source.Setup(s => s.QueryAsync(It.IsAny<SourceQuery>(), It.IsAny<CancellationToken>()))
            .Callback<SourceQuery, CancellationToken>((query, _) => sent = query)
            .ReturnsAsync(new FeatureQueryResult());
        var factory = new Mock<IHonuaSourceFactory>();
        factory.Setup(f => f.Layer("parcels", 0, null)).Returns(source.Object);

        await QueryAsync(new HonuaAgentClients { SourceFactory = factory.Object }, crs);
        return sent?.OutputCrs;
    }

    private static async Task QueryAsync(HonuaAgentClients clients, string crs)
    {
        var toolkit = new HonuaAgentToolkit(clients with { TargetOrigin = new Uri("https://gis.example.com") });
        var result = await toolkit.InvokeAsync("honua_query_features", new Dictionary<string, JsonElement>
        {
            ["service_id"] = JsonSerializer.SerializeToElement("parcels"),
            ["layer_id"] = JsonSerializer.SerializeToElement(0),
            ["output_crs"] = JsonSerializer.SerializeToElement(crs),
        });
        if (!result.Ok)
        {
            throw new ArgumentException(result.Error!.Message);
        }
    }
}
