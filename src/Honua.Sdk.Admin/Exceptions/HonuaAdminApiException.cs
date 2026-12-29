// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Exceptions;

/// <summary>An Admin API request that failed.</summary>
public class HonuaAdminApiException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaAdminApiException()
        : base("Admin API request failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaAdminApiException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaAdminApiException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaAdminApiException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>Accounting for constructs that a refused migration batch could not convert, when the server returned it.</summary>
    public MigrationConstructAccountingReport? ConstructAccounting { get; init; }
}
