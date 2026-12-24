// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Headers;

namespace Honua.Sdk.Abstractions;

internal static class HonuaDownloadFileName
{
    private const string UnsafeCharacters = "<>:\"|?*";

    // Callers join this name to a folder of theirs, so it never carries a path.
    public static string? From(ContentDispositionHeaderValue? disposition)
    {
        var sent = disposition?.FileNameStar ?? disposition?.FileName;
        if (sent is null)
        {
            return null;
        }

        var name = sent.Trim('"').Split('/', '\\')[^1];
        var safe = string.Concat(name.Where(character => !char.IsControl(character) && !UnsafeCharacters.Contains(character, StringComparison.Ordinal)));
        safe = safe.TrimEnd('.', ' ').TrimStart();
        return safe.Length == 0 ? null : safe;
    }
}
