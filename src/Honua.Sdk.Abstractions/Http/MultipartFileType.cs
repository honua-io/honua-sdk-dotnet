// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Headers;

namespace Honua.Sdk.Abstractions.Http;

internal static class MultipartFileType
{
    private const string AnyFile = "application/octet-stream";

    public static MediaTypeHeaderValue Parse(string? contentType, string parameterName) =>
        MediaTypeHeaderValue.TryParse(string.IsNullOrWhiteSpace(contentType) ? AnyFile : contentType, out var parsed)
            ? parsed
            : throw new ArgumentException($"The content type '{contentType}' is not a media type such as 'image/png'.", parameterName);
}
