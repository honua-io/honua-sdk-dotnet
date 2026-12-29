// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector.Internal;

internal enum FileColumnKind
{
    Value,
    Time,
    TimeOfDay,
    WideDecimal,
}

internal sealed class FileColumns(IEnumerable<KeyValuePair<string, FileColumnKind>> columns)
{
    public const int MaximumDecimalDigits = 28;

    private readonly KeyValuePair<string, FileColumnKind>[] _columns = [.. columns];

    public static FileColumns Of(IEnumerable<VectorPayloadFeature> rows) => new(rows
        .SelectMany(static row => row.Attributes.Keys)
        .Distinct(StringComparer.Ordinal)
        .Select(static name => KeyValuePair.Create(name, FileColumnKind.Value)));

    public SqlOperand Reader(string name)
    {
        var (column, kind) = Find(name);
        return kind switch
        {
            FileColumnKind.Time => row => Read(row, column) is { } value ? ColumnValue.ReadTime(value) : null,
            FileColumnKind.TimeOfDay => row => Read(row, column) is { } value ? ColumnValue.ReadTimeOfDay(value) : null,
            FileColumnKind.WideDecimal => throw new NotSupportedException(
                $"The decimals of column '{column}' have more than {MaximumDecimalDigits} digits, so a query cannot compare them exactly."),
            _ => row => Read(row, column),
        };
    }

    // SQL ignores the case of a column name, but a file may hold names that differ only by case.
    private KeyValuePair<string, FileColumnKind> Find(string name)
    {
        foreach (var comparison in new[] { StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase })
        {
            if (Array.FindIndex(_columns, column => string.Equals(column.Key, name, comparison)) is >= 0 and var index)
            {
                return _columns[index];
            }
        }

        throw new ArgumentException(
            $"The file has no column '{name}'. Its columns are: {string.Join(", ", _columns.Select(static column => column.Key))}.");
    }

    private static object? Read(VectorPayloadFeature row, string column)
        => row.Attributes.TryGetValue(column, out var value) ? ColumnValue.Read(value) : null;
}
