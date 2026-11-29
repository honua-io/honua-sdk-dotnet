// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

/// <summary>
/// A feature write client that supports replaying the same edit with a stable idempotency key.
/// </summary>
public interface IHonuaIdempotentFeatureEditClient : IHonuaFeatureEditClient
{
    /// <summary>Applies edits with a key that callers reuse for retries of the same request.</summary>
    /// <param name="request">Provider-neutral edit request.</param>
    /// <param name="idempotencyKey">Stable key for this request and destination.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Provider-neutral edit response.</returns>
    Task<FeatureEditResponse> ApplyIdempotentEditsAsync(
        FeatureEditRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default);
}
