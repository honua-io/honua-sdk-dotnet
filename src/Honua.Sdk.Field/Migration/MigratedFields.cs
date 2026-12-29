// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Field.Forms;

namespace Honua.Sdk.Field.Migration;

internal static class MigratedFields
{
    // Answers are keyed by field id, so a second field with the same id would share the first one's answer.
    public static void AddDistinct(List<FormField> fields, FormField field, List<string> skipped)
    {
        if (Holds(fields, field.FieldId))
        {
            skipped.Add($"{field.FieldId} (duplicate field id)");
            return;
        }

        fields.Add(field);
    }

    public static void InsertGeometry(List<FormField> fields, FormFieldType type)
    {
        var id = "location";
        for (var number = 2; Holds(fields, id); number++)
        {
            id = string.Create(CultureInfo.InvariantCulture, $"location_{number}");
        }

        fields.Insert(0, new FormField { FieldId = id, Label = "Location", Type = type });
    }

    private static bool Holds(List<FormField> fields, string id)
        => fields.Exists(field => string.Equals(field.FieldId, id, StringComparison.OrdinalIgnoreCase));
}
