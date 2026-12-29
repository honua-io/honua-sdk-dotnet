// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Edr;
using Honua.Sdk.OgcFeatures.SensorThings;
using Honua.Sdk.OgcFeatures.SensorThings.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.OgcFeatures.Tests.SensorThings;

public sealed class HonuaSensorThingsPagingAndIngestTests
{
    [Fact]
    public async Task EnumerateThingsAsync_FollowsSameOriginNextLinks()
    {
        var seen = new List<string>();
        using var handler = new StubHandler((req, _) =>
        {
            seen.Add(req.RequestUri!.PathAndQuery);
            return Task.FromResult(req.RequestUri.PathAndQuery switch
            {
                "/sta/v1.1/Things?$top=1" => Json(200, """{"value":[{"@iot.id":1,"@iot.selfLink":"https://example.test/sta/v1.1/Things(1)","name":"A","description":"First"}],"@iot.nextLink":"https://example.test/sta/v1.1/Things?$top=1&$skip=1"}"""),
                "/sta/v1.1/Things?$top=1&$skip=1" => Json(200, """{"value":[{"@iot.id":2,"@iot.selfLink":"https://example.test/sta/v1.1/Things(2)","name":"B","description":"Second"}]}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaSensorThingsClient(http);

        var items = new List<StaThing>();
        await foreach (var item in client.EnumerateThingsAsync(new StaQueryOptions { Top = 1 }))
        {
            items.Add(item);
        }

        Assert.Equal([1L, 2L], items.Select(static x => x.IotId).ToArray());
        Assert.Equal(["/sta/v1.1/Things?$top=1", "/sta/v1.1/Things?$top=1&$skip=1"], seen);
    }

    [Fact]
    public async Task EnumerateObservationsAsync_RejectsCrossOriginAndRepeatedNextLinks()
    {
        var nextLink = "https://evil.example/sta/v1.1/Observations?$skip=1";
        using var handler = new StubHandler((_, _) =>
            Task.FromResult(Json(200, $$"""{"value":[{"@iot.id":1,"@iot.selfLink":"https://example.test/sta/v1.1/Observations(1)","phenomenonTime":"2026-01-01T00:00:00Z","result":1}],"@iot.nextLink":"{{nextLink}}"}""")));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaSensorThingsClient(http);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in client.EnumerateObservationsAsync())
            {
                // Drain stream until the cross-origin guard throws.
            }
        });

        nextLink = "/sta/v1.1/Observations";
        await Assert.ThrowsAsync<HonuaHttpException>(async () =>
        {
            await foreach (var _ in client.EnumerateObservationsAsync())
            {
                // Drain stream until the repeated-link guard throws.
            }
        });

        nextLink = "//evil.example/sta/v1.1/Observations";
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in client.EnumerateObservationsAsync())
            {
                // Drain stream until the protocol-relative guard throws.
            }
        });
    }

    [Fact]
    public async Task IngestAndCreateDatastream_SendExactPayloadsAndParseCreatedResponses()
    {
        var captured = new List<(string Method, string Path, string Body)>();
        using var handler = new StubHandler(async (req, ct) =>
        {
            var body = req.Content is null ? string.Empty : await req.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            captured.Add((req.Method.Method, req.RequestUri!.PathAndQuery, body));
            return (req.RequestUri.AbsolutePath, body.Contains("\"value\"", StringComparison.Ordinal)) switch
            {
                ("/sta/v1.1/Observations", false) => Json(201, """{"@iot.id":10,"@iot.selfLink":"https://example.test/sta/v1.1/Observations(10)","phenomenonTime":"2026-01-01T00:00:00Z","result":19.5}"""),
                ("/sta/v1.1/Observations", true) => Json(201, """{"@iot.count":2,"value":[11,12]}"""),
                ("/sta/v1.1/Datastreams(5)/Observations", false) => Json(201, """{"@iot.id":13,"@iot.selfLink":"https://example.test/sta/v1.1/Observations(13)","phenomenonTime":"2026-01-01T00:00:00Z","result":20.0}"""),
                ("/sta/v1.1/Datastreams", false) => Json(201, """{"@iot.id":6,"@iot.selfLink":"https://example.test/sta/v1.1/Datastreams(6)","name":"Temp","description":"Air","observationType":"http://example.test/om","unitOfMeasurement":{"name":"Celsius","symbol":"C","definition":"http://example.test/c"}}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaSensorThingsClient(http);
        using var val = JsonDocument.Parse("19.5");

        var single = await client.CreateObservationAsync(new StaObservationCreate
        {
            Result = val.RootElement.Clone(),
            Datastream = new StaEntityReference { IotId = 5 },
        });
        var bulk = await client.CreateObservationsBulkAsync(new StaObservationBulkCreate
        {
            Value =
            [
                new StaObservationCreate { Result = val.RootElement.Clone(), Datastream = new StaEntityReference { IotId = 5 } },
                new StaObservationCreate { Result = val.RootElement.Clone(), Datastream = new StaEntityReference { IotId = 5 } },
            ],
        });
        var dsObs = await client.CreateDatastreamObservationAsync(5, new StaObservationCreate { Result = val.RootElement.Clone() });
        var ds = await client.CreateDatastreamAsync(new StaDatastreamCreate
        {
            Name = "Temp",
            Description = "Air",
            UnitOfMeasurement = new StaUnitOfMeasurement { Name = "Celsius", Symbol = "C", Definition = "http://example.test/c" },
            Thing = new StaEntityReference { IotId = 1 },
            Sensor = new StaEntityReference { IotId = 2 },
            ObservedProperty = new StaEntityReference { IotId = 3 },
        });

        Assert.Equal(10, single.IotId);
        Assert.Equal(2, bulk.Count);
        Assert.Equal([11L, 12L], bulk.Value);
        Assert.Equal(13, dsObs.IotId);
        Assert.Equal(6, ds.IotId);
        Assert.Equal(4, captured.Count);
        Assert.Contains("\"@iot.id\":5", captured[0].Body, StringComparison.Ordinal);
        Assert.Equal("/sta/v1.1/Datastreams(5)/Observations", captured[2].Path);
        await Assert.ThrowsAsync<ArgumentException>(() => client.CreateObservationsBulkAsync(new StaObservationBulkCreate { Value = [] }));
    }

    [Fact]
    public void DiRegistration_ResolvesBothClientsAndValidatesOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaEdr(new Uri("https://example.test"));
        services.AddHonuaSensorThings(new Uri("https://example.test"));
        using var provider = services.BuildServiceProvider();

        Assert.IsType<HonuaEdrClient>(provider.GetRequiredService<IHonuaEdrClient>());
        Assert.IsType<HonuaSensorThingsClient>(provider.GetRequiredService<IHonuaSensorThingsClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaEdr(new Uri("https://example.test"), o => o.MaxResponseBytes = 0));
    }

    private static HttpResponseMessage Json(int statusCode, string body)
        => new((HttpStatusCode)statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => respond(request, cancellationToken);
    }
}
