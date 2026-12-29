// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Testing;
using Xunit.Sdk;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class ExpectedFailureTests
{
    [Fact]
    public Task WaitingOnAsync_KnownSymptom_Passes()
        => ExpectedFailure.WaitingOnAsync("#1", "Actual:   2", () => Assert.Equal(1, 2));

    [Fact]
    public async Task WaitingOnAsync_BehaviourIsCorrect_FailsNamingTheIssue()
    {
        var failure = await Assert.ThrowsAsync<XunitException>(
            () => ExpectedFailure.WaitingOnAsync("#1", "Actual:   2", () => Assert.Equal(1, 1)));

        Assert.Contains("#1", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WaitingOnAsync_DifferentSymptom_FailsWithTheOriginalFailure()
    {
        var failure = await Assert.ThrowsAsync<XunitException>(
            () => ExpectedFailure.WaitingOnAsync("#1", "Actual:   2", () => throw new TimeoutException("too slow")));

        Assert.IsType<TimeoutException>(failure.InnerException);
    }
}
