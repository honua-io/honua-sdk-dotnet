// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector.Internal;

// A Parquet schema lists its elements depth first, and each group states how many children follow it.
internal sealed class ParquetSchemaGroups
{
    private readonly Stack<(string Prefix, int ChildrenLeft)> _open = new();
    private bool _isRootRead;

    public string Enter(string name, int childCount)
    {
        var isRoot = !_isRootRead;
        _isRootRead = true;
        var path = _open.TryPop(out var parent) ? parent.Prefix + name : name;
        if (parent.ChildrenLeft > 1)
        {
            _open.Push(parent with { ChildrenLeft = parent.ChildrenLeft - 1 });
        }

        if (childCount > 0)
        {
            _open.Push((isRoot ? string.Empty : $"{path}.", childCount));
        }

        return path;
    }
}
