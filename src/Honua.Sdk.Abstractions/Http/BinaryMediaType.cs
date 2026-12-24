// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal static class BinaryMediaType
{
    /// <summary>Whether an answer to an image or tile request is a message, such as an error or a sign-in page.</summary>
    public static bool IsMessage(string? mediaType)
        => mediaType is not null && !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) &&
           (mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Contains("json", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Contains("xml", StringComparison.OrdinalIgnoreCase));

    public static bool IsMessageInsteadOf(string requestedFormat, string? mediaType)
        => IsMessage(mediaType) && !requestedFormat.Split(';')[0].Trim().Equals(mediaType, StringComparison.OrdinalIgnoreCase);

    public static string Explain(string? mediaType, string body)
        => ServerExplanation.In(body) ?? $"Expected binary content, but received '{mediaType}'.";
}
