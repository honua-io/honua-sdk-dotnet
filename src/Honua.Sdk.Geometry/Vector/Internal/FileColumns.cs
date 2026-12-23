// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector.Internal;

internal sealed class FileColumns(IEnumerable<string> names)
{
    private readonly string[] _names = [.. names.Distinct(StringComparer.Ordinal)];

    public static FileColumns Of(IEnumerable<VectorPayloadFeature> rows) => new(rows.SelectMany(static row => row.Attributes.Keys));

    // SQL ignores the case of a column name, but a file may hold names that differ only by case.
    public SqlOperand Reader(string name)
    {
        var column = _names.FirstOrDefault(candidate => candidate == name)
            ?? _names.FirstOrDefault(candidate => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"The file has no column '{name}'. Its columns are: {string.Join(", ", _names)}.");
        return row => row.Attributes.TryGetValue(column, out var value) ? ColumnValue.Read(value) : null;
    }
}
