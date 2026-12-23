// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class GrpcBasePathTests
{
    private const string QueryFeatures = "/geospatial.v1.FeatureService/QueryFeatures";

    [Theory]
    [InlineData("https://honua.test", QueryFeatures)]
    [InlineData("https://honua.test/", QueryFeatures)]
    [InlineData("https://honua.test/gis", "/gis" + QueryFeatures)]
    [InlineData("https://honua.test/gis/", "/gis" + QueryFeatures)]
    [InlineData("http://honua.test/a/b", "/a/b" + QueryFeatures)]
    [InlineData("https://honua.test//other.test/gis", "//other.test/gis" + QueryFeatures)]
    public async Task QueryFeaturesAsync_KeepsTheBasePathOfTheAddress(string address, string expectedPath)
    {
        using var handler = new PathRecorder();
        using var client = new HonuaGrpcClient(Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri(address),
            EnableRetry = false,
            PrimaryHttpMessageHandlerFactory = () => handler,
        }));

        await Assert.ThrowsAsync<HonuaGrpcException>(
            () => client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 }));

        Assert.Equal([expectedPath], handler.Paths);
    }

    private sealed class PathRecorder : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            throw new HttpRequestException("The recorder has no server.");
        }
    }
}
