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
