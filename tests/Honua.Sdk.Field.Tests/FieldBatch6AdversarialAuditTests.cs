// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Forms.Expressions;
using Honua.Sdk.Field.Migration;
using Honua.Sdk.Field.Records;
using Xunit;

namespace Honua.Sdk.Field.Tests;

public sealed class FieldBatch6AdversarialAuditTests
{
    [Fact]
    public void Round_WithHugeDigitsArgument_ClampsToFifteenInsteadOfZero()
    {
        var result = ExpressionEvaluator.EvaluateDetailed("round(1.2345678901234567, 1e20)", new Dictionary<string, object?>());

        Assert.True(result.Succeeded);
        Assert.Equal(Math.Round(1.2345678901234567, 15, MidpointRounding.AwayFromZero), (double)result.Value!);
    }

    [Fact]
    public void OverflowingNumericLiteral_FailsEvaluationInsteadOfBecomingInfinity()
    {
        var result = ExpressionEvaluator.EvaluateDetailed("1e309 > 0", new Dictionary<string, object?>());

        Assert.False(result.Succeeded);
    }

    [Fact]
    public void ApplyCalculatedFields_PreservesDependencyOrderAcrossChain()
    {
        var fields = new List<FormField>();
        for (var i = 0; i < 200; i++)
        {
            fields.Add(new FormField
            {
                FieldId = $"f{i}",
                Label = $"F{i}",
                Type = FormFieldType.Numeric,
                CalculatedExpression = i == 0 ? "1" : $"${{f{i - 1}}} + 1",
            });
        }

        fields.Reverse();
        var form = new FormDefinition
        {
            FormId = "chain",
            Name = "Chain",
            Sections = [new FormSection { SectionId = "s", Label = "S", Fields = fields }],
        };
        var record = new FieldRecord { RecordId = "r1", FormId = "chain", Values = new(StringComparer.OrdinalIgnoreCase) };

        CalculatedFieldEvaluator.ApplyCalculatedFields(form, record);

        Assert.Equal(200d, record.Values["f199"]);
    }

    [Fact]
    public void ImportCsvRecords_StandaloneCarriageReturn_SplitsRows()
    {
        var form = new FormDefinition
        {
            FormId = "notes",
            Name = "Notes",
            Sections =
            [
                new FormSection
                {
                    SectionId = "s",
                    Label = "S",
                    Fields = [new FormField { FieldId = "title", Label = "Title", Type = FormFieldType.Text }],
                },
            ],
        };

        var migrated = FulcrumImporter.ImportCsvRecords(form, "title\ralpha\rbeta");

        Assert.Equal(2, migrated.Records.Count);
        Assert.Equal("alpha", migrated.Records[0].Values["title"]);
        Assert.Equal("beta", migrated.Records[1].Values["title"]);
    }
}
