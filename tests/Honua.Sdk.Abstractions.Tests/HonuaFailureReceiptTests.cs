// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class HonuaFailureReceiptTests
{
    [Fact]
    public async Task FromHttpResponse_ConsidersTransportStatusWhenProtocolCodeIsIndependent()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent("{\"error\":{\"code\":1000}}")
        };

        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(
            response,
            await response.Content.ReadAsStringAsync(),
            protocolCode: 1000);

        Assert.Equal(503, receipt.TransportStatus);
        Assert.Equal("1000", receipt.ProtocolCode);
        Assert.Equal(HonuaFailureKind.Unavailable, receipt.Kind);
        Assert.True(receipt.Retryable);
    }

    [Fact]
    public void FromHttpResponse_CodeThatIsNotAnHttpStatus_DoesNotTurnARefusalIntoAServerFailure()
    {
        const string body = """{"error":{"code":4001,"message":"Invalid field"}}""";
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Post, "https://gis.example.test/edits"),
        };

        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body, protocolCode: 4001);

        Assert.Equal("4001", receipt.ProtocolCode);
        Assert.Equal(HonuaFailureKind.Validation, receipt.Kind);
        Assert.False(receipt.WriteMayHaveCommitted);
    }

    [Theory]
    [InlineData("1e300")]
    [InlineData("922337203686")]
    public void RetryDelayThatNoTimeSpanHolds_IsTheLongestOne(string seconds)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        var http = HonuaFailureReceiptFactory.FromHttpResponse(response, $$"""{"title":"Busy","retryAfterSeconds":{{seconds}}}""");
        var grpc = HonuaFailureReceiptFactory.FromGrpc(14, new Dictionary<string, IReadOnlyList<string>> { ["retry-after"] = [seconds] }, null);

        Assert.Equal((TimeSpan.MaxValue, TimeSpan.MaxValue), (http.RetryAfter, grpc.RetryAfter));
    }

    [Theory]
    [InlineData(498, "Invalid Token")]
    [InlineData(499, "Token Required")]
    public void FromHttpResponse_ClassifiesGeoServicesTokenCodesAsAuthentication(int errorCode, string message)
    {
        var body = $$$"""{"error":{"code":{{{errorCode}}},"message":"{{{message}}}"}}""";
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body)
        };

        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body, protocolCode: errorCode);

        Assert.Equal(200, receipt.TransportStatus);
        Assert.Equal(errorCode.ToString(System.Globalization.CultureInfo.InvariantCulture), receipt.ProtocolCode);
        Assert.Equal(HonuaFailureKind.Authentication, receipt.Kind);
        Assert.Equal("authentication_required", receipt.Code);
        Assert.NotEqual(HonuaFailureKind.Authorization, receipt.Kind);
    }

    [Theory]
    [InlineData("Authorization")]
    [InlineData("Proxy-Authorization")]
    [InlineData("Cookie")]
    [InlineData("Set-Cookie")]
    [InlineData("X-Api-Key")]
    [InlineData("X-Honua-Token")]
    public void FromHttpResponse_RedactsEverySensitiveHeader(string header)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.Unauthorized);
        Assert.True(response.Headers.TryAddWithoutValidation(header, "secret"));
        response.Headers.TryAddWithoutValidation("X-Request-Id", "req-1");

        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body: null);

        Assert.DoesNotContain(header, receipt.ProtocolMetadata.Initial.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("X-Request-Id", receipt.ProtocolMetadata.Initial.Keys, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("authorization")]
    [InlineData("proxy-authorization")]
    [InlineData("cookie")]
    [InlineData("set-cookie")]
    [InlineData("x-api-key")]
    [InlineData("x-honua-token")]
    public void FromGrpc_RedactsEverySensitiveMetadataKey(string key)
    {
        var metadata = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            [key] = ["secret"],
            ["x-request-id"] = ["req-1"],
        };

        var receipt = HonuaFailureReceiptFactory.FromGrpc(16, metadata, metadata);

        Assert.DoesNotContain(key, receipt.ProtocolMetadata.Initial.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(key, receipt.ProtocolMetadata.Trailing.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("x-request-id", receipt.ProtocolMetadata.Trailing.Keys, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void FromHttpResponse_HonorsHonuaRetryableFalseHeaderOn503()
    {
        const string body = """{"code":"CAPABILITY_UNAVAILABLE","title":"Capability unavailable"}""";
        using var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent(body)
        };
        response.Headers.Add("Honua-Retryable", "false");

        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body);

        Assert.Equal(503, receipt.TransportStatus);
        Assert.Equal(HonuaFailureKind.Unavailable, receipt.Kind);
        Assert.False(receipt.Retryable);
    }

    [Fact]
    public void FromHttpStatus_ClassifiesPreconditionFailedAsNonRetryableConflict()
    {
        var receipt = HonuaFailureReceiptFactory.FromHttpStatus(412);

        Assert.Equal(HonuaFailureKind.Conflict, receipt.Kind);
        Assert.Equal("resource_conflict", receipt.Code);
        Assert.False(receipt.Retryable);
    }

    [Fact]
    public void FromGrpc_ClassifiesResourceExhaustedAsRetryableThrottled()
    {
        const int resourceExhausted = 8;

        var receipt = HonuaFailureReceiptFactory.FromGrpc(resourceExhausted, initialMetadata: null, trailingMetadata: null);

        Assert.Equal(HonuaFailureKind.Throttled, receipt.Kind);
        Assert.Equal("rate_limit_exceeded", receipt.Code);
        Assert.True(receipt.Retryable);
    }

    [Fact]
    public void FromHttpResponse_ClassifiesHttp413AsNonRetryableValidation()
    {
        const string body = """{"title":"Payload Too Large","status":413,"detail":"Budget exceeded"}""";
        using var response = new HttpResponseMessage(HttpStatusCode.RequestEntityTooLarge)
        {
            Content = new StringContent(body)
        };

        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body);

        Assert.Equal(413, receipt.TransportStatus);
        Assert.Equal(HonuaFailureKind.Validation, receipt.Kind);
        Assert.Equal("validation_failed", receipt.Code);
        Assert.False(receipt.Retryable);

        var statusReceipt = HonuaFailureReceiptFactory.FromHttpStatus(413);
        Assert.Equal(413, statusReceipt.TransportStatus);
        Assert.Equal(HonuaFailureKind.Validation, statusReceipt.Kind);
        Assert.False(statusReceipt.Retryable);
    }

    [Fact]
    public void ReplicaSyncException_InheritsHonuaExceptionAndPopulatesFailureReceipt()
    {
        var serverError = new ReplicaSyncException(
            "Replica error",
            new HonuaHttpFailure
            {
                StatusCode = HttpStatusCode.OK,
                Receipt = HonuaFailureReceiptFactory.FromHttpStatus(200, protocolCode: "400"),
            })
        {
            ServerErrorCode = 400,
        };
        Assert.IsAssignableFrom<HonuaException>(serverError);
        Assert.Equal(200, serverError.HttpStatus);
        Assert.NotNull(serverError.FailureReceipt);
        Assert.Equal(HonuaFailureKind.Validation, serverError.FailureKind);
        Assert.Equal("400", serverError.FailureReceipt!.ProtocolCode);
        Assert.False(serverError.Retryable);

        var unavailable = new ReplicaSyncException(
            "Service unavailable", new HonuaHttpFailure { StatusCode = HttpStatusCode.ServiceUnavailable });
        Assert.Equal(503, unavailable.HttpStatus);
        Assert.Equal(HonuaFailureKind.Unavailable, unavailable.FailureKind);
        Assert.True(unavailable.Retryable);

        var wrappedTransport = new ReplicaSyncException(
            "Wrapped",
            new HonuaHttpException("network down", new HttpRequestException("refused")));
        Assert.Equal(HonuaFailureKind.Transport, wrappedTransport.FailureKind);
        Assert.True(wrappedTransport.Retryable);
        Assert.Equal("transport_failure", wrappedTransport.MachineCode);
    }
}
