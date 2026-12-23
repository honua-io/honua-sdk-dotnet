// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;

namespace Honua.Sdk.Admin.Tests;

public sealed class AdminExceptionTests
{
    [Fact]
    public void ApiException_Default_IsHonuaException()
    {
        var ex = new HonuaAdminApiException();
        Assert.IsAssignableFrom<HonuaException>(ex);
    }

    [Fact]
    public void ApiException_Message_PreservesMessage()
    {
        var ex = new HonuaAdminApiException("boom");
        Assert.Equal("boom", ex.Message);
    }

    [Fact]
    public void ApiException_Message_Inner_PreservesInner()
    {
        var inner = new InvalidOperationException("root");
        var ex = new HonuaAdminApiException("wrap", inner);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void ApiException_Status_PopulatesProperties()
    {
        var ex = new HonuaAdminApiException("missing", new HonuaHttpFailure { StatusCode = HttpStatusCode.NotFound, ResponseBody = "raw" });
        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
        Assert.Equal("raw", ex.ResponseBody);
        Assert.Equal("missing", ex.Message);
    }

    [Fact]
    public void ApiException_AdminEnvelope_UsesMessageInProblemDetails()
    {
        var ex = new HonuaAdminApiException("Service 'x' not found", new HonuaHttpFailure { StatusCode = HttpStatusCode.NotFound, ResponseBody = "{\"success\":false,\"message\":\"Service 'x' not found\"}" });

        Assert.Equal("Service 'x' not found", ex.ProblemDetails!.Detail);
        Assert.Equal((int)HttpStatusCode.NotFound, ex.ProblemDetails.Status);
    }

    [Fact]
    public void ApiException_Status_WithInner_PreservesInner()
    {
        var inner = new HttpRequestException();
        var ex = new HonuaAdminApiException("upstream", new HonuaHttpFailure { StatusCode = HttpStatusCode.BadGateway, ResponseBody = "raw", InnerException = inner });
        Assert.Same(inner, ex.InnerException);
        Assert.Equal(HttpStatusCode.BadGateway, ex.StatusCode);
    }

    [Fact]
    public void OperationException_Default_IsHonuaException()
    {
        var ex = new HonuaAdminOperationException();
        Assert.IsAssignableFrom<HonuaException>(ex);
        Assert.Null(ex.Operation);
    }

    [Fact]
    public void OperationException_Message_HasNullOperation()
    {
        var ex = new HonuaAdminOperationException("boom");
        Assert.Equal("boom", ex.Message);
        Assert.Null(ex.Operation);
    }

    [Fact]
    public void OperationException_Message_Inner_PreservesInner()
    {
        var inner = new InvalidOperationException("root");
        var ex = new HonuaAdminOperationException("wrap", inner);
        Assert.Same(inner, ex.InnerException);
        Assert.Null(ex.Operation);
    }

    [Fact]
    public void OperationException_WithOperation_PopulatesOperation()
    {
        var ex = new HonuaAdminOperationException("oops", "service.create");
        Assert.Equal("service.create", ex.Operation);
    }

    [Fact]
    public void OperationException_WithOperationAndInner_PopulatesBoth()
    {
        var inner = new InvalidOperationException("root");
        var ex = new HonuaAdminOperationException("oops", "service.delete", inner);
        Assert.Equal("service.delete", ex.Operation);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void TargetExistsException_Constructors_PopulateConflictMetadata()
    {
        var defaultEx = new DatasetImportTargetExistsException();
        Assert.Null(defaultEx.StatusCode);
        Assert.Equal(HonuaFailureKind.Conflict, defaultEx.FailureKind);
        Assert.Equal(DatasetImportTargetExistsException.TargetExistsErrorCode, defaultEx.FailureReceipt!.Code);

        var msgEx = new DatasetImportTargetExistsException("exists");
        Assert.Equal("exists", msgEx.Message);
        Assert.Null(msgEx.TableName);

        var inner = new InvalidOperationException("root");
        var innerEx = new DatasetImportTargetExistsException("wrap", inner);
        Assert.Same(inner, innerEx.InnerException);

        var tableEx = new DatasetImportTargetExistsException(
            "Table exists",
            new HonuaHttpFailure { StatusCode = HttpStatusCode.Conflict, ResponseBody = """{"code":"import.target_exists"}""" })
        {
            TableName = "parcels",
        };
        Assert.Equal("parcels", tableEx.TableName);
        Assert.Equal("import.target_exists", tableEx.FailureReceipt!.Code);
    }
}
