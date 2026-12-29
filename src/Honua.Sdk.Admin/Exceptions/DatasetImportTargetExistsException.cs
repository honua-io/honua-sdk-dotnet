// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Admin.Exceptions;

/// <summary>A dataset import refused because the target table already exists.</summary>
public sealed class DatasetImportTargetExistsException : HonuaAdminApiException
{
    /// <summary>Error code the server reports when the target table exists.</summary>
    public const string TargetExistsErrorCode = "import.target_exists";

    /// <summary>Creates an exception with a default message.</summary>
    public DatasetImportTargetExistsException()
        : this("Target table already exists.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public DatasetImportTargetExistsException(string message)
        : base(message, TargetExists())
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public DatasetImportTargetExistsException(string message, Exception innerException)
        : base(message, TargetExists() with { InnerException = innerException })
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public DatasetImportTargetExistsException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>Name of the table that already exists.</summary>
    public string? TableName { get; init; }

    internal static HonuaHttpFailure TargetExists() =>
        HonuaHttpFailure.FromClient(HonuaFailureKind.Conflict, TargetExistsErrorCode);
}
