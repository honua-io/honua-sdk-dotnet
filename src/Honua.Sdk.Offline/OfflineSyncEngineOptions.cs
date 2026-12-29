// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

/// <summary>
/// Options for the provider-neutral offline sync engine.
/// </summary>
public sealed record OfflineSyncEngineOptions
{
    /// <summary>Fails the push when an edit client does not support idempotency keys, instead of sending its edits without one.</summary>
    public bool RequireIdempotentEdits { get; init; }

    /// <summary>Number of local edit operations to claim from the journal at a time; a push run claims batches until none is left to send.</summary>
    public int BatchSize { get; init; } = 50;

    /// <summary>Number of times the server may answer an edit without accepting or refusing it before the edit is marked failed; an outage does not count.</summary>
    public int MaxAttempts { get; init; } = 8;

    /// <summary>Default delay recorded for retryable upload failures.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>How long the server remembers the idempotency key of an edit. An add that got no confirmation for this long goes to review instead of being sent again.</summary>
    public TimeSpan IdempotencyKeyLifetime { get; init; } = TimeSpan.FromHours(24);

    /// <summary>Conflict strategy used when providers reject an edit due to stale local state.</summary>
    public OfflineConflictStrategy ConflictStrategy { get; init; } = OfflineConflictStrategy.ManualReview;

    /// <summary>Clock for the retry times and the sync state times that the engine records.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>
    /// Validates option values.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when an option value is outside its supported range.</exception>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Clock);
        if (BatchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(BatchSize), BatchSize, "Batch size must be greater than zero.");
        }

        if (MaxAttempts <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxAttempts), MaxAttempts, "Max attempts must be greater than zero.");
        }

        if (IdempotencyKeyLifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(IdempotencyKeyLifetime), IdempotencyKeyLifetime, "Idempotency key lifetime must be greater than zero.");
        }

        if (RetryDelay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(RetryDelay), RetryDelay, "Retry delay cannot be negative.");
        }
    }
}
