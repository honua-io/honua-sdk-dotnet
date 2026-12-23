// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Records;

internal static class FieldKeys
{
    // JSON deserialization supplies a case-sensitive dictionary; form identifiers match regardless of case.
    public static Dictionary<string, TValue> IgnoreCase<TValue>(Dictionary<string, TValue>? values)
    {
        if (values is not null && Equals(values.Comparer, StringComparer.OrdinalIgnoreCase))
        {
            return values;
        }

        var ignoringCase = new Dictionary<string, TValue>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in values ?? [])
        {
            ignoringCase[key] = value;
        }

        return ignoringCase;
    }
}
