// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal static class RequestAddress
{
    // The SDK writes an endpoint as a path below the configured address, with or without a leading slash.
    public static Uri Below(Uri? configuredAddress, Uri endpoint)
    {
        var path = endpoint.OriginalString;
        if (configuredAddress is null || (endpoint.IsAbsoluteUri && path is not ['/', ..]))
        {
            return endpoint;
        }

        // A path that starts with two slashes names another host.
        var fullPath = $"{configuredAddress.AbsolutePath.TrimEnd('/')}/{path.TrimStart('/')}";
        return new Uri(configuredAddress, $"/{fullPath.TrimStart('/')}");
    }

    // A server writes a link relative to the page that carries it.
    public static Uri LinkedFrom(Uri page, string link, Uri? configuredAddress) =>
        Uri.TryCreate(page, link, out var target) && NextLinkOriginValidator.IsSameOrigin(target.AbsoluteUri, configuredAddress)
            ? target
            : throw HonuaResponseReader.Default.Invalid(NextLinkOriginValidator.CrossOriginMessage(target?.AbsoluteUri ?? link));
}
