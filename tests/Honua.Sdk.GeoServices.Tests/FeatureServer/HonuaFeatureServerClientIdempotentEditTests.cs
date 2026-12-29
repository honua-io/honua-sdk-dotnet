// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class HonuaFeatureServerClientIdempotentEditTests
{
    private const string Receipt = """{"addResults":[{"objectId":42,"success":true}],"updateResults":[],"deleteResults":[]}""";

    [Fact]
    public async Task ApplyIdempotentEditsAsync_ReplyIsLost_SendsTheSameKeyAgain()
    {
        var keys = new List<string>();
        await using var services = ServicesAnswering(request =>
        {
            keys.Add(Assert.Single(request.Headers.GetValues("Idempotency-Key")));
            return keys.Count == 1
                ? throw new HttpRequestException(HttpRequestError.ResponseEnded, "The reply was lost.")
                : TestHelpers.CreateRawJsonResponse(Receipt);
        });

        var response = await KeyedClient(services).ApplyIdempotentEditsAsync(Add(), "edit-1");

        Assert.True(response.Succeeded);
        Assert.Equal(["edit-1", "edit-1"], keys);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(HttpStatusCode.Conflict, true)]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    public async Task ApplyIdempotentEditsAsync_SignInFailsOnTheSecondAttempt_SaysWhetherTheFirstMayHaveCommitted(
        HttpStatusCode? firstAnswer, bool mayHaveCommitted)
    {
        var (requests, tokens) = (0, 0);
        await using var services = ServicesAnswering(
            _ => ++requests > 1
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : firstAnswer is { } status
                    ? new HttpResponseMessage(status)
                    : throw new HttpRequestException(HttpRequestError.ResponseEnded, "The reply was lost."),
            options => options.BearerTokenProvider = _ => ++tokens == 1
                ? Task.FromResult<string?>("token-1")
                : throw new HttpRequestException("The identity provider is down."));

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => KeyedClient(services).ApplyIdempotentEditsAsync(Add(), "edit-1"));

        Assert.Equal(("sign_in_failed", mayHaveCommitted), (failure.MachineCode, failure.WriteMayHaveCommitted));
        Assert.Equal(2, requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task ApplyIdempotentEditsAsync_TokenServerFailsAfterALostReply_StillMayHaveCommitted(HttpStatusCode? tokenServerAnswer)
    {
        var (requests, signIns) = (0, 0);
        using var tokenHttp = new HttpClient(new MockHttpHandler(_ => ++signIns == 1
            ? Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"access_token":"token-1","token_type":"Bearer","expires_in":3600}"""))
            : tokenServerAnswer is { } status
                ? Task.FromResult(new HttpResponseMessage(status))
                : throw new HttpRequestException(HttpRequestError.ConnectionError, "The identity provider is down.")));
        var provider = new HonuaOAuthClientCredentialsTokenProvider(
            tokenHttp, new() { TokenEndpoint = new Uri("https://auth.example.test/oauth/token"), ClientId = "client-1" });
        await using var services = ServicesAnswering(
            _ => ++requests > 1
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : throw new HttpRequestException(HttpRequestError.ResponseEnded, "The reply was lost."),
            options => options.AccessTokenProvider = provider);

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => KeyedClient(services).ApplyIdempotentEditsAsync(Add(), "edit-1"));

        Assert.True(failure.WriteMayHaveCommitted);
        Assert.Equal((2, 2), (requests, signIns));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(null)]
    public async Task ApplyIdempotentEditsAsync_SecondAttemptFailsAfterALostReply_StillMayHaveCommitted(HttpStatusCode? secondAnswer)
    {
        var requests = 0;
        await using var services = ServicesAnswering(_ =>
        {
            if (++requests == 1)
            {
                throw new HttpRequestException(HttpRequestError.ResponseEnded, "The reply was lost.");
            }

            var refusal = TestHelpers.CreateRawJsonResponse("""{"error":{"code":400,"message":"Bad request"}}""");
            refusal.StatusCode = secondAnswer
                ?? throw new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused");
            return refusal;
        });

        var failure = await Assert.ThrowsAnyAsync<HonuaException>(() => KeyedClient(services).ApplyIdempotentEditsAsync(Add(), "edit-1"));

        Assert.True(failure.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task ApplyEditsAsync_ReplyIsLost_SendsNoKeyAndDoesNotSendAgain()
    {
        var requests = 0;
        await using var services = ServicesAnswering(request =>
        {
            requests++;
            Assert.False(request.Headers.Contains("Idempotency-Key"));
            throw new HttpRequestException(HttpRequestError.ResponseEnded, "The reply was lost.");
        });

        await Assert.ThrowsAnyAsync<Exception>(
            () => services.GetRequiredService<HonuaFeatureServerClient>().ApplyEditsAsync(Add()));

        Assert.Equal(1, requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.OK)]
    public async Task ApplyIdempotentEditsAsync_FirstRequestIsStillRunning_WaitsForItsReceipt(HttpStatusCode status)
    {
        var requests = 0;
        await using var services = ServicesAnswering(_ =>
        {
            requests++;
            if (requests > 1)
            {
                return TestHelpers.CreateRawJsonResponse(Receipt);
            }

            var stillRunning = TestHelpers.CreateRawJsonResponse("""{"error":{"code":409,"message":"Conflict"}}""");
            stillRunning.StatusCode = status;
            return stillRunning;
        });

        var response = await KeyedClient(services).ApplyIdempotentEditsAsync(Add(), "edit-1");

        Assert.Equal(42, Assert.Single(response.AddResults).ObjectId);
        Assert.Equal(2, requests);
    }

    [Fact]
    public async Task ApplyIdempotentEditsAsync_ConflictThatMustNotBeRetried_IsReportedAtOnce()
    {
        var requests = 0;
        await using var services = ServicesAnswering(_ =>
        {
            requests++;
            return TestHelpers.CreateRawJsonResponse("""{"error":{"code":409,"message":"Conflict","retryable":false}}""");
        });

        await Assert.ThrowsAnyAsync<Exception>(() => KeyedClient(services).ApplyIdempotentEditsAsync(Add(), "edit-1"));

        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task ApplyIdempotentEditsAsync_BlankKey_ThrowsBeforeSending()
    {
        await using var services = ServicesAnswering(_ => throw new InvalidOperationException("Unexpected HTTP request."));

        await Assert.ThrowsAsync<ArgumentException>(() => KeyedClient(services).ApplyIdempotentEditsAsync(Add(), " "));
    }

    private static FeatureEditRequest Add() => new()
    {
        Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
        Adds = [new FeatureEditFeature()],
    };

    private static IHonuaIdempotentFeatureEditClient KeyedClient(ServiceProvider services)
        => Assert.IsAssignableFrom<IHonuaIdempotentFeatureEditClient>(services.GetRequiredService<HonuaFeatureServerClient>());

    private static ServiceProvider ServicesAnswering(
        Func<HttpRequestMessage, HttpResponseMessage> respond, Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddHonuaFeatureServer(options =>
        {
            options.BaseAddress = new Uri("https://honua.example/");
            options.EnableRetry = true;
            options.PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(request => Task.FromResult(respond(request)));
            configure?.Invoke(options);
        });
        return services.BuildServiceProvider();
    }
}
