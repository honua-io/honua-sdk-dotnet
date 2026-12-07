// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Admin.Exceptions;

/// <summary>Exception thrown when a dataset import refuses to modify an existing target table.</summary>
public sealed class DatasetImportTargetExistsException : HonuaAdminApiException
{
    /// <summary>Machine-readable server error code returned when an import target table already exists.</summary>
    public const string TargetExistsErrorCode = "import.target_exists";

    /// <summary>Initializes a new instance of the <see cref="DatasetImportTargetExistsException"/> class.</summary>
    public DatasetImportTargetExistsException()
        : this("Target table already exists.", tableName: null, responseBody: null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatasetImportTargetExistsException"/> class.</summary>
    public DatasetImportTargetExistsException(string message)
        : this(message, tableName: null, responseBody: null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatasetImportTargetExistsException"/> class with an inner exception.</summary>
    public DatasetImportTargetExistsException(string message, Exception innerException)
        : base(HttpStatusCode.Conflict, message, responseBody: null, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatasetImportTargetExistsException"/> class for a conflicting table.</summary>
    public DatasetImportTargetExistsException(string message, string? tableName, string? responseBody = null)
        : this(new TargetExistsError(message, tableName, responseBody, FailureReceipt: null))
    {
    }

    internal DatasetImportTargetExistsException(TargetExistsError error)
        : base(
            HttpStatusCode.Conflict,
            error.Message,
            error.ResponseBody,
            error.FailureReceipt ?? CreateDefaultReceipt(error.ResponseBody))
    {
        TableName = error.TableName;
    }

    /// <summary>Target table name that already existed on the server, when known.</summary>
    public string? TableName { get; }

    /// <summary>Normalized failure receipt describing this target-exists conflict.</summary>
    public override HonuaFailureReceipt? FailureReceipt => base.FailureReceipt;

    internal readonly record struct TargetExistsError(
        string Message,
        string? TableName,
        string? ResponseBody,
        HonuaFailureReceipt? FailureReceipt);

    private static HonuaFailureReceipt CreateDefaultReceipt(string? responseBody)
    {
        var baseReceipt = HonuaFailureReceiptFactory.FromHttpStatus((int)HttpStatusCode.Conflict, responseBody);
        if (!string.IsNullOrWhiteSpace(responseBody) &&
            !string.IsNullOrWhiteSpace(baseReceipt.Code) &&
            !string.Equals(baseReceipt.Code, "resource_conflict", StringComparison.OrdinalIgnoreCase))
        {
            return baseReceipt;
        }

        return new HonuaFailureReceipt
        {
            TransportStatus = baseReceipt.TransportStatus,
            ProtocolCode = baseReceipt.ProtocolCode,
            Kind = baseReceipt.Kind,
            Code = TargetExistsErrorCode,
            Retryable = baseReceipt.Retryable,
            RetryAfter = baseReceipt.RetryAfter,
            CorrelationId = baseReceipt.CorrelationId,
            FieldErrors = baseReceipt.FieldErrors,
            ProtocolMetadata = baseReceipt.ProtocolMetadata,
        };
    }
}
