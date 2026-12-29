// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Field.Forms;

/// <summary>Downloads published forms and keeps their offline copies.</summary>
public sealed class FormPackageClient
{
    private readonly HttpClient _httpClient;

    /// <summary>Creates a form package client over an injected HTTP client.</summary>
    public FormPackageClient(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _httpClient = httpClient;
    }

    /// <summary>Downloads the current published form version without writing a local cache file.</summary>
    public async Task<PublishedFormPackage> DownloadPublishedAsync(
        string formId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formId);

        var uri = new Uri($"api/v1/forms/{Uri.EscapeDataString(formId)}", UriKind.Relative);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _httpClient.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        var json = await ReadAnswerAsync(response, cancellationToken).ConfigureAwait(false);
        return PublishedFormPackage.Parse(formId, json);
    }

    /// <summary>Downloads the current published form version and updates its offline cache file.</summary>
    public async Task<PublishedFormPackage> DownloadPublishedAsync(
        string formId,
        string cachePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formId);
        ArgumentException.ThrowIfNullOrWhiteSpace(cachePath);

        var uri = new Uri($"api/v1/forms/{Uri.EscapeDataString(formId)}", UriKind.Relative);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _httpClient.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone
            or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            RemovePublishedCache(cachePath);
        }

        var json = await ReadAnswerAsync(response, cancellationToken).ConfigureAwait(false);
        var package = PublishedFormPackage.Parse(formId, json);
        if (!package.OfflineEnabled)
        {
            RemovePublishedCache(cachePath);
            return package;
        }

        await WritePublishedCacheAsync(cachePath, json, cancellationToken).ConfigureAwait(false);
        return package;
    }

    internal static FormFieldType MapType(string? type)
        => (type ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "TEXT" => FormFieldType.Text,
            "INTEGER" or "DECIMAL" or "NUMBER" => FormFieldType.Numeric,
            "DATE" => FormFieldType.Date,
            "TIME" => FormFieldType.Time,
            "DATETIME" => FormFieldType.DateTime,
            "YESNO" or "BOOLEAN" => FormFieldType.YesNo,
            "SELECT_ONE" => FormFieldType.SingleChoice,
            "SELECT_MULTIPLE" => FormFieldType.MultipleChoice,
            "IMAGE" or "PHOTO" => FormFieldType.Photo,
            "VIDEO" => FormFieldType.Video,
            "AUDIO" => FormFieldType.Audio,
            "SIGNATURE" => FormFieldType.Signature,
            "BARCODE" => FormFieldType.Barcode,
            "GEOPOINT" or "LOCATION" => FormFieldType.Location,
            "GEOTRACE" => FormFieldType.GeoTrace,
            "GEOSHAPE" => FormFieldType.GeoShape,
            "CALCULATE" => FormFieldType.Calculated,
            "FILE" => FormFieldType.File,
            _ => FormFieldType.Text,
        };

    private static async Task<string> ReadAnswerAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode
            ? body
            : throw new FormPackageException(
                HttpProblemResponse.Explain(response, body, "The form request failed."),
                HonuaHttpFailure.FromResponse(response, body));
    }

    private static async Task WritePublishedCacheAsync(string cachePath, string json, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(cachePath))!;
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Join(directory, Path.GetRandomFileName());
        try
        {
            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, cachePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static void RemovePublishedCache(string cachePath)
    {
        if (File.Exists(cachePath))
        {
            File.Delete(cachePath);
        }
    }
}
