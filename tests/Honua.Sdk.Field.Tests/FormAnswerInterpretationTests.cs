// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Forms.Expressions;
using Honua.Sdk.Field.Records;
using static Honua.Sdk.Field.Tests.FormRuleTestSupport;

namespace Honua.Sdk.Field.Tests;

public sealed class FormAnswerInterpretationTests
{
    public static TheoryData<object> NotANumber => ["1,5", "1,000", "(5)", "NaN", "Infinity", "1e999", "¤5", double.NaN, double.PositiveInfinity];

    [Theory]
    [MemberData(nameof(NotANumber))]
    public void NumericField_RefusesWhatIsNotANumber(object answer)
    {
        var form = FormOf(new FormField { FieldId = "depth", Label = "Depth", Type = FormFieldType.Numeric });

        Assert.Equal("Depth must be numeric.", Assert.Single(FormValidator.Validate(form, Record(("depth", answer))).Errors).Message);
        Assert.Null(ExpressionEvaluator.Evaluate("${depth} * 2", Record(("depth", answer)).Values));
    }

    [Theory]
    [InlineData(" 1.5 ", 1.5)]
    [InlineData("-2", -2)]
    [InlineData("+1e3", 1000)]
    public void NumericText_IsRead(string answer, double number)
        => Assert.Equal(number * 2, ExpressionEvaluator.Evaluate("${depth} * 2", Record(("depth", answer)).Values));

    [Theory]
    [InlineData("esriFieldTypeDate", "2026-12-24T09:30:00Z")]
    [InlineData("esriFieldTypeTimestampOffset", "2026-12-24T09:30:00-10:00")]
    [InlineData("esriFieldTypeDateOnly", "2026-12-24")]
    [InlineData("esriFieldTypeTimeOnly", "09:30:00")]
    [InlineData("esriFieldTypeInteger", 123456789)]
    [InlineData("esriFieldTypeBigInteger", 12345678901)]
    public void SchemaForm_DoesNotLimitTheTextOfDatesAndNumbers(string type, object answer)
        => Assert.Empty(FormValidator.Validate(SchemaForm(type), Record(("f", answer))).Errors);

    [Fact]
    public void SchemaForm_LimitsText()
        => Assert.Single(FormValidator.Validate(SchemaForm("esriFieldTypeString"), Record(("f", "123456789"))).Errors);

    [Fact]
    public void Calculation_IsAppliedAfterTheCalculationsItReads()
    {
        var form = Form(
            Section("summary", false, Calculated("label", "concat(${total}, ' USD')"), Calculated("total", "${subtotal} * 2")),
            Section("detail", false, Calculated("subtotal", "${quantity} * 10")));
        var record = Record(("quantity", 1));
        CalculatedFieldEvaluator.ApplyCalculatedFields(form, record);
        record.Values["quantity"] = 5;

        CalculatedFieldEvaluator.ApplyCalculatedFields(form, record);

        Assert.Equal((50d, 100d, "100 USD"), (record.Values["subtotal"], record.Values["total"], record.Values["label"]));
    }

    [Fact]
    public void CallOfAFunction_DoesNotReadTheFieldWithItsName()
    {
        var form = FormOf(Calculated("raw", "round(${x})"), Calculated("round", "${raw} + 1"));
        var record = Record(("x", 4), ("raw", 1));

        CalculatedFieldEvaluator.ApplyCalculatedFields(form, record);

        Assert.Equal((4d, 5d), (record.Values["raw"], record.Values["round"]));
    }

    [Fact]
    public void CalculationsThatReadEachOther_AreAppliedOnce()
    {
        var form = FormOf(Calculated("a", "${a} + 1"), Calculated("b", "${c} + 1"), Calculated("c", "${b} + 1"));
        var record = Record(("a", 1), ("b", 10), ("c", 20));

        CalculatedFieldEvaluator.ApplyCalculatedFields(form, record);

        Assert.Equal(2d, record.Values["a"]);
        Assert.Equal((12d, 11d), (record.Values["b"], record.Values["c"]));
    }

    [Theory]
    [InlineData(" + ", 1000d)]
    [InlineData(" and ", true)]
    public void LongFlatExpression_IsEvaluated(string operation, object expected)
        => Assert.Equal(expected, ExpressionEvaluator.Evaluate(string.Join(operation, Enumerable.Repeat("1", 1000)), null));

    [Fact]
    public void DuplicateDetector_NeedsEveryMatchFieldToBeEqual()
    {
        var options = new DuplicateDetectionOptions { MatchFieldIds = ["kind", "asset_id"] };
        var candidate = Tree("new", "A-100");

        var duplicates = new DuplicateDetector().FindPotentialDuplicates([Tree("same", "A-100"), Tree("other", "A-200")], candidate, options);

        Assert.Equal("same", Assert.Single(duplicates).RecordId);
    }

    private static FormDefinition SchemaForm(string type) => FieldFormSchemaMapper.CreateForm(new SourceDescriptor
    {
        Id = "layer",
        Protocol = FeatureProtocolIds.GeoServicesFeatureService,
        Schema = new SourceSchema { Fields = [new SourceField { Name = "f", Type = type, Length = 8 }] },
    });

    private static FormField Calculated(string fieldId, string expression)
        => new() { FieldId = fieldId, Label = fieldId, Type = FormFieldType.Calculated, CalculatedExpression = expression };

    private static FieldRecord Tree(string recordId, string assetId) => new()
    {
        RecordId = recordId,
        FormId = "trees",
        Location = new FieldGeoPoint(21.3, -157.8),
        Values = { ["kind"] = "tree", ["asset_id"] = assetId },
    };
}
