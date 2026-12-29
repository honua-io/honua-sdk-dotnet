// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class HonuaHttpExceptionTests
{
    [Fact]
    public void Default_Ctor_ReportsNoStatus()
    {
        var ex = new HonuaHttpException();

        Assert.IsAssignableFrom<HonuaException>(ex);
        Assert.Null(ex.StatusCode);
        Assert.Null(ex.HttpStatus);
        Assert.False(string.IsNullOrEmpty(ex.Message));
    }

    [Fact]
    public void Message_Ctor_PreservesMessageAndReportsNoStatus()
    {
        var ex = new HonuaHttpException("boom");

        Assert.Equal("boom", ex.Message);
        Assert.Null(ex.StatusCode);
    }

    [Fact]
    public void Message_Inner_Ctor_PreservesInnerException()
    {
        var inner = new InvalidOperationException("root");
        var ex = new HonuaHttpException("wrap", inner);

        Assert.Same(inner, ex.InnerException);
        Assert.Equal("wrap", ex.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, HonuaFailureKind.NotFound)]
    [InlineData(HttpStatusCode.BadGateway, HonuaFailureKind.Unavailable)]
    [InlineData(HttpStatusCode.InternalServerError, HonuaFailureKind.Server)]
    [InlineData(HttpStatusCode.GatewayTimeout, HonuaFailureKind.Timeout)]
    public void Failure_Ctor_ReportsTheServerStatusAndItsKind(HttpStatusCode status, HonuaFailureKind kind)
    {
        var ex = new HonuaHttpException("message", new HonuaHttpFailure { StatusCode = status, ResponseBody = "raw" });

        Assert.Equal(status, ex.StatusCode);
        Assert.Equal((int)status, ex.HttpStatus);
        Assert.Equal(kind, ex.FailureKind);
        Assert.Equal("raw", ex.ResponseBody);
        Assert.Equal("message", ex.Message);
    }

    [Fact]
    public void ProblemDetails_ComeFromTheBody()
    {
        const string body = """
            {"type":"https://example.com/not-found","title":"Not Found","detail":"Item missing","status":404}
            """;
        var ex = new HonuaHttpException(
            "missing", new HonuaHttpFailure { StatusCode = HttpStatusCode.NotFound, ResponseBody = body });

        Assert.Equal("https://example.com/not-found", ex.ProblemDetails?.Type);
        Assert.Equal("Not Found", ex.ProblemDetails?.Title);
        Assert.Equal("Item missing", ex.ProblemDetails?.Detail);
    }

    [Fact]
    public void Failure_Ctor_PreservesBodyAndInner()
    {
        var inner = new HttpRequestException();
        var ex = new HonuaHttpException(
            "upstream",
            new HonuaHttpFailure { StatusCode = HttpStatusCode.BadGateway, ResponseBody = "raw", InnerException = inner });

        Assert.Equal(HttpStatusCode.BadGateway, ex.StatusCode);
        Assert.Equal("raw", ex.ResponseBody);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void OwsException_CarriesTheServiceExceptionCode()
    {
        var ex = new HonuaOwsException(
            "bad", new HonuaHttpFailure { StatusCode = HttpStatusCode.BadRequest, ResponseBody = "raw" })
        {
            ExceptionCode = "InvalidParameterValue",
            Locator = "bbox",
        };

        Assert.IsAssignableFrom<HonuaHttpException>(ex);
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Equal("raw", ex.ResponseBody);
        Assert.Equal("InvalidParameterValue", ex.ExceptionCode);
        Assert.Equal("bbox", ex.Locator);
    }
}
