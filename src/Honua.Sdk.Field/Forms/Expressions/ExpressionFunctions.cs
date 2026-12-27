// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Forms.Expressions;

/// <summary>
/// Built-in expression function library.
/// </summary>
internal static class ExpressionFunctions
{
    public static object? Invoke(
        string name,
        IReadOnlyList<ExpressionNode> args,
        EvaluationScope scope,
        int depth)
    {
        // if() must control argument evaluation, so it is handled before eager evaluation.
        if (NameEquals(name, "if"))
        {
            if (args.Count != 3)
            {
                throw new ExpressionEvaluationException("if() requires exactly 3 arguments.");
            }

            var condition = EvaluationScope.ToBoolean(args[0].Evaluate(scope, depth));
            return condition ? args[1].Evaluate(scope, depth) : args[2].Evaluate(scope, depth);
        }

        // coalesce() also benefits from lazy evaluation.
        if (NameEquals(name, "coalesce"))
        {
            foreach (var arg in args)
            {
                var value = arg.Evaluate(scope, depth);
                if (FieldValue.Canonical(value) is not (null or ""))
                {
                    return value;
                }
            }

            return null;
        }

        var values = new object?[args.Count];
        for (var i = 0; i < args.Count; i++)
        {
            values[i] = args[i].Evaluate(scope, depth);
        }

        return name.ToUpperInvariant() switch
        {
            "CONCAT" => Concat(values),
            "SUM" => (object?)values.Sum(value => scope.TryToNumber(value, out var number) ? number : 0),
            "MIN" => Aggregate(scope, values, Math.Min),
            "MAX" => Aggregate(scope, values, Math.Max),
            "ROUND" => Round(scope, values),
            "FLOOR" => UnaryMath(scope, values, Math.Floor),
            "CEIL" or "CEILING" => UnaryMath(scope, values, Math.Ceiling),
            "ABS" => UnaryMath(scope, values, Math.Abs),
            "LEN" or "STRING-LENGTH" or "LENGTH" => StringLength(values),
            "UPPER" => Transform(values, static s => s.ToUpperInvariant()),
#pragma warning disable CA1308 // lower() intentionally lower-cases its argument.
            "LOWER" => Transform(values, static s => s.ToLowerInvariant()),
#pragma warning restore CA1308
            "TRIM" => Transform(values, static s => s.Trim()),
            "CONTAINS" => Contains(values),
            "SELECTED" => Selected(values),
            "NUMBER" => ToNumberOrNull(scope, values),
            "STRING" => values.Length >= 1 ? FieldValue.Text(values[0]) : string.Empty,
            "TODAY" => scope.Today,
            "NOW" => scope.Now,
            "DATE-DIFF-DAYS" or "DATEDIFFDAYS" => values.Length < 2 ? null : scope.DaysBetween(values[0], values[1]),
            "ADD-DAYS" or "ADDDAYS" => values.Length < 2 ? null : scope.AddDays(values[0], values[1]),
            _ => throw new ExpressionEvaluationException($"Unknown function '{name}'."),
        };
    }

    private static bool NameEquals(string name, string candidate)
        => string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase);

    private static string Concat(object?[] values)
        => string.Concat(values.Select(FieldValue.Text));

    private static double? Aggregate(EvaluationScope scope, object?[] values, Func<double, double, double> op)
    {
        double? acc = null;
        foreach (var value in values)
        {
            if (scope.TryToNumber(value, out var number))
            {
                acc = acc is null ? number : op(acc.Value, number);
            }
        }

        return acc;
    }

    private static double? Round(EvaluationScope scope, object?[] values)
    {
        if (values.Length == 0 || !scope.TryToNumber(values[0], out var x))
        {
            return null;
        }

        var digits = 0;
        if (values.Length >= 2 && scope.TryToNumber(values[1], out var d))
        {
            digits = double.IsFinite(d)
                ? (int)Math.Clamp(d, 0d, 15d)
                : double.IsPositiveInfinity(d) ? 15 : 0;
        }

        return Math.Round(x, digits, MidpointRounding.AwayFromZero);
    }

    private static double? UnaryMath(EvaluationScope scope, object?[] values, Func<double, double> op)
    {
        if (values.Length == 0 || !scope.TryToNumber(values[0], out var x))
        {
            return null;
        }

        return op(x);
    }

    private static double StringLength(object?[] values)
        => values.Length == 0 ? 0d : FieldValue.Text(values[0]).Length;

    private static string? Transform(object?[] values, Func<string, string> op)
        => values.Length == 0 ? null : op(FieldValue.Text(values[0]));

    private static bool Contains(object?[] values)
    {
        if (values.Length < 2)
        {
            return false;
        }

        return FieldValue.Text(values[0])
            .Contains(FieldValue.Text(values[1]), StringComparison.Ordinal);
    }

    private static bool Selected(object?[] values)
    {
        if (values.Length != 2)
        {
            throw new ExpressionEvaluationException("selected() requires exactly 2 arguments.");
        }

        if (FieldValue.Canonical(values[1]) is not string { Length: > 0 } choice || choice.Any(char.IsWhiteSpace))
        {
            return false;
        }

        return FieldValue.Canonical(values[0]) switch
        {
            string text => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(choice, StringComparer.Ordinal),
            IReadOnlyList<object?> choices => choices.Contains(choice),
            _ => false,
        };
    }

    private static double? ToNumberOrNull(EvaluationScope scope, object?[] values)
        => values.Length >= 1 && scope.TryToNumber(values[0], out var d) ? d : null;
}
