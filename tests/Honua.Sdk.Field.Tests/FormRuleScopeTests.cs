// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;
using static Honua.Sdk.Field.Tests.FormRuleTestSupport;

namespace Honua.Sdk.Field.Tests;

public sealed class FormRuleScopeTests
{
    private static readonly FormField Species = new()
    {
        FieldId = "species",
        Label = "Species",
        Required = true,
        RelevanceExpression = "${mode} = 'full'",
    };

    [Theory]
    [InlineData("full", false)]
    [InlineData("quick", true)]
    public void RepeatRowRule_ReadsTheParentAnswer(string mode, bool isValid)
    {
        var form = Form(Section("main", false, Text("mode")), Section("trees", true, Species));
        var record = WithRows(Record(("mode", mode)), new FieldRepeatInstance());

        Assert.Equal(isValid, FormValidator.Validate(form, record).IsValid);
        Assert.Equal(isValid, FormValidator.Validate(form, Reload(record)).IsValid);
    }

    [Fact]
    public void RepeatRowRules_ReadParentAnswersInEveryRuleKind()
    {
        var byComparison = Species with
        {
            FieldId = "height",
            RelevanceExpression = null,
            VisibilityRule = new FieldVisibilityRule { DependsOnFieldId = "mode", MatchValue = "full" },
        };
        var constrained = Text("girth") with { Validation = new FieldValidationRule { ConstraintExpression = ". <= ${limit}" } };
        var form = Form(Section("trees", true, byComparison, constrained), Section("main", false, Text("mode"), Text("limit")));
        var record = WithRows(
            Record(("mode", "full"), ("limit", 5)),
            new FieldRepeatInstance { Values = { ["height"] = 3, ["girth"] = 4 } },
            new FieldRepeatInstance { Values = { ["girth"] = 6 } });

        Assert.Equal(["trees[1].height", "trees[1].girth"], FormValidator.Validate(form, record).Errors.Select(error => error.FieldId));
    }

    [Fact]
    public void RepeatRowRule_BlankRowField_DoesNotReadTheParentAnswerOfTheSameName()
    {
        var note = Text("note") with { Required = true };
        var reason = Text("reason") with { Required = true, RelevanceExpression = "${note} = 'x'" };
        var form = Form(Section("main", false, Text("note")), Section("trees", true, note, reason));
        var record = WithRows(Record(("note", "x")), new FieldRepeatInstance());

        Assert.Equal("trees[0].note", Assert.Single(FormValidator.Validate(form, record).Errors).FieldId);
    }

    [Fact]
    public void RepeatRowCalculation_ReadsParentAnswersAndEarlierRowCalculations()
    {
        var form = Form(
            Section("trees", true, Calculated("area", "${width} * ${length}"), Calculated("cost", "${area} * ${rate}")),
            Section("main", false, Text("length"), Calculated("rate", "${length} + 1")));
        var record = WithRows(Record(("length", 2)), new FieldRepeatInstance { Values = { ["width"] = 5 } });

        CalculatedFieldEvaluator.ApplyCalculatedFields(form, record);

        var row = record.Repeats["trees"][0].Values;
        Assert.Equal(30d, row["cost"]);
        Assert.Equal(["area", "cost", "width"], row.Keys.Order());
    }

    [Theory]
    [InlineData("${mode} = = 'full'")]
    [InlineData("unknown(${mode})")]
    public void MalformedRelevance_IsReportedAndTheRequiredFieldIsStillChecked(string rule)
    {
        var form = FormOf(Species with { RelevanceExpression = rule });

        var messages = FormValidator.Validate(form, Record()).Errors.Select(error => error.Message).ToArray();

        Assert.Equal(2, messages.Length);
        Assert.Contains("relevance rule that cannot be evaluated", messages[0], StringComparison.Ordinal);
        Assert.Equal("Species is required.", messages[1]);
    }

    [Theory]
    [InlineData("ok")]
    [InlineData(null)]
    public void MalformedConstraint_IsReportedAsABrokenRule(string? answer)
    {
        var form = FormOf(Text("note") with { Validation = new FieldValidationRule { ConstraintExpression = ". >", ConstraintMessage = "Too low." } });

        var error = Assert.Single(FormValidator.Validate(form, Record(("note", answer))).Errors);

        Assert.Contains("constraint that cannot be evaluated", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MalformedCalculation_IsReportedWithTheRowPath()
    {
        var form = Form(Section("trees", true, Calculated("area", "${width} *")));

        var error = Assert.Single(FormValidator.Validate(form, WithRows(Record(), new FieldRepeatInstance())).Errors);

        Assert.Equal("trees[0].area", error.FieldId);
        Assert.Contains("calculation that cannot be evaluated", error.Message, StringComparison.Ordinal);
    }

    private static FormField Text(string fieldId) => new() { FieldId = fieldId, Label = fieldId };

    private static FormField Calculated(string fieldId, string expression)
        => new() { FieldId = fieldId, Label = fieldId, Type = FormFieldType.Calculated, CalculatedExpression = expression };

    private static FieldRecord WithRows(FieldRecord record, params FieldRepeatInstance[] rows)
    {
        record.Repeats["trees"] = [.. rows];
        return record;
    }
}
