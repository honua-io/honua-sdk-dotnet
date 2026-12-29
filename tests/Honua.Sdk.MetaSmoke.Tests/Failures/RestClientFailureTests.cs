// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

public sealed class RestClientFailureTests
{
    private const string Problem = """{"type":"about:blank","title":"Forbidden","status":500,"detail":"Layer parcels is private."}""";

    public static TheoryData<string> Reads => [.. RestClientCalls.Reads.Keys];

    public static TheoryData<string> Documents =>
        [.. RestClientCalls.Json.Keys, .. RestClientCalls.GeoServices.Keys, .. RestClientCalls.Ows.Keys];

    public static TheoryData<string> JsonDocuments => [.. RestClientCalls.Json.Keys, .. RestClientCalls.GeoServices.Keys];

    public static TheoryData<string> GeoServices => [.. RestClientCalls.GeoServices.Keys.Except(["ReplicaSync"])];

    public static TheoryData<string> Ows => [.. RestClientCalls.Ows.Keys];

    public static TheoryData<string> Writes => [.. RestClientCalls.Writes.Keys];

    public static TheoryData<string> PostReads => [.. RestClientCalls.PostReads.Keys];

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task Refusal_ReportsTheStatusSent(string client)
    {
        var failure = await FailureOf(client, Reply(HttpStatusCode.Forbidden, Problem, "application/problem+json"));

        Assert.Equal(HttpStatusCode.Forbidden, failure.StatusCode);
        Assert.Equal(HonuaFailureKind.Authorization, failure.FailureKind);
        Assert.Equal(Problem, failure.ResponseBody);
        Assert.False(failure.FailureReceipt.WriteMayHaveCommitted);
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task Refusal_CarriesTheServersExplanation(string client)
    {
        var failure = await FailureOf(client, Reply(HttpStatusCode.Forbidden, Problem, "application/problem+json"));

        Assert.Contains("Layer parcels is private.", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task ThrottledRequest_CarriesTheReasonAndTheRetryDelay(string client)
    {
        var failure = await FailureOf(client, async (request, token) =>
        {
            var response = await Reply(HttpStatusCode.TooManyRequests, Problem, "application/problem+json")(request, token);
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(15));
            return response;
        });

        Assert.Contains("Layer parcels is private.", failure.Message, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromSeconds(15), failure.RetryAfter);
        Assert.True(failure.Retryable);
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task RetryDelayThatNoTimerHolds_IsReportedWithoutWaiting(string client)
    {
        var failure = await FailureOf(client, new RestClientSettings { EnableRetry = true }, async (request, token) =>
        {
            var response = await Reply(HttpStatusCode.ServiceUnavailable, Problem, "application/problem+json")(request, token);
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(int.MaxValue));
            return response;
        });

        Assert.Equal(TimeSpan.FromSeconds(int.MaxValue), failure.RetryAfter);
    }

    [Theory]
    [MemberData(nameof(GeoServices))]
    public async Task RetryDelayThatNoTimeSpanHolds_IsReportedAsTheLongestOne(string client)
    {
        const string body = """{"error":{"code":503,"message":"Busy.","retryable":true,"retryAfterSeconds":1e300}}""";

        var failure = await FailureOf(client, new RestClientSettings { EnableRetry = true }, Reply(HttpStatusCode.OK, body, "application/json"));

        Assert.Equal(TimeSpan.MaxValue, failure.RetryAfter);
    }

    [Theory]
    [MemberData(nameof(GeoServices))]
    public async Task ErrorEnvelope_KeepsEveryDetailThatExplainsTheFailure(string client)
    {
        const string body = """
            {"error":{"code":400,"message":"Unable to complete operation.","details":["CorrelationId: 0HN","Timestamp: 2026-05-01T00:00:00Z","'OWNR' is not a field.","Fields: OWNER, AREA."]}}
            """;

        foreach (var status in new[] { HttpStatusCode.OK, HttpStatusCode.BadRequest })
        {
            var failure = await FailureOf(client, Reply(status, body, "application/json"));

            Assert.Contains("Unable to complete operation. 'OWNR' is not a field. Fields: OWNER, AREA.", failure.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("0HN", failure.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("Timestamp", failure.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(GeoServices))]
    public async Task ErrorSentAsPlainText_IsTheMessage(string client)
    {
        foreach (var status in new[] { HttpStatusCode.OK, HttpStatusCode.BadRequest })
        {
            var failure = await FailureOf(client, Reply(status, """{"error":"The service is stopped"}""", "application/json"));

            Assert.Contains("The service is stopped", failure.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task ProxyErrorPage_ReportsTheStatusSent(string client)
    {
        var failure = await FailureOf(client, Reply(HttpStatusCode.BadGateway, "<html>Bad gateway</html>", "text/html"));

        Assert.Equal(HttpStatusCode.BadGateway, failure.StatusCode);
        Assert.Equal(HonuaFailureKind.Unavailable, failure.FailureKind);
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task UnreachableServer_IsATransportFailureWithoutAStatus(string client)
    {
        var refused = new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused");

        var failure = await FailureOf(client, (_, _) => throw refused);

        Assert.Null(failure.StatusCode);
        Assert.Equal(HonuaFailureKind.Transport, failure.FailureKind);
        Assert.True(failure.Retryable);
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task TruncatedDocument_IsAnInvalidResponseWithoutAStatus(string client)
    {
        var isXml = RestClientCalls.Ows.ContainsKey(client);
        var failure = await FailureOf(
            client,
            isXml ? Reply(HttpStatusCode.OK, "<Capabilities", "application/xml") : Reply(HttpStatusCode.OK, "{\"id\":", "application/json"));

        AssertInvalidResponse(failure);
    }

    [Theory]
    [MemberData(nameof(JsonDocuments))]
    public async Task NullDocument_IsAnInvalidResponseWithoutAStatus(string client)
    {
        var failure = await FailureOf(client, Reply(HttpStatusCode.OK, "null", "application/json"));

        AssertInvalidResponse(failure);
    }

    [Theory]
    [MemberData(nameof(GeoServices))]
    public async Task ErrorEnvelopeWithSuccessStatus_KeepsTheStatusAndTheEnvelopesCode(string client)
    {
        const string body = """{"error":{"code":404,"message":"Item not found","details":["parcels does not exist"]}}""";

        var failure = await FailureOf(client, Reply(HttpStatusCode.OK, body, "application/json"));

        Assert.Equal("404", failure.FailureReceipt.ProtocolCode);
        Assert.Equal(HttpStatusCode.OK, failure.StatusCode);
        Assert.Equal(HonuaFailureKind.NotFound, failure.FailureKind);
        Assert.Contains("Item not found", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Ows))]
    public async Task ExceptionReportWithSuccessStatus_KeepsItsCodeAndLocator(string client)
    {
        const string body = """
            <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="2.0.0">
              <ows:Exception exceptionCode="InvalidParameterValue" locator="service">
                <ows:ExceptionText>Unknown service</ows:ExceptionText>
              </ows:Exception>
            </ows:ExceptionReport>
            """;

        var failure = Assert.IsType<HonuaOwsException>(await FailureOf(client, Reply(HttpStatusCode.OK, body, "application/xml")));

        Assert.Equal(HttpStatusCode.OK, failure.StatusCode);
        Assert.Equal(HonuaFailureKind.Validation, failure.FailureKind);
        Assert.Equal("InvalidParameterValue", failure.ExceptionCode);
        Assert.Equal("service", failure.Locator);
        Assert.Contains("Unknown service", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task WriteCutOffAfterSending_MayHaveCommitted(string client)
    {
        var cutOff = new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely.");

        var failure = await FailureOf(RestClientCalls.Writes[client], (_, _) => throw cutOff);

        Assert.Equal(HonuaFailureKind.Transport, failure.FailureKind);
        Assert.True(failure.FailureReceipt.WriteMayHaveCommitted);
    }

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task WriteAnsweredWithAnUnreadableSuccess_MayHaveCommitted(string client)
    {
        var failure = await FailureOf(RestClientCalls.Writes[client], Reply(HttpStatusCode.OK, "{\"id\":", "application/json"));

        AssertInvalidResponse(failure);
        Assert.True(failure.FailureReceipt.WriteMayHaveCommitted);
    }

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task WriteThatNeverReachedTheServerOrWasRefused_DidNotCommit(string client)
    {
        var refused = new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused");

        var unreachable = await FailureOf(RestClientCalls.Writes[client], (_, _) => throw refused);
        var rejected = await FailureOf(RestClientCalls.Writes[client], Reply(HttpStatusCode.BadRequest, Problem, "application/problem+json"));

        Assert.False(unreachable.FailureReceipt.WriteMayHaveCommitted);
        Assert.False(rejected.FailureReceipt.WriteMayHaveCommitted);
    }

    [Theory]
    [MemberData(nameof(PostReads))]
    public async Task PostThatOnlyReads_NeverReportsACommit(string call)
    {
        var cutOff = new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely.");
        ServerReply[] replies =
        [
            (_, _) => throw new OperationCanceledException("The request timed out."),
            (_, _) => throw cutOff,
            Reply(HttpStatusCode.InternalServerError, Problem, "application/problem+json"),
            Reply(HttpStatusCode.OK, "{\"id\":", "application/json"),
        ];

        foreach (var reply in replies)
        {
            var failure = await FailureOf(RestClientCalls.PostReads[call], reply);

            Assert.False(failure.FailureReceipt.WriteMayHaveCommitted, failure.Message);
        }
    }

    private static void AssertInvalidResponse(HonuaHttpException failure)
    {
        Assert.Null(failure.StatusCode);
        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        Assert.False(failure.Retryable);
    }

    private static ServerReply Reply(HttpStatusCode status, string body, string mediaType) => (_, _) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) });

    private static Task<HonuaHttpException> FailureOf(string client, ServerReply reply) =>
        FailureOf(RestClientCalls.Reads[client], reply);

    private static Task<HonuaHttpException> FailureOf(string client, RestClientSettings settings, ServerReply reply) =>
        FailureOf(RestClientCalls.Reads[client], reply, settings);

    private static async Task<HonuaHttpException> FailureOf(Func<RestClientHost, Task> call, ServerReply reply, RestClientSettings? settings = null)
    {
        using var host = new RestClientHost(reply, settings);
        return await Assert.ThrowsAnyAsync<HonuaHttpException>(() => call(host));
    }
}
