// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Forms.Expressions;
using static Honua.Sdk.Field.Tests.FormRuleTestSupport;

namespace Honua.Sdk.Field.Tests;

public sealed class FormRuleClockTests
{
    private static readonly TimeZoneInfo Hawaii = TimeZoneInfo.CreateCustomTimeZone("UTC-10", TimeSpan.FromHours(-10), "UTC-10", "UTC-10");
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private static readonly ExpressionEvaluationOptions LateEveningInHawaii = At("2026-03-10T23:00:00-10:00", Hawaii);

    [Theory]
    [InlineData(". = today()", 9, false)]
    [InlineData(". = today()", 10, true)]
    [InlineData(". = today()", 11, false)]
    [InlineData(". <= today()", 10, true)]
    [InlineData(". <= today()", 11, false)]
    [InlineData(". >= today()", 9, false)]
    [InlineData(". >= today()", 10, true)]
    [InlineData(". < add-days(today(), 1)", 10, true)]
    [InlineData("date-diff-days(today(), .) = 1", 9, true)]
    public void Today_IsTheLocalDate(string constraint, int day, bool isValid)
    {
        var form = FormOf(new FormField
        {
            FieldId = "inspected",
            Label = "Inspected",
            Type = FormFieldType.Date,
            Validation = new FieldValidationRule { ConstraintExpression = constraint },
        });
        var record = Record(("inspected", new DateOnly(2026, 3, day)));

        Assert.Equal(isValid, FormValidator.Validate(form, record, LateEveningInHawaii).IsValid);
        Assert.Equal(isValid, FormValidator.Validate(form, Reload(record), LateEveningInHawaii).IsValid);
    }

    [Fact]
    public void Today_WithoutATimeZone_UsesTheClocksTimeZone()
    {
        var options = new ExpressionEvaluationOptions { TimeProvider = new FixedClock("2026-03-10T23:00:00-10:00", Hawaii) };

        Assert.Equal(new DateOnly(2026, 3, 10), Evaluate("today()", options));
        Assert.Equal(DateTimeOffset.Parse("2026-03-11T09:00:00Z"), Evaluate("now()", options));
    }

    [Fact]
    public void CalculatedToday_IsAValidDateAnswer()
    {
        var form = FormOf(new FormField { FieldId = "visited", Label = "Visited", Type = FormFieldType.Date, CalculatedExpression = "today()" });
        var record = Record();

        CalculatedFieldEvaluator.ApplyCalculatedFields(form, record, LateEveningInHawaii);

        Assert.Equal(new DateOnly(2026, 3, 10), record.Values["visited"]);
        Assert.True(FormValidator.Validate(form, record, LateEveningInHawaii).IsValid);
    }

    [Theory]
    [InlineData("'2026-03-10T23:30' > now()", true)]
    [InlineData("'2026-03-10T22:30' > now()", false)]
    [InlineData("'2026-03-11T10:00:00Z' > now()", true)]
    [InlineData("'2026-03-10T13:00:00-10:00' = '2026-03-10T23:00:00Z'", true)]
    [InlineData("'2026-03-10T09:00:00Z' < '2026-03-10T00:30:00-10:00'", true)]
    [InlineData("'03/10/2026' = today()", true)]
    [InlineData("'9.5' < '10'", true)]
    [InlineData("'route 2026-03-10' = '2026-03-10'", false)]
    [InlineData("'17:00:00' <= '17:00'", true)]
    [InlineData("'0001-01-01' < today()", true)]
    [InlineData("'7:30' < '17:00'", true)]
    [InlineData("'2026-03-10 23:30:00-10:00' = '2026-03-11 09:30:00Z'", true)]
    [InlineData("'2026-03-10' + 1 = '2026-03-101'", true)]
    public void Comparison_UsesTheMomentNotTheText(string expression, bool expected)
        => Assert.Equal(expected, Evaluate(expression, LateEveningInHawaii));

    public static TheoryData<object, ComparisonOperator, object, bool> DateRules => new()
    {
        { new DateOnly(2026, 3, 10), ComparisonOperator.GreaterThan, "2026-03-09", true },
        { new DateOnly(2026, 3, 10), ComparisonOperator.GreaterThan, "2026-03-10", false },
        { new DateOnly(2026, 3, 10), ComparisonOperator.LessThan, new DateOnly(2026, 3, 11), true },
        { new DateOnly(2026, 3, 10), ComparisonOperator.LessThan, "2026-03-09", false },
        { new DateOnly(2026, 3, 10), ComparisonOperator.Equals, "2026-03-10T00:00:00", true },
        { new DateOnly(2026, 3, 10), ComparisonOperator.NotEquals, "2026-03-10T00:00:00", false },
        { new DateTimeOffset(2026, 3, 10, 9, 0, 0, TimeSpan.Zero), ComparisonOperator.LessThan, "2026-03-10T00:00:00", true },
        { new DateTimeOffset(2026, 3, 10, 11, 0, 0, TimeSpan.Zero), ComparisonOperator.GreaterThan, "2026-03-10T00:00:00", true },
        { new TimeOnly(9, 0), ComparisonOperator.LessThan, "17:00", true },
        { "12/31/2025", ComparisonOperator.LessThan, "1/2/2026", true },
        { 12.5, ComparisonOperator.GreaterThan, 3, true },
        { "9.5", ComparisonOperator.LessThan, "10", true },
        { "koa", ComparisonOperator.GreaterThan, "2026-03-10", false },
        { "1/2", ComparisonOperator.LessThan, "2026-03-10", false },
        { "May 1", ComparisonOperator.LessThan, "9999-03-10", false },
        { "1-2 9:00", ComparisonOperator.LessThan, "9999-03-10", false },
        { "1/May 9:00:00.5000", ComparisonOperator.LessThan, "9999-03-10", false },
        { "1/2Z", ComparisonOperator.LessThan, "9999-03-10", false },
        { "1/2 09:00-1000", ComparisonOperator.LessThan, "9999-03-10", false },
        { "03-10-2026", ComparisonOperator.LessThan, "9999-03-10", true },
        { "1/2/26", ComparisonOperator.LessThan, "9999-03-10", true },
        { "Tue, 10 Mar 2026 09:00:00 GMT", ComparisonOperator.LessThan, "2026-03-11", true },
    };

    [Theory]
    [MemberData(nameof(DateRules))]
    public void VisibilityRule_ComparesDates(object answer, ComparisonOperator comparison, object matchValue, bool isVisible)
    {
        var form = FormOf(new FormField
        {
            FieldId = "follow_up",
            Label = "Follow up",
            Required = true,
            VisibilityRule = new FieldVisibilityRule { DependsOnFieldId = "answer", Operator = comparison, MatchValue = matchValue },
        });
        var record = Record(("answer", answer));

        Assert.Equal(isVisible, !FormValidator.Validate(form, record, LateEveningInHawaii).IsValid);
        Assert.Equal(isVisible, !FormValidator.Validate(form, Reload(record), LateEveningInHawaii).IsValid);
    }

    [Theory]
    [InlineData("'12/31/2025' < '1/2/2026'", true)]
    [InlineData("'1/2/2026' = '01/02/2026'", true)]
    [InlineData("'31 Dec 2025' < '2 Jan 2026'", true)]
    [InlineData("'December 31, 2025' < 'April 2, 2026'", true)]
    [InlineData("'2025/12/31' < '1/2/2026'", true)]
    [InlineData("'1/2/2026 9:00' < '1/2/2026 10:00 AM'", true)]
    [InlineData("'1/2' = '01/02'", false)]
    [InlineData("'May' = 'may'", false)]
    [InlineData("'1-2' = '01-02'", false)]
    public void Comparison_OfTwoWrittenDates_UsesTheMomentAndLeavesOtherTextAlone(string expression, bool expected)
        => Assert.Equal(expected, Evaluate(expression, LateEveningInHawaii));

    [Fact]
    public void WholeDays_AreNotShiftedByDaylightSaving()
    {
        var options = At("2026-03-20T12:00:00-04:00", NewYork);

        Assert.Equal(19d, Evaluate("date-diff-days(today(), '2026-03-01')", options));
        Assert.Equal(new DateOnly(2026, 3, 31), Evaluate("add-days('2026-03-01', 30)", options));
        Assert.Equal(30d, Evaluate("date-diff-days('2026-11-20', '2026-10-21')", options));
        Assert.Equal(DateTimeOffset.Parse("2026-03-10T09:00:00-04:00"), Evaluate("add-days('2026-03-07T09:00:00', 3)", options));
    }

    [Fact]
    public void AddDays_BeyondTheCalendar_IsReportedInsteadOfThrown()
    {
        var result = ExpressionEvaluator.EvaluateDetailed("add-days(today(), 99999999)", null, LateEveningInHawaii);

        Assert.False(result.Succeeded);
        Assert.Contains("add-days", result.Diagnostic, StringComparison.Ordinal);
    }

    private static object? Evaluate(string expression, ExpressionEvaluationOptions options)
        => ExpressionEvaluator.EvaluateDetailed(expression, null, options).Value;

    private static ExpressionEvaluationOptions At(string now, TimeZoneInfo timeZone)
        => new() { TimeProvider = new FixedClock(now, TimeZoneInfo.Utc), TimeZone = timeZone };

    private sealed class FixedClock(string now, TimeZoneInfo localTimeZone) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => localTimeZone;

        public override DateTimeOffset GetUtcNow() => DateTimeOffset.Parse(now).ToUniversalTime();
    }
}
