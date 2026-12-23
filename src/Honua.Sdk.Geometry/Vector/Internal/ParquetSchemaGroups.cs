// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector.Internal;

// The definition level of a value tells how many of its optional or repeated groups are present, itself included.
internal readonly record struct ParquetSchemaPath(string Name, int MaximumDefinitionLevel, bool IsRepeated);

// A Parquet schema lists its elements depth first, and each group states how many children follow it.
internal sealed class ParquetSchemaGroups
{
    private const int Optional = 1;
    private const int Repeated = 2;

    private readonly Stack<(ParquetSchemaPath Path, int ChildrenLeft)> _open = new();

    public void EnterRoot(int childCount) => Open(new ParquetSchemaPath(string.Empty, 0, IsRepeated: false), childCount);

    public ParquetSchemaPath Enter(string name, int? repetition, int childCount)
    {
        if (!_open.TryPop(out var parent))
        {
            throw new InvalidDataException("The Parquet schema has more elements than its groups state.");
        }

        Open(parent.Path, parent.ChildrenLeft - 1);
        var path = new ParquetSchemaPath(
            parent.Path.Name.Length == 0 ? name : $"{parent.Path.Name}.{name}",
            parent.Path.MaximumDefinitionLevel + (repetition is Optional or Repeated ? 1 : 0),
            parent.Path.IsRepeated || repetition == Repeated);
        Open(path, childCount);
        return path;
    }

    private void Open(ParquetSchemaPath path, int childrenLeft)
    {
        if (childrenLeft > 0)
        {
            _open.Push((path, childrenLeft));
        }
    }
}
