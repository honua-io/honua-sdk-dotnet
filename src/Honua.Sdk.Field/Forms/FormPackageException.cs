// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Field.Forms;

/// <summary>Thrown when a downloaded or cached form package is missing, malformed, or rejected by the server.</summary>
public sealed class FormPackageException : HonuaException
{
    /// <summary>Creates an exception with no message.</summary>
    public FormPackageException()
    {
        FailureReceipt = DefaultReceipt();
    }

    /// <summary>Creates an exception with a failure message.</summary>
    public FormPackageException(string message)
        : base(message)
    {
        FailureReceipt = DefaultReceipt();
    }

    /// <summary>Creates an exception for a server-returned error code and message.</summary>
    public FormPackageException(string message, int? errorCode)
        : base(message)
    {
        ErrorCode = errorCode;
        FailureReceipt = errorCode is > 0
            ? HonuaFailureReceiptFactory.FromHttpStatus(errorCode.Value, protocolCode: "form_package_error")
            : DefaultReceipt();
    }

    /// <summary>Creates an exception with a failure message and inner cause.</summary>
    public FormPackageException(string message, Exception innerException)
        : base(message, innerException)
    {
        FailureReceipt = DefaultReceipt();
    }

    /// <summary>Server error code when the failure came from a JSON error envelope.</summary>
    public int? ErrorCode { get; }

    /// <summary>Normalized failure receipt classifying this form package error.</summary>
    public override HonuaFailureReceipt? FailureReceipt { get; }

    private static HonuaFailureReceipt DefaultReceipt()
        => HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Validation, "invalid_form_package");
}
