// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Spec.Models;

namespace Honua.Sdk.Spec;

/// <summary>A spec API request that failed.</summary>
public sealed class HonuaSpecException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaSpecException()
        : base("Spec request failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaSpecException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaSpecException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaSpecException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>Structured spec problem the server returned, when present.</summary>
    public SpecProblem? Problem { get; init; }

    /// <summary>The spec problem as an RFC 7807 document, with the failing node as its instance.</summary>
    public override HonuaProblemDetails? ProblemDetails => Problem is { } problem
        ? new HonuaProblemDetails
        {
            Type = problem.Type,
            Title = problem.Title,
            Status = problem.Status,
            Detail = problem.Detail,
            Instance = problem.NodeId,
        }
        : base.ProblemDetails;
}
