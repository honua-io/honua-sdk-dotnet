// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Nodes;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Forms.Expressions;
using Honua.Sdk.Field.Records;
using static Honua.Sdk.Field.Tests.FormRuleTestSupport;

namespace Honua.Sdk.Field.Tests;

public sealed class FormValidatorReloadTests
{
    private static readonly string[] Constraints =
    [
        ". = true", ". = false", "not .", ". = 3", ". = 0.1", ". = 12.5", "number(.) > 1", ". + 1 = 4", "round(., 1) = 12.5",
        ". = '2026-03-10'", ". <= today()", ". >= today()", ". <= '2026-03-10T12:00:00'", "date-diff-days('2026-03-20', .) = 10",
        "string(add-days(., 1)) = '2026-03-11'", ". - '2026-03-01' > 0", ". >= '08:00'", ". <= '17:00'", ". = '17:00'",
        "len(.) > 10", "contains(., 'Hilo')", "selected(., 'b')", ". = 'a'", "coalesce(., 'none') = 'none'", "string(.) = ''",
        "$ANSWER = .",
    ];

    private static readonly string[] Patterns = ["^true$", "^True$", @"^\d{4}-\d\d-\d\d$", "^a b$", "Hilo", @"^12\.50$"];

    private static readonly Dictionary<FormFieldType, object?[]> AnswersByType = new()
    {
        [FormFieldType.Text] = ["Kīlauea", "2026-03-10", "", null],
        [FormFieldType.Numeric] = [3, 12.5, 12.50m, 0.1f, 9007199254740993L, -4],
        [FormFieldType.Date] = [new DateOnly(2026, 3, 10), new DateOnly(2999, 1, 1)],
        [FormFieldType.Time] = [new TimeOnly(17, 0), new TimeOnly(7, 30, 15, 250)],
        [FormFieldType.DateTime] =
        [
            new DateTimeOffset(2026, 3, 10, 23, 0, 0, TimeSpan.FromHours(-10)),
            new DateTime(2026, 3, 10, 9, 0, 0, DateTimeKind.Unspecified),
            new DateTime(2026, 3, 10, 9, 0, 0, 5, DateTimeKind.Utc),
            new DateTime(2026, 3, 10, 9, 0, 0, DateTimeKind.Local),
        ],
        [FormFieldType.YesNo] = [true, false],
        [FormFieldType.SingleChoice] = ["a"],
        [FormFieldType.MultipleChoice] = [new Dictionary<string, string> { ["a"] = "b" }, JsonNode.Parse("""["a","b"]"""), new[] { "a", "b" }, new List<string> { "b" }, Array.Empty<string>(), new List<object> { "a", 2 }],
        [FormFieldType.Classification] = ["a"],
        [FormFieldType.Address] = [new FieldAddressValue { Formatted = "1 Bay St, Hilo", Lines = ["1 Bay St"], Locality = "Hilo" }],
        [FormFieldType.Hyperlink] = ["https://example.com/a", new Uri("https://example.com/a%20b"), "nope"],
        [FormFieldType.RecordLink] = [new FieldRecordLinkValue { RecordId = "r9", Label = "Hilo pier" }],
        [FormFieldType.Calculated] = [4.0, "a", true],
        [FormFieldType.Photo] = [null],
        [FormFieldType.Video] = [null],
        [FormFieldType.Audio] = [null],
        [FormFieldType.Signature] = [null],
        [FormFieldType.Sketch] = [null],
        [FormFieldType.File] = [null],
        [FormFieldType.Barcode] = [new FieldBarcodeValue { Value = "HI-3", ScannedAtUtc = new DateTimeOffset(2026, 3, 10, 1, 2, 3, TimeSpan.Zero) }],
        [FormFieldType.Location] = [new FieldGeoPoint(19.72, -155.08), new Dictionary<string, object?> { ["Latitude"] = 19.72, ["Note"] = null }, new Dictionary<string, string> { ["Note"] = "pier" }, new Dictionary<string, int>(), JsonNode.Parse("""{"Note":"pier","Depth":3}""")],
        [FormFieldType.GeoShape] = [new List<FieldGeoPoint> { new(19.7, -155.1), new(19.8, -155.0, 3) }],
        [FormFieldType.GeoTrace] = [new[] { new FieldGeoPoint(19.7, -155.1) }, Array.Empty<FieldGeoPoint>()],
    };

    public static TheoryData<FormFieldType> FieldTypes => new(Enum.GetValues<FormFieldType>());

    [Theory]
    [MemberData(nameof(FieldTypes))]
    public void Validate_GivesTheSameErrorsBeforeAndAfterReload(FormFieldType type)
    {
        foreach (var answer in AnswersByType[type])
        {
            var record = Record(("answer", answer));
            record.Media.Add(new FieldMediaAttachment { AttachmentId = "m1", FieldId = "answer", FileName = "m1.bin" });

            foreach (var field in FieldsExercisingEveryRule(type))
            {
                var form = FormOf(field, Dependent("equals", new FieldVisibilityRule { DependsOnFieldId = "answer", MatchValue = answer }));
                var expected = FormValidator.Validate(form, record).Errors;

                Assert.Equal(expected, FormValidator.Validate(form, Reload(record)).Errors);
                Assert.Equal(expected, FormValidator.Validate(form, Reload(record, JsonSerializerOptions.Web)).Errors);
            }
        }
    }

    [Fact]
    public void Validate_ReloadedFalse_DoesNotSatisfyARuleThatNeedsTrue()
    {
        var form = FormOf(
            new FormField { FieldId = "damaged", Label = "Damaged", Type = FormFieldType.YesNo },
            new FormField { FieldId = "description", Label = "Description", Required = true, RelevanceExpression = "${damaged} = true" });

        Assert.True(FormValidator.Validate(form, Reload(Record(("damaged", false)))).IsValid);
        Assert.Equal("Description is required.", Assert.Single(FormValidator.Validate(form, Reload(Record(("damaged", true)))).Errors).Message);
    }

    [Fact]
    public void Reload_KeepsFieldAndSectionIdentifiersCaseInsensitive()
    {
        var record = Record(("Damaged", true));
        record.Repeats["Trees"] = [new FieldRepeatInstance { Values = { ["Species"] = "koa" } }];

        var reloaded = Reload(record);

        Assert.True(reloaded.Values.ContainsKey("damaged"));
        Assert.True(reloaded.Repeats["trees"][0].Values.ContainsKey("species"));
    }

    [Theory]
    [InlineData("date-diff-days(${inspected}, '2026-03-01')", 9d)]
    [InlineData("${count} + 1", 4d)]
    [InlineData("if(${damaged}, 1, 0)", 0d)]
    public void ApplyCalculatedFields_ReloadedAnswers_CalculatesTheSameValue(string calculation, double expected)
    {
        var form = FormOf(new FormField { FieldId = "result", Label = "Result", Type = FormFieldType.Calculated, CalculatedExpression = calculation });
        var record = Reload(Record(("inspected", new DateOnly(2026, 3, 10)), ("count", 3), ("damaged", false)));

        CalculatedFieldEvaluator.ApplyCalculatedFields(form, record);

        Assert.Equal(expected, record.Values["result"]);
    }

    [Fact]
    public void Evaluate_ReloadedNull_IsNull()
    {
        var record = Reload(Record(("note", null)));

        Assert.Null(ExpressionEvaluator.Evaluate("${note}", record.Values));
        Assert.Equal("none", ExpressionEvaluator.Evaluate("coalesce(${note}, 'none')", record.Values));
        Assert.True(ExpressionEvaluator.EvaluateBoolean("${note} = null", record.Values));
    }

    private static IEnumerable<FormField> FieldsExercisingEveryRule(FormFieldType type)
    {
        var rules = Constraints.Select(constraint => new FieldValidationRule { ConstraintExpression = constraint })
            .Concat(Patterns.Select(pattern => new FieldValidationRule { RegexPattern = pattern }))
            .Append(new FieldValidationRule { MinLength = 5, MaxLength = 12, MinNumericValue = 0, MaxNumericValue = 10 });
        return rules.Select(rule => new FormField
        {
            FieldId = "answer",
            Label = "Answer",
            Type = type,
            Required = true,
            Choices = type is FormFieldType.SingleChoice or FormFieldType.MultipleChoice
                ? [new FieldChoice { Value = "a" }, new FieldChoice { Value = "b" }]
                : [],
            Validation = rule,
        });
    }

    private static FormField Dependent(string fieldId, FieldVisibilityRule rule)
        => new() { FieldId = fieldId, Label = fieldId, Required = true, VisibilityRule = rule };
}
