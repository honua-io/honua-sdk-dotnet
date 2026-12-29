// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Honua.Sdk.Abstractions.Features;

/// <summary>The caller canceled a batch of edits that are sent one at a time. <see cref="Response"/> says what happened to each edit.</summary>
[SuppressMessage(
    "Design",
    "CA1032:Implement standard exception constructors",
    Justification = "Every instance carries the outcome of each edit.")]
public sealed class FeatureEditCanceledException : OperationCanceledException
{
    /// <summary>Creates an exception with the results collected before the cancellation.</summary>
    public FeatureEditCanceledException(FeatureEditResponse response, CancellationToken cancellationToken)
        : base("The edits were canceled. Some of them may have been applied.", cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        Response = response;
    }

    /// <summary>One result for every requested edit: applied, rejected, unknown when it was in flight, or not sent.</summary>
    public FeatureEditResponse Response { get; }
}
