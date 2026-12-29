// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Processes.Exceptions;

/// <summary>An OGC API Processes request or job that failed.</summary>
public sealed class HonuaProcessesException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaProcessesException()
        : base("OGC API Processes request failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaProcessesException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaProcessesException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaProcessesException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>Identifier of the affected server job, when one was created.</summary>
    public string? JobId { get; internal set; }

    /// <summary>Steps of a geoprocessing chain that had finished before the failure, in order.</summary>
    public IReadOnlyList<HonuaGeoprocessingChainStepResult> CompletedSteps { get; internal set; } = [];
}
