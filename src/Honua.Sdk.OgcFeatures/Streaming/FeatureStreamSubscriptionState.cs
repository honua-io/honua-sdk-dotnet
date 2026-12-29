// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal sealed record SubscriptionStart(FeatureStreamSubscribeRequest Request, string? Cursor)
{
    public static SubscriptionStart From(FeatureStreamSubscribeRequest request)
        => new(request, FeatureStreamWireTranslator.ResolveResumeCursor(request.StartAfterSequenceToken, request.StartAfterSequenceNumber));
}

internal sealed record AttachedSubscription(
    SubscriptionStart Start, FeatureStreamConnectionSession Session, FeatureStreamSubscriptionBuffer Buffer);

internal readonly record struct SubscriptionRegistration(
    FeatureStreamConnectionSession Session, string SubscriptionId, FeatureStreamSubscriptionBuffer Buffer) : IDisposable
{
    public void Dispose() => Session.UnregisterLocalSubscription(SubscriptionId, Buffer);
}
