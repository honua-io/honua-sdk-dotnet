// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Abstractions.Tests.Features;

public sealed class FeatureStreamEventProcessorAdversarialTests
{
    [Fact]
    public void Process_DoesNotCollideWhenFieldsContainPipeDelimiter()
    {
        var processor = new FeatureStreamEventProcessor();
        var now = DateTimeOffset.UtcNow;
        var first = new FeatureStreamEvent
        {
            SubscriptionId = "a|b",
            Source = new FeatureSource { ServiceId = "c" },
            SequenceNumber = 5,
            Kind = FeatureStreamEventKind.Insert,
            Timestamp = now,
        };
        var second = new FeatureStreamEvent
        {
            SubscriptionId = "a",
            Source = new FeatureSource { ServiceId = "b|c" },
            SequenceNumber = 1,
            Kind = FeatureStreamEventKind.Insert,
            Timestamp = now,
        };

        Assert.True(processor.Process(first).Accepted);
        Assert.True(processor.Process(second).Accepted);
    }
}
