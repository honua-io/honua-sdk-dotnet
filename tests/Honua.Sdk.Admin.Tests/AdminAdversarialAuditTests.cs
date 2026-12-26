// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Internal;
using Honua.Sdk.Admin.Models;
using Xunit;

namespace Honua.Sdk.Admin.Tests;

public sealed class AdminAdversarialAuditTests
{
    [Fact]
    public void OpsProposalHumanReviewGrant_ToString_RedactsCapability()
    {
        var grant = new OpsProposalHumanReviewGrant
        {
            ProposalId = "prop-1",
            Capability = "super-secret-capability-token",
        };

        var text = grant.ToString();

        Assert.DoesNotContain("super-secret-capability-token", text, StringComparison.Ordinal);
        Assert.Contains("prop-1", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DatasetJobPollOptions_Validate_RejectsTimeoutAboveTimerLimit()
    {
        var options = new DatasetJobPollOptions
        {
            PollInterval = TimeSpan.FromSeconds(1),
            Timeout = TimeSpan.FromDays(60),
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => options.Validate());
    }

    [Fact]
    public void BoundedReadStream_MaxBytesLongMaxValue_ReadsFullChunk()
    {
        var data = new byte[1024];
        using var inner = new MemoryStream(data);
        using var bounded = new BoundedReadStream(inner, long.MaxValue, "test");
        var buf = new byte[1024];

        var read = bounded.Read(buf, 0, buf.Length);

        Assert.Equal(1024, read);
    }
}
