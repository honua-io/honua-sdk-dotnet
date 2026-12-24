// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms.Expressions;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Forms;

/// <summary>
/// Evaluates portable calculated field expressions.
/// </summary>
public static class CalculatedFieldEvaluator
{
    /// <summary>Evaluates calculated fields and writes results into the record and its repeat rows, whose expressions can also read the record's answers.</summary>
    public static void ApplyCalculatedFields(FormDefinition form, FieldRecord record)
        => ApplyCalculatedFields(form, record, new ExpressionEvaluationOptions());

    /// <summary>Evaluates calculated fields with the supplied clock and time zone and writes results into the record.</summary>
    public static void ApplyCalculatedFields(FormDefinition form, FieldRecord record, ExpressionEvaluationOptions options)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(options);

        var recordFields = form.Sections.Where(section => !section.Repeatable).SelectMany(section => section.Fields);
        ApplyToScope(recordFields, (record.Values, record.Values), options);

        foreach (var section in form.Sections.Where(section => section.Repeatable))
        {
            foreach (var row in CapturedAnswers.OfRepeatRows(section, record))
            {
                ApplyToScope(section.Fields, (row.Values, row.WithParentAnswers(section, record)), options);
            }
        }
    }

    private static void ApplyToScope(
        IEnumerable<FormField> fields,
        (Dictionary<string, object?> Captured, Dictionary<string, object?> Readable) answers,
        ExpressionEvaluationOptions options)
    {
        foreach (var field in InOrderOfUse(fields.Where(field => !string.IsNullOrWhiteSpace(field.CalculatedExpression))))
        {
            var result = ExpressionEvaluator.EvaluateDetailed(field.CalculatedExpression, answers.Readable, options);

            // A malformed or unresolvable expression must not clobber an existing
            // value with null; only write through results that actually evaluated.
            if (result.Succeeded)
            {
                answers.Captured[field.FieldId] = result.Value;
                answers.Readable[field.FieldId] = result.Value;
            }
        }
    }

    // A calculation comes after the calculations that it reads. Those that read each other keep the order of the form.
    private static List<FormField> InOrderOfUse(IEnumerable<FormField> calculations)
    {
        var waiting = calculations.DistinctBy(field => field.FieldId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(field => field.FieldId, StringComparer.OrdinalIgnoreCase);
        var ordered = new List<FormField>(waiting.Count);
        foreach (var field in waiting.Values.ToList())
        {
            Add(field);
        }

        return ordered;

        void Add(FormField field)
        {
            if (!waiting.Remove(field.FieldId))
            {
                return;
            }

            foreach (var name in ExpressionEvaluator.ReadNames(field.CalculatedExpression!))
            {
                if (waiting.TryGetValue(name, out var read))
                {
                    Add(read);
                }
            }

            ordered.Add(field);
        }
    }
}
