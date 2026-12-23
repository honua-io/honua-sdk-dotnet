// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class GrpcRedirectTests
{
    [Theory]
    [InlineData(StatusCodes.Status302Found)]
    [InlineData(StatusCodes.Status307TemporaryRedirect)]
    [InlineData(StatusCodes.Status308PermanentRedirect)]
    public async Task NativeRead_ServerRedirects_ThrowsWithoutAskingAnyServerAgain(int status)
    {
        var requestsElsewhere = 0;
        var requests = 0;
        await using var elsewhere = await StartServerAsync(context =>
        {
            Interlocked.Increment(ref requestsElsewhere);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        });
        await using var server = await StartServerAsync(context =>
        {
            Interlocked.Increment(ref requests);
            context.Response.StatusCode = status;
            context.Response.Headers.Location = $"{elsewhere.Urls.Single()}{context.Request.Path}";
        });
        using var client = new HonuaGrpcClient(Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri(server.Urls.Single()),
            ApiKey = "test-key",
        }));

        await Assert.ThrowsAsync<HonuaGrpcException>(
            () => client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 }));

        Assert.Equal((1, 0), (requests, requestsElsewhere));
    }

    private static async Task<WebApplication> StartServerAsync(Action<HttpContext> answer)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel =>
            kestrel.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http2));
        var app = builder.Build();
        app.Run(context =>
        {
            answer(context);
            return Task.CompletedTask;
        });
        await app.StartAsync();
        return app;
    }
}
