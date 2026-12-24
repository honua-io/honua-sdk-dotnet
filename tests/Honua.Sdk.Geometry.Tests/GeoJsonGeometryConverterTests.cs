// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Geometry;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests;

public class GeoJsonGeometryConverterTests
{
    [Fact]
    public void ReadGeometry_ParsesPoint()
    {
        using var document = JsonDocument.Parse(
            """{"type":"Point","coordinates":[-157.8583,21.3069]}""");

        var geometry = GeoJsonGeometryConverter.ReadGeometry(document.RootElement);

        var point = Assert.IsType<Point>(geometry);
        Assert.Equal(-157.8583, point.X, precision: 4);
        Assert.Equal(21.3069, point.Y, precision: 4);
    }

    [Fact]
    public void ReadGeometry_CachesTheContextOfAGeometryFactory()
    {
        var cacheField = typeof(GeoJsonGeometryConverter).GetField(
            "JsonContextsByGeometryFactory",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(cacheField);
        var cache = Assert.IsType<ConditionalWeakTable<GeometryFactory, GeoJsonGeometryJsonContext>>(cacheField.GetValue(null));
        var factory = new GeometryFactory(new PrecisionModel(), 3857);

        Assert.False(cache.TryGetValue(factory, out _));

        var firstGeometry = GeoJsonGeometryConverter.ReadGeometry(
            """{"type":"Point","coordinates":[1,2]}""",
            factory);
        Assert.Equal(3857, firstGeometry.SRID);
        Assert.True(cache.TryGetValue(factory, out var firstContext));

        _ = GeoJsonGeometryConverter.ReadGeometry(
            """{"type":"Point","coordinates":[3,4]}""",
            factory);

        Assert.True(cache.TryGetValue(factory, out var secondContext));
        Assert.Same(firstContext, secondContext);
    }

    [Fact]
    public void ReadGeometry_FirstUseOfAFactoryByManyThreads_ReadsOnEveryThread()
    {
        const int factoryCount = 200;
        const int threadCount = 16;
        var factories = Enumerable.Range(0, factoryCount).Select(_ => new GeometryFactory(new PrecisionModel(), 3857)).ToArray();
        var failures = new ConcurrentQueue<Exception>();
        using var start = new Barrier(threadCount);
        var threads = Enumerable.Range(0, threadCount).Select(_ => new Thread(ReadWithEveryFactory)).ToArray();

        Array.ForEach(threads, thread => thread.Start());
        Array.ForEach(threads, thread => thread.Join());

        Assert.Empty(failures);

        void ReadWithEveryFactory()
        {
            foreach (var factory in factories)
            {
                start.SignalAndWait();
                try
                {
                    Assert.Equal(3857, GeoJsonGeometryConverter.ReadGeometry("""{"type":"Point","coordinates":[1,2]}""", factory).SRID);
                }
                catch (Exception failure)
                {
                    failures.Enqueue(failure);
                }
            }
        }
    }

    [Fact]
    public void WriteGeometry_WritesPolygon()
    {
        var factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
        var polygon = factory.CreatePolygon(
            [
                new Coordinate(-158, 21),
                new Coordinate(-157, 21),
                new Coordinate(-157, 22),
                new Coordinate(-158, 21),
            ]);

        var json = GeoJsonGeometryConverter.WriteGeometry(polygon);

        Assert.Equal("Polygon", json.GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.Array, json.GetProperty("coordinates").ValueKind);
    }
}
