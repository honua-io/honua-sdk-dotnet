// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Tests;

internal static class FormRuleTestSupport
{
    public static FormSection Section(string sectionId, bool repeatable, params FormField[] fields)
        => new() { SectionId = sectionId, Label = sectionId, Repeatable = repeatable, Fields = fields };

    public static FormDefinition Form(params FormSection[] sections)
        => new() { FormId = "inspection", Name = "Inspection", Sections = sections };

    public static FormDefinition FormOf(params FormField[] fields) => Form(Section("main", false, fields));

    public static FieldRecord Record(params (string FieldId, object? Value)[] answers)
    {
        var record = new FieldRecord { RecordId = "r1", FormId = "inspection" };
        foreach (var (fieldId, value) in answers)
        {
            record.Values[fieldId] = value;
        }

        return record;
    }

    public static FieldRecord Reload(FieldRecord record, JsonSerializerOptions? options = null)
        => JsonSerializer.Deserialize<FieldRecord>(JsonSerializer.Serialize(record, options), options)!;
}
