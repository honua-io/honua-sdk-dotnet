// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    private async Task<T?> GetOrNullAsync<T>(
        string url,
        JsonTypeInfo<ApiResponse<T>> typeInfo,
        CancellationToken cancellationToken)
    {
        using var response = await _http.GetOrFailAsync(
            CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return default;
        }

        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = AdminHttpHelper.Json.ReadOrDefault(body, typeInfo, "Admin API response");
        return envelope is not null ? envelope.Data : default;
    }

    private static string EscapeRequiredId(string value, string parameterName, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{label} must be supplied.", parameterName);
        }

        return HonuaPathSegment.Escape(value, parameterName);
    }

    private static T RequireReadData<T>(T? data, string operation, string message = "Server returned no data.")
        where T : class
        => data ?? throw new HonuaAdminOperationException(message, operation);

    private static T RequireWriteData<T>(T? data, string operation, string message = "Server returned no data.")
        where T : class
        => data ?? throw HonuaAdminOperationException.ForWrite(message, operation);
}
