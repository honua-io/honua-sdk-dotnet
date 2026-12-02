// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Field.Migration;

/// <summary>Thrown when an external form schema or record export cannot be parsed or mapped.</summary>
public sealed class MigrationImportException : HonuaException
{
    /// <summary>Creates an exception with no message.</summary>
    public MigrationImportException()
    {
    }

    /// <summary>Creates an exception with a failure message.</summary>
    public MigrationImportException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a failure message and underlying cause.</summary>
    public MigrationImportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Normalized failure receipt classifying this migration import error.</summary>
    public override HonuaFailureReceipt? FailureReceipt { get; } =
        HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Validation, "invalid_migration_import");
}
