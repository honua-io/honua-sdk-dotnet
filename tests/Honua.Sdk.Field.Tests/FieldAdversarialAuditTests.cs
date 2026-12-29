// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;
using Xunit;

namespace Honua.Sdk.Field.Tests;

public sealed class FieldAdversarialAuditTests
{
    [Fact]
    public void DuplicateDetector_AntipodalPoints_DoNotMatchAsNaNDuplicates()
    {
        var detector = new DuplicateDetector();
        var existing = new[]
        {
            new FieldRecord
            {
                RecordId = "r1",
                FormId = "f1",
                Location = new FieldGeoPoint(0, 0),
                Values = new Dictionary<string, object?> { ["name"] = "a" },
            },
        };
        var candidate = new FieldRecord
        {
            RecordId = "r2",
            FormId = "f1",
            Location = new FieldGeoPoint(0, 180),
            Values = new Dictionary<string, object?> { ["name"] = "a" },
        };

        var matches = detector.FindPotentialDuplicates(
            existing,
            candidate,
            new DuplicateDetectionOptions { MaxDistanceMeters = 100 });

        Assert.Empty(matches);
    }

    [Fact]
    public void DuplicateDetector_NaNDistanceFromCalculator_DoesNotMatch()
    {
        var detector = new DuplicateDetector(new NaNDistanceCalculator());
        var existing = new[]
        {
            new FieldRecord { RecordId = "r1", FormId = "f1", Values = new Dictionary<string, object?>() },
        };
        var candidate = new FieldRecord { RecordId = "r2", FormId = "f1", Values = new Dictionary<string, object?>() };

        var matches = detector.FindPotentialDuplicates(existing, candidate);

        Assert.Empty(matches);
    }

    [Fact]
    public void PublishedXlsFormExpressions_SetAnswer_HandlesNumericJsonArray()
    {
        var expr = new PublishedXlsFormExpressions(["tags"], ["tags"]);
        using var doc = JsonDocument.Parse("[1, 2]");
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        expr.SetAnswer(values, "tags", doc.RootElement.Clone());

        Assert.Equal("1 2", values["xlsform:tags"]);
    }

    private sealed class NaNDistanceCalculator : IFieldRecordDistanceCalculator
    {
        public double? CalculateDistanceMeters(FieldGeoPoint? left, FieldGeoPoint? right) => double.NaN;
    }
}
