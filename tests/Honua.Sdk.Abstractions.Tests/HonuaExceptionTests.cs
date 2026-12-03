// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Tests;

public sealed class HonuaExceptionTests
{
    [Fact]
    public void ConfigurationException_Default_IsHonuaException()
    {
        var ex = new HonuaConfigurationException();
        Assert.IsAssignableFrom<HonuaException>(ex);
    }

    [Fact]
    public void ConfigurationException_Message_PreservesMessage()
    {
        var ex = new HonuaConfigurationException("missing base address");
        Assert.Equal("missing base address", ex.Message);
    }

    [Fact]
    public void ConfigurationException_Message_Inner_PreservesInner()
    {
        var inner = new InvalidOperationException("root");
        var ex = new HonuaConfigurationException("wrap", inner);
        Assert.Same(inner, ex.InnerException);
        Assert.Equal("wrap", ex.Message);
    }

    [Fact]
    public void ConfigurationException_IsDerivedFromException()
    {
        Exception ex = new HonuaConfigurationException("x");
        Assert.IsType<HonuaConfigurationException>(ex);
    }

    [Fact]
    public void HonuaException_CanBeCaughtAsBaseType_FromDerived()
    {
        try
        {
            throw new HonuaConfigurationException("config");
        }
        catch (HonuaException ex)
        {
            Assert.Equal("config", ex.Message);
        }
    }

    [Theory]
    [InlineData(HonuaFailureKind.Throttled, null, true, false)]
    [InlineData(HonuaFailureKind.Unknown, 429, true, false)]
    [InlineData(HonuaFailureKind.Authentication, null, false, true)]
    [InlineData(HonuaFailureKind.Authorization, null, false, true)]
    [InlineData(HonuaFailureKind.Unknown, 401, false, true)]
    [InlineData(HonuaFailureKind.Unknown, 403, false, true)]
    [InlineData(HonuaFailureKind.Unknown, 498, false, true)]
    [InlineData(HonuaFailureKind.Unknown, 499, false, true)]
    [InlineData(HonuaFailureKind.NotFound, 404, false, false)]
    public void ConveniencePredicates_ClassifyThrottledAndAuthFailures(
        HonuaFailureKind kind,
        int? httpStatus,
        bool expectedThrottled,
        bool expectedAuthFailure)
    {
        var ex = new SyntheticHonuaException(kind, httpStatus);
        Assert.Equal(expectedThrottled, ex.IsThrottled);
        Assert.Equal(expectedAuthFailure, ex.IsAuthFailure);
    }

    private sealed class SyntheticHonuaException : HonuaException
    {
        public SyntheticHonuaException()
        {
        }

        public SyntheticHonuaException(string message)
            : base(message)
        {
        }

        public SyntheticHonuaException(string message, Exception innerException)
            : base(message, innerException)
        {
        }

        public SyntheticHonuaException(HonuaFailureKind kind, int? httpStatus)
            : base("synthetic")
        {
            HttpStatus = httpStatus;
            FailureReceipt = new HonuaFailureReceipt { Kind = kind };
        }

        public override int? HttpStatus { get; }

        public override HonuaFailureReceipt? FailureReceipt { get; }
    }
}
