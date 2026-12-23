// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using Honua.Sdk.Abstractions.Http;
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
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (format is OgcFeaturesFormat requested && !IsExpectedColumnarContentType(requested, mediaType))
        {
            var snippet = await ColumnarStreamValidation.ReadDiagnosticSnippetAsync(response, cancellationToken).ConfigureAwait(false);
            var expectedLabel = requested == OgcFeaturesFormat.Parquet ? "a Parquet" : "an Apache Arrow";
            throw HonuaResponseReader.Default.Invalid(
                $"Expected {expectedLabel} Content-Type for OGC Features format '{requested}', but received '{mediaType ?? "(none)"}'.",
                snippet);
        }
    }

    internal static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = response.IsSuccessStatusCode
            ? await HonuaGeoServicesEnvelopeInspector.TryPeekErrorDocumentAsync(response, cancellationToken).ConfigureAwait(false)
            : await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (body is not null)
        {
            EnsureSuccess(response, body);
        }
    }

    private static string? GetAcceptMediaType(OgcFeaturesFormat? format) => format switch
    {
        OgcFeaturesFormat.Parquet => ColumnarStreamValidation.ParquetAcceptMediaType,
        OgcFeaturesFormat.Arrow => ColumnarStreamValidation.ArrowAcceptMediaType,
        _ => null,
    };

    private static bool IsExpectedColumnarContentType(OgcFeaturesFormat format, string? mediaType) => format switch
    {
        OgcFeaturesFormat.Parquet => ColumnarStreamValidation.IsParquetMediaType(mediaType),
        OgcFeaturesFormat.Arrow => ColumnarStreamValidation.IsArrowMediaType(mediaType),
        _ => true,
    };
}
