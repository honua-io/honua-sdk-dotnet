// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Scenes;

// The files of a package that can exist together, on platforms that ignore the case of a name too.
internal sealed class ScenePackageFiles
{
    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase);

    public bool TryAdd(string file)
    {
        var folders = FoldersOf(file).ToArray();
        if (_folders.Contains(file) || folders.Any(_files.Contains) || !_files.Add(file))
        {
            return false;
        }

        _folders.UnionWith(folders);
        return true;
    }

    private static IEnumerable<string> FoldersOf(string file)
    {
        var names = file.Split('/');
        return Enumerable.Range(1, names.Length - 1).Select(depth => string.Join('/', names.Take(depth)));
    }
}
