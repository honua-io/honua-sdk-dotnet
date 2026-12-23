// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Uploads and imports a raster dataset with optional world-file and projection sidecars.</summary>
    public async Task<RasterImportResult> ImportRasterAsync(RasterImportRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Content);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.FileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);

        using var form = BuildRasterImportForm(request);
        using var response = await _http.PostOrFailAsync(
            CreateRequestUri($"{ApiPrefix}/import/raster/"), form, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");

        return AdminHttpHelper.WriteJson.ReadOrDefault(body, HonuaAdminJsonContext.Default.RasterImportResult, "Admin API response")
            ?? throw HonuaAdminOperationException.ForWrite("Server returned null raster import result.", "ImportRaster");
    }

    /// <summary>Gets the raster formats supported by the server for import.</summary>
    public async Task<RasterFormatsResponse> GetSupportedRasterFormatsAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetRawAsync<RasterFormatsResponse>(
            $"{ApiPrefix}/import/raster/formats",
            HonuaAdminJsonContext.Default.RasterFormatsResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null raster formats response.", "GetSupportedRasterFormats");
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MultipartFormDataContent owns and disposes child HttpContent instances.")]
    private static MultipartFormDataContent BuildRasterImportForm(RasterImportRequest request)
    {
        var form = new MultipartFormDataContent();

        var rasterContent = new StreamContent(new Honua.Sdk.Abstractions.Http.NonDisposingStream(request.Content));
        rasterContent.Headers.ContentType = new MediaTypeHeaderValue(
            string.IsNullOrWhiteSpace(request.ContentType) ? "application/octet-stream" : request.ContentType);
        form.Add(rasterContent, "file", request.FileName);

        form.Add(new StringContent(request.LayerId.ToString(CultureInfo.InvariantCulture)), "layerId");
        form.Add(new StringContent(request.Name), "name");

        AppendOptionalRasterFields(form, request);
        AppendRasterSidecars(form, request);
        return form;
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MultipartFormDataContent owns and disposes child HttpContent instances.")]
    private static void AppendOptionalRasterFields(MultipartFormDataContent form, RasterImportRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Description))
        {
            form.Add(new StringContent(request.Description), "description");
        }

        if (request.Srid is { } srid)
        {
            form.Add(new StringContent(srid.ToString(CultureInfo.InvariantCulture)), "srid");
        }

        if (request.AcquisitionDate is { } acquisitionDate)
        {
            form.Add(new StringContent(acquisitionDate.ToString("O", CultureInfo.InvariantCulture)), "acquisitionDate");
        }

        if (request.TileZoomLevels is { Count: > 0 } zoomLevels)
        {
            form.Add(
                new StringContent(string.Join(",", zoomLevels.Select(z => z.ToString(CultureInfo.InvariantCulture)))),
                "tileZoomLevels");
        }
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MultipartFormDataContent owns and disposes child HttpContent instances.")]
    private static void AppendRasterSidecars(MultipartFormDataContent form, RasterImportRequest request)
    {
        var stem = Path.GetFileNameWithoutExtension(request.FileName);
        if (!string.IsNullOrEmpty(request.WorldFileContent))
        {
            form.Add(new StringContent(request.WorldFileContent), "worldFile", $"{stem}.wld");
        }

        if (!string.IsNullOrEmpty(request.ProjectionContent))
        {
            form.Add(new StringContent(request.ProjectionContent), "projection", $"{stem}.prj");
        }
    }
}
