// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.SensorThings;
using Honua.Sdk.OgcFeatures.SensorThings.Models;

namespace Honua.Sdk.OgcFeatures.Tests.SensorThings;

public sealed class HonuaSensorThingsClientTests
{
    [Fact]
    public async Task CoreEntityEndpoints_ParseExactServerShapes()
    {
        var seenPaths = new List<string>();
        using var handler = new StubHandler(req =>
        {
            seenPaths.Add(req.RequestUri!.PathAndQuery);
            return req.RequestUri.AbsolutePath switch
            {
                "/sta/v1.1" => Json("""{"value":[{"name":"Things","url":"https://example.test/sta/v1.1/Things"}],"serverSettings":{"conformance":["http://www.opengis.net/spec/iot_sensing/1.1/req/datamodel"]}}"""),
                "/sta/v1.1/Things" => Json("""{"@iot.count":1,"value":[{"@iot.id":7,"@iot.selfLink":"https://example.test/sta/v1.1/Things(7)","name":"Station 7","description":"Roof sensor","Datastreams@iot.navigationLink":"https://example.test/sta/v1.1/Things(7)/Datastreams"}]}"""),
                "/sta/v1.1/Things(7)" => Json("""{"@iot.id":7,"@iot.selfLink":"https://example.test/sta/v1.1/Things(7)","name":"Station 7","description":"Roof sensor","properties":{"elevation_m":42,"active":true}}"""),
                "/sta/v1.1/Sensors(2)" => Json("""{"@iot.id":2,"@iot.selfLink":"https://example.test/sta/v1.1/Sensors(2)","name":"TMP36","description":"Temp","encodingType":"application/json","metadata":{"model":"TMP36","accuracy_c":1}}"""),
                "/sta/v1.1/ObservedProperties(3)" => Json("""{"@iot.id":3,"@iot.selfLink":"https://example.test/sta/v1.1/ObservedProperties(3)","name":"Temperature","definition":"http://example.test/temp","description":"Air temp"}"""),
                "/sta/v1.1/Datastreams(5)" => Json("""{"@iot.id":5,"@iot.selfLink":"https://example.test/sta/v1.1/Datastreams(5)","name":"DS-5","description":"Hourly","observationType":"http://example.test/om","unitOfMeasurement":{"name":"Celsius","symbol":"C","definition":"http://example.test/c"}}"""),
                "/sta/v1.1/Datastreams(5)/Observations" => Json("""{"value":[{"@iot.id":99,"@iot.selfLink":"https://example.test/sta/v1.1/Observations(99)","phenomenonTime":"2026-01-01T00:00:00Z","result":21.5}]}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaSensorThingsClient(http);

        var root = await client.GetServiceDocumentAsync();
        var things = await client.GetThingsAsync(new StaQueryOptions { Count = true, Top = 10, Skip = 0, OrderBy = "name asc" });
        var thing = await client.GetThingAsync(7);
        var sensor = await client.GetSensorAsync(2);
        var prop = await client.GetObservedPropertyAsync(3);
        var ds = await client.GetDatastreamAsync(5);
        var obs = await client.GetDatastreamObservationsAsync(5, new StaQueryOptions { Filter = "result gt 20" });

        Assert.Equal("Things", Assert.Single(root.Value).Name);
        Assert.Equal(1, things.Count);
        Assert.Equal(7, thing.IotId);
        Assert.Equal(42, thing.Properties?.GetProperty("elevation_m").GetInt32());
        Assert.True(thing.Properties?.GetProperty("active").GetBoolean());
        Assert.Equal("TMP36", sensor.Name);
        Assert.Equal("TMP36", sensor.Metadata.GetProperty("model").GetString());
        Assert.Equal("Temperature", prop.Name);
        Assert.Equal("C", ds.UnitOfMeasurement?.Symbol);
        Assert.Equal(21.5, Assert.Single(obs.Value).Result.GetDouble());
        Assert.Contains("$top=10", seenPaths[1], StringComparison.Ordinal);
        Assert.Contains("$skip=0", seenPaths[1], StringComparison.Ordinal);
        Assert.Contains("$count=true", seenPaths[1], StringComparison.Ordinal);
        Assert.Contains("/sta/v1.1/Datastreams(5)/Observations?$filter=result%20gt%2020", seenPaths[6], StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidIdsAndPaging_AreRejectedBeforeSending()
    {
        var calls = 0;
        using var handler = new StubHandler(_ => { calls++; return new HttpResponseMessage(HttpStatusCode.OK); });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaSensorThingsClient(http);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetThingAsync(0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetDatastreamObservationsAsync(-1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetThingsAsync(new StaQueryOptions { Top = -5 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetObservationsAsync(new StaQueryOptions { Skip = -1 }));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task OversizedResponse_ThrowsHonuaHttpException()
    {
        using var handler = new StubHandler(_ => Json("{\"value\":[],\"pad\":\"" + new string('x', 200) + "\"}"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaSensorThingsClient(http, new HonuaSensorThingsClientOptions { MaxResponseBytes = 32 });

        await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetThingsAsync());
    }

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
