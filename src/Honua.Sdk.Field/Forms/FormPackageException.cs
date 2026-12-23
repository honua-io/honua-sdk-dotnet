// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Field.Forms;

/// <summary>A form package that is missing, malformed, or rejected by the server.</summary>
public sealed class FormPackageException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public FormPackageException()
        : this("The form package could not be read.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public FormPackageException(string message)
        : base(message, HonuaHttpFailure.InvalidResponse())
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public FormPackageException(string message, Exception innerException)
        : base(message, HonuaHttpFailure.InvalidResponse(innerException: innerException))
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public FormPackageException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>Server error code when the failure came from a JSON error envelope.</summary>
    public int? ErrorCode { get; init; }
}
