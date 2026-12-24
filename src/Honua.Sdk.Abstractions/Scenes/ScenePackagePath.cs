// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;

namespace Honua.Sdk.Abstractions.Scenes;

internal static class ScenePackagePath
{
    private const string ReservedCharacters = "\\:*?\"<>|";

    private static readonly HashSet<string> DeviceNames = new(
        ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(static port => new[] { $"COM{port}", $"LPT{port}" })],
        StringComparer.OrdinalIgnoreCase);

    // The file that a path means after its address escapes are decoded, or null when it is not one file inside the package.
    public static string? LocalFileOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !IsPortable(path))
        {
            return null;
        }

        var decoded = Uri.UnescapeDataString(path);
        return IsPortable(decoded) ? decoded.Normalize(NormalizationForm.FormC) : null;
    }

    private static bool IsPortable(string path) =>
        !path.EnumerateRunes().Contains(Rune.ReplacementChar) &&
        !path.Any(static character => char.IsControl(character) || ReservedCharacters.Contains(character, StringComparison.Ordinal)) &&
        path.Split('/').All(IsPortableName);

    // Windows drops a dot or a space at the end of a name, which also covers "." and "..".
    private static bool IsPortableName(string name) =>
        name.Length > 0 && name[^1] is not ('.' or ' ') && !DeviceNames.Contains(name.Split('.')[0]);
}
