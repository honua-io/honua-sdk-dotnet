// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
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

    [Theory]
    [InlineData(StatusCodes.Status307TemporaryRedirect, 1)]
    [InlineData(StatusCodes.Status400BadRequest, 1)]
    [InlineData(StatusCodes.Status404NotFound, 1)]
    [InlineData(StatusCodes.Status405MethodNotAllowed, 1)]
    [InlineData(StatusCodes.Status408RequestTimeout, 2)]
    [InlineData(StatusCodes.Status429TooManyRequests, 2)]
    [InlineData(StatusCodes.Status500InternalServerError, 2)]
    [InlineData(StatusCodes.Status503ServiceUnavailable, 2)]
    [InlineData(StatusCodes.Status504GatewayTimeout, 2)]
    public async Task Read_AnsweredWithAnHttpError_IsClassedAndRetriedLikeTheSameRestFailure(int status, int expectedRequests)
    {
        foreach (var (transport, protocol) in new[]
        {
            (HonuaGrpcTransport.Native, HttpProtocols.Http2), (HonuaGrpcTransport.GrpcWeb, HttpProtocols.Http1),
        })
        {
            var requests = 0;
            await using var server = await StartServerAsync(
                context =>
                {
                    Interlocked.Increment(ref requests);
                    context.Response.StatusCode = status;
                },
                protocol);
            using var client = new HonuaGrpcClient(Options.Create(new HonuaGrpcClientOptions
            {
                BaseAddress = new Uri(server.Urls.Single()),
                Transport = transport,
                MaxRetryAttempts = 2,
            }));

            var failure = await Assert.ThrowsAsync<HonuaGrpcException>(
                () => client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 }));

            var rest = HonuaFailureReceiptFactory.FromHttpStatus(status);
            Assert.Equal((rest.Kind, rest.Code, rest.Retryable), (failure.FailureKind, failure.MachineCode, failure.Retryable));
            Assert.Equal(expectedRequests, requests);
        }
    }

    [Theory]
    [InlineData(StatusCodes.Status307TemporaryRedirect, false)]
    [InlineData(StatusCodes.Status400BadRequest, false)]
    [InlineData(StatusCodes.Status413PayloadTooLarge, false)]
    [InlineData(StatusCodes.Status429TooManyRequests, false)]
    [InlineData(StatusCodes.Status408RequestTimeout, true)]
    [InlineData(StatusCodes.Status500InternalServerError, true)]
    [InlineData(StatusCodes.Status504GatewayTimeout, true)]
    public async Task Write_AnsweredWithAnHttpError_ReportsACommitLikeTheSameRestFailure(int status, bool mayHaveCommitted)
    {
        var requests = 0;
        await using var server = await StartServerAsync(context =>
        {
            Interlocked.Increment(ref requests);
            context.Response.StatusCode = status;
        });
        using var client = new HonuaProcessGrpcClient(Options.Create(new HonuaGrpcClientOptions { BaseAddress = new Uri(server.Urls.Single()) }));
        using var restAnswer = new HttpResponseMessage((HttpStatusCode)status) { RequestMessage = new(HttpMethod.Post, server.Urls.Single()) };

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => client.CancelJobAsync("job-1"));

        Assert.Equal((mayHaveCommitted, 1), (failure.WriteMayHaveCommitted, requests));
        Assert.Equal(mayHaveCommitted, HonuaFailureReceiptFactory.FromHttpResponse(restAnswer, body: null).WriteMayHaveCommitted);
    }

    private static async Task<WebApplication> StartServerAsync(
        Action<HttpContext> answer, HttpProtocols protocol = HttpProtocols.Http2)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel =>
            kestrel.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = protocol));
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
