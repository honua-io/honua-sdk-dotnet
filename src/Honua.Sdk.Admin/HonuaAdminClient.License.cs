// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Gets the current server license status.</summary>
    public async Task<LicenseStatusResponse> GetLicenseStatusAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<LicenseStatusResponse>(
            $"{ApiPrefix}/license",
            HonuaAdminJsonContext.Default.ApiResponseLicenseStatusResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null license status.", "GetLicenseStatus");
    }

    /// <summary>Lists the entitlements granted by the active license.</summary>
    public async Task<IReadOnlyList<LicenseEntitlement>> GetLicenseEntitlementsAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<LicenseEntitlement[]>(
            $"{ApiPrefix}/license/entitlements",
            HonuaAdminJsonContext.Default.ApiResponseLicenseEntitlementArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "GetLicenseEntitlements");
    }

    /// <summary>Uploads a binary license file and returns the updated license status.</summary>
    public async Task<LicenseStatusResponse> UploadLicenseAsync(byte[] bytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var request = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri($"{ApiPrefix}/license"))
        {
            Content = content
        };

        using var response = await _http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = AdminHttpHelper.WriteJson.ReadOrDefault(body, HonuaAdminJsonContext.Default.ApiResponseLicenseStatusResponse, "Admin API response");
        return envelope?.Data ?? throw HonuaAdminOperationException.ForWrite("Server returned null license status.", "UploadLicense");
    }
}
