// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal static class DownloadFileName
{
    public static string? Read(HttpResponseMessage response)
    {
        var disposition = response.Content.Headers.ContentDisposition;
        return WithoutPath((disposition?.FileNameStar ?? disposition?.FileName)?.Trim('"', ' '));
    }

    public static string? WithoutPath(string? path)
    {
        var name = path?[(path.LastIndexOfAny(['/', '\\']) + 1)..];
        // Windows reads a colon as the end of a drive letter or the start of an alternate stream name.
        return name is not null && IsPlainName(name) ? name.Replace(':', '_') : null;
    }

    private static bool IsPlainName(string name)
        => name.Trim('.', ' ').Length > 0 && !name.Any(char.IsControl);
}
