// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Forms.Expressions;
using static Honua.Sdk.Field.Tests.FormRuleTestSupport;

namespace Honua.Sdk.Field.Tests;

public sealed class UnansweredFieldRuleTests
{
    [Theory]
    [InlineData("${crew} != ''", false)]
    [InlineData("${crew} = ''", true)]
    [InlineData("'' = ${crew}", true)]
    [InlineData("${crew} != null", false)]
    [InlineData("${crew} != 'North'", true)]
    [InlineData("${crew} = 0", false)]
    [InlineData("if(${crew} = '', true, false)", true)]
    public void NoAnswer_EqualsAnEmptyText(string expression, bool expected)
    {
        Assert.Equal(expected, ExpressionEvaluator.EvaluateBoolean(expression, Record().Values));
        Assert.Equal(expected, ExpressionEvaluator.EvaluateBoolean(expression, Record(("crew", null)).Values));
        Assert.Equal(expected, ExpressionEvaluator.EvaluateBoolean(expression, Record(("crew", "")).Values));
    }

    [Theory]
    [InlineData(ComparisonOperator.Equals, "x", false)]
    [InlineData(ComparisonOperator.NotEquals, "x", true)]
    [InlineData(ComparisonOperator.Equals, "", true)]
    [InlineData(ComparisonOperator.NotEquals, "", false)]
    [InlineData(ComparisonOperator.LessThan, 5, false)]
    public void VisibilityRule_TreatsAMissingAnswerLikeANullOne(ComparisonOperator comparison, object value, bool isVisible)
    {
        var form = FormOf(Text("a"), Text("b") with
        {
            Required = true,
            VisibilityRule = new FieldVisibilityRule { DependsOnFieldId = "a", Operator = comparison, MatchValue = value },
        });

        Assert.Equal(isVisible, !FormValidator.Validate(form, Record()).IsValid);
        Assert.Equal(isVisible, !FormValidator.Validate(form, Record(("a", null))).IsValid);
    }

    private static FormField Text(string fieldId) => new() { FieldId = fieldId, Label = fieldId };
}
