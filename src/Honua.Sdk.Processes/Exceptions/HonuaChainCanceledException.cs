// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes.Exceptions;

/// <summary>A geoprocessing chain that was canceled after at least one of its steps had finished.</summary>
public sealed class HonuaChainCanceledException : OperationCanceledException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaChainCanceledException()
        : base("The chain was canceled.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaChainCanceledException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaChainCanceledException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception with a message, its cause and the token that canceled the chain.</summary>
    public HonuaChainCanceledException(string message, Exception innerException, CancellationToken token)
        : base(message, innerException, token)
    {
    }

    /// <summary>Steps that had finished before the cancellation, in order.</summary>
    public IReadOnlyList<HonuaGeoprocessingChainStepResult> CompletedSteps { get; internal init; } = [];
}
