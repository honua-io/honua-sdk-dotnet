// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Testing;

namespace Honua.Sdk.Processes.Tests;

public sealed class CrsSpellingTests
{
    private static readonly Dictionary<string, CrsMisread[]> Misreads = new()
    {
        ["HonuaCrsReference.FromCode"] =
        [
            new(
                "no CRS",
                "4326",
                "urn:ogc:def:crs:EPSG::4326",
                "urn:ogc:def:crs:EPSG:9.9.1:4326",
                "urn:x-ogc:def:crs:EPSG:4326",
                "http://www.opengis.net/def/crs/EPSG/0/4326",
                "https://www.opengis.net/def/crs/EPSG/0/4326",
                "http://www.opengis.net/gml/srs/epsg.xml#4326",
                "CRS84",
                "OGC:CRS84",
                "urn:ogc:def:crs:OGC:1.3:CRS84",
                "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
                "3857",
                "urn:ogc:def:crs:EPSG::3857",
                "http://www.opengis.net/def/crs/EPSG/0/3857",
                "102100",
                "not-a-crs",
                "http://www.opengis.net/def/crs/EPSG/0/unknown"),
        ],
    };

    public static TheoryData<string, string> MethodsAndSpellings() => CrsSpellings.ForEach(
        "HonuaCrsReference.FromCode");

    [Theory]
    [MemberData(nameof(MethodsAndSpellings))]
    public Task EverySpelling_MeansTheSameCrsOrIsRefused(string method, string spelling)
        => CrsSpellings.AssertResolvesAsync(
            spelling, Misreads.GetValueOrDefault(method, []), crs => SendAsync(method, crs));

    private static Task<string?> SendAsync(string method, string crs) => method switch
    {
        "HonuaCrsReference.FromCode" => Task.FromResult(HonuaCrsReference.FromCode(crs).Srid?.ToString()),
        _ => throw new InvalidOperationException($"No request is defined for {method}."),
    };
}
