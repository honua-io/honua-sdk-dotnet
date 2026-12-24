// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Portal;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

public sealed class RestClientPipelineTests
{
    private const string Reason = "The parcels table is locked.";
    private const string NamedError = $$$"""{"error":{"code":"InternalError","message":"{{{Reason}}}"}}""";
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(20);

    public static TheoryData<string> Clients => RestClientTimeoutTests.ClientsWithARetryPipeline;

    public static TheoryData<string> GeoServicesClients => [.. RestClientCalls.GeoServices.Keys];

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task SignInThatHangs_EndsWithTheTimeLimitOfTheClient(string client)
    {
        var never = new TaskCompletionSource<string?>().Task;
        foreach (var settings in new RestClientSettings[]
        {
            new() { Timeout = TimeSpan.FromMilliseconds(200) },
            new() { TotalTimeout = TimeSpan.FromMilliseconds(200) },
        })
        {
            using var host = new RestClientHost(Answer(HttpStatusCode.OK), settings with { BearerTokenProvider = _ => never });

            var failure = await FailureOfSignedInReadAsync(client, host);

            Assert.Equal(("sign_in_failed", false), (failure.MachineCode, failure.WriteMayHaveCommitted));
            Assert.Contains("200 ms", failure.Message, StringComparison.Ordinal);
        }
    }

    // The portal client does not sign in again.
    public static TheoryData<string> ClientsThatSignInAgain =>
        [.. RestClientCalls.Reads.Keys.Where(client => client is not ("FormPackage" or "Portal"))];

    [Theory]
    [MemberData(nameof(ClientsThatSignInAgain))]
    public async Task RequestThatIsSentAgainAfterANewSignIn_GetsNoNewTimeLimit(string client)
    {
        var requests = 0;
        ServerReply reply = async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(++requests == 1 ? 1200 : Timeout.Infinite), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        };
        using var host = new RestClientHost(
            reply, new() { Timeout = TimeSpan.FromSeconds(2), BearerTokenProvider = _ => Task.FromResult<string?>("token") });
        var started = TimeProvider.System.GetTimestamp();

        var failure = await FailureOf(client, host);

        Assert.Equal((HonuaFailureKind.Timeout, 2), (failure.FailureKind, requests));
        Assert.InRange(TimeProvider.System.GetElapsedTime(started), TimeSpan.Zero, TimeSpan.FromSeconds(3));
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task ModuleThatIsRegisteredTwice_SendsNoMoreRequests(string client)
    {
        foreach (var (status, expected) in new[] { (HttpStatusCode.ServiceUnavailable, 3), (HttpStatusCode.Unauthorized, 2) })
        {
            var requests = new int[3];
            foreach (var registrations in new[] { 1, 2 })
            {
                using var host = new RestClientHost(
                    (request, cancellationToken) =>
                    {
                        requests[registrations]++;
                        return Answer(status, TimeSpan.Zero)(request, cancellationToken);
                    },
                    new() { EnableRetry = true, RegistrationCount = registrations, BearerTokenProvider = _ => Task.FromResult<string?>("token") });
                await FailureOf(client, host);
            }

            Assert.InRange(requests[1], 1, expected);
            Assert.Equal(requests[1], requests[2]);
        }
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task ServerThatAsksForALongerPauseThanTheTimeout_IsReportedAtOnce(string client)
    {
        var pause = TimeSpan.FromMinutes(2);
        using var host = new RestClientHost(Answer(HttpStatusCode.TooManyRequests, pause), new() { EnableRetry = true });

        var failure = await FailureOf(client, host);

        Assert.Equal((HonuaFailureKind.Throttled, pause), (failure.FailureKind, failure.RetryAfter));
    }

    [Theory]
    [MemberData(nameof(GeoServicesClients))]
    public async Task NamedErrorCodeWithASuccessStatus_KeepsTheReason(string client)
    {
        using var host = new RestClientHost(NamedErrorReply, new() { EnableRetry = true, BearerTokenProvider = _ => Task.FromResult<string?>("token") });

        Assert.Contains(Reason, (await FailureOf(client, host)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NamedErrorCodeOfAnEdit_SaysThatItMayHaveBeenApplied()
    {
        using var host = new RestClientHost(NamedErrorReply, new() { EnableRetry = true, BearerTokenProvider = _ => Task.FromResult<string?>("token") });

        var failure = await Assert.ThrowsAnyAsync<HonuaException>(() => RestClientCalls.Writes["FeatureServer"](host));

        Assert.True(failure.WriteMayHaveCommitted);
        Assert.Contains(Reason, failure.Message, StringComparison.Ordinal);
    }

    private static Task<HttpResponseMessage> NamedErrorReply(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(NamedError, Encoding.UTF8, "application/json") });

    private static ServerReply Answer(HttpStatusCode status, TimeSpan? retryAfter = null) => (_, _) =>
    {
        var response = new HttpResponseMessage(status);
        response.Headers.RetryAfter = retryAfter is { } pause ? new RetryConditionHeaderValue(pause) : null;
        return Task.FromResult(response);
    };

    // The portal information is read without a sign-in.
    private static Task<HonuaException> FailureOfSignedInReadAsync(string client, RestClientHost host)
        => client == "Portal"
            ? Assert.ThrowsAnyAsync<HonuaException>(() => host.Client<HonuaPortalClient>().SearchAsync(new() { Query = "parks" }).WaitAsync(TestLimit))
            : FailureOf(client, host);

    private static Task<HonuaException> FailureOf(string client, RestClientHost host)
        => Assert.ThrowsAnyAsync<HonuaException>(() => RestClientCalls.Reads[client](host).WaitAsync(TestLimit));
}
