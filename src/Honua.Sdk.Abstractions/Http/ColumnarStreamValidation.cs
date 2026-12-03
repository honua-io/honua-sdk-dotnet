// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;

namespace Honua.Sdk.Abstractions.Http;

internal static class ColumnarStreamValidation
{
    internal const string ParquetAcceptMediaType = "application/vnd.apache.parquet";
    internal const string ArrowAcceptMediaType = "application/vnd.apache.arrow.stream";

    private static readonly HashSet<string> ParquetMediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ParquetAcceptMediaType,
        "application/x-parquet",
        "application/parquet",
        "application/geoparquet"
    };

    private static readonly HashSet<string> ArrowMediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ArrowAcceptMediaType,
        "application/vnd.apache.arrow.file",
        "application/x-arrow",
        "application/arrow",
        "application/geoarrow"
    };

    internal static bool IsParquetMediaType(string? mediaType)
        => mediaType is not null && ParquetMediaTypes.Contains(mediaType);

    internal static bool IsArrowMediaType(string? mediaType)
        => mediaType is not null && ArrowMediaTypes.Contains(mediaType);

    private const int MaxDiagnosticSnippetChars = 4096;

    internal static string? TruncateDiagnosticSnippet(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.Length <= MaxDiagnosticSnippetChars
            ? text
            : text[..MaxDiagnosticSnippetChars];
    }

    internal static async Task<string?> ReadDiagnosticSnippetAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: false);
        var buffer = new char[MaxDiagnosticSnippetChars];
        var read = await reader.ReadAsync(buffer.AsMemory(0, MaxDiagnosticSnippetChars), cancellationToken).ConfigureAwait(false);
        return read > 0 ? new string(buffer, 0, read) : null;
    }
}
