// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms.Expressions;
using Xunit;

namespace Honua.Sdk.Field.Tests.Fuzz;

#pragma warning disable CA5394 // Deterministic seeded regression tests.
public sealed class ParserFuzzRegressionTests
{
    private const int Seed = 20261226;

    [Theory]
    [InlineData("1e9999")]
    [InlineData("-1e9999")]
    [InlineData("1e308 + 1e308")]
    [InlineData("-1e308 - 1e308")]
    [InlineData("1e308 * 10")]
    [InlineData("1 / 1e-320")]
    public void NonFiniteLiteralsAndArithmetic_FailCleanly(string expression)
    {
        var result = ExpressionEvaluator.EvaluateDetailed(expression, null);
        Assert.False(result.Succeeded);
        Assert.Null(result.Value);
    }

    [Fact]
    public void NumberFunction_OverflowString_ReturnsNull()
    {
        var result = ExpressionEvaluator.EvaluateDetailed("number('1e9999')", null);
        Assert.True(result.Succeeded);
        Assert.Null(result.Value);
    }

    [Fact]
    public void SeededFuzzSweep_NeverProducesNonFiniteDoubleOrUnhandledException()
    {
        var rng = new Random(Seed);
        var context = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["a"] = 10,
            ["big"] = 1e308,
            ["tiny"] = 1e-324,
            ["nan"] = double.NaN,
            ["inf"] = double.PositiveInfinity,
        };
        string[] seeds =
        [
            "1e9999",
            "1e308 + 1e308",
            "-1e308 - 1e308",
            "number('1e9999')",
            "round(${big}, ${big})",
            "if(true, ${a}, 2)",
            "sum(1, 2, ${big})",
        ];

        for (var i = 0; i < 2_000; i++)
        {
            var expr = Mutate(rng, seeds[rng.Next(seeds.Length)]);
            var result = ExpressionEvaluator.EvaluateDetailed(expr, context);
            if (result.Succeeded && result.Value is double d)
            {
                Assert.True(double.IsFinite(d), $"Non-finite result {d} for '{expr}'.");
            }
        }
    }

    private static string Mutate(Random rng, string s)
    {
        const string alphabet = "0123456789+-*/%().,'${}=!<> &|eE";
        var chars = s.ToCharArray().ToList();
        var ops = rng.Next(1, 4);
        for (var op = 0; op < ops; op++)
        {
            switch (rng.Next(3))
            {
                case 0 when chars.Count > 0: chars.RemoveAt(rng.Next(chars.Count)); break;
                case 1: chars.Insert(rng.Next(chars.Count + 1), alphabet[rng.Next(alphabet.Length)]); break;
                case 2 when chars.Count > 0: chars[rng.Next(chars.Count)] = alphabet[rng.Next(alphabet.Length)]; break;
            }
        }

        return new string(chars.ToArray());
    }
}
