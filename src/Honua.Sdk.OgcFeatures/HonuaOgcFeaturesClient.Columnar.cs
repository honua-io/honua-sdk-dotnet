// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Exceptions;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

public sealed partial class HonuaOgcFeaturesClient
{
    /// <summary>Gets features as a status- and content-type-validated raw stream for the requested format (such as Parquet or Arrow); decoding is left to the caller and the returned stream owns response disposal.</summary>
    public Task<Stream> GetItemsStreamAsync(
        string collectionId,
        OgcFeaturesFormat format,
        CancellationToken cancellationToken = default)
        => GetItemsStreamAsync(collectionId, new OgcItemsParams { Format = format }, cancellationToken);

    /// <summary>Gets features as a status- and content-type-validated raw stream using query parameters (including columnar formats such as Parquet or Arrow); decoding is left to the caller and the returned stream owns response disposal.</summary>
    public async Task<Stream> GetItemsStreamAsync(
        string collectionId,
        OgcItemsParams? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        var response = await GetItemsRawAsync(collectionId, query, cancellationToken).ConfigureAwait(false);
        return await OpenValidatedStreamAsync(response, query?.Format, cancellationToken).ConfigureAwait(false);
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Response ownership is transferred to ResponseOwningStream on success and disposed in the catch block on failure.")]
    internal static async Task<Stream> OpenValidatedStreamAsync(
        HttpResponseMessage response,
        OgcFeaturesFormat? format,
        CancellationToken cancellationToken)
    {
        try
        {
            await EnsureValidStreamResponseAsync(response, format, cancellationToken).ConfigureAwait(false);
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return new ResponseOwningStream(stream, response);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static async Task EnsureValidStreamResponseAsync(
        HttpResponseMessage response,
        OgcFeaturesFormat? format,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            EnsureSuccess(response, errorBody);
        }

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (format is OgcFeaturesFormat requested && !IsExpectedColumnarContentType(requested, mediaType))
        {
            var snippet = await ReadDiagnosticSnippetAsync(response, cancellationToken).ConfigureAwait(false);
            var expectedLabel = requested == OgcFeaturesFormat.Parquet ? "a Parquet" : "an Apache Arrow";
            throw new HonuaOgcFeaturesException(
                response.StatusCode,
                $"Expected {expectedLabel} Content-Type for OGC Features format '{requested}', but received '{mediaType ?? "(none)"}'.",
                snippet)
                .WithFailureReceipt(Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpResponse(response, snippet));
        }
    }

    private static string? GetAcceptMediaType(OgcFeaturesFormat? format) => format switch
    {
        OgcFeaturesFormat.Parquet => "application/vnd.apache.parquet",
        OgcFeaturesFormat.Arrow => "application/vnd.apache.arrow.stream",
        _ => null,
    };

    private static bool IsExpectedColumnarContentType(OgcFeaturesFormat format, string? mediaType) => format switch
    {
        OgcFeaturesFormat.Parquet => IsParquetMediaType(mediaType),
        OgcFeaturesFormat.Arrow => IsArrowMediaType(mediaType),
        _ => true,
    };

    private static bool IsParquetMediaType(string? mediaType)
        => mediaType is not null && (
            mediaType.Equals("application/vnd.apache.parquet", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Equals("application/x-parquet", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Equals("application/parquet", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Equals("application/geoparquet", StringComparison.OrdinalIgnoreCase));

    private static bool IsArrowMediaType(string? mediaType)
        => mediaType is not null && (
            mediaType.Equals("application/vnd.apache.arrow.stream", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Equals("application/vnd.apache.arrow.file", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Equals("application/x-arrow", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Equals("application/arrow", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Equals("application/geoarrow", StringComparison.OrdinalIgnoreCase));

    private static async Task<string?> ReadDiagnosticSnippetAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        const int maxChars = 4096;
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: false);
        var buffer = new char[maxChars];
        var read = await reader.ReadAsync(buffer.AsMemory(0, maxChars), cancellationToken).ConfigureAwait(false);
        return read > 0 ? new string(buffer, 0, read) : null;
    }
}
