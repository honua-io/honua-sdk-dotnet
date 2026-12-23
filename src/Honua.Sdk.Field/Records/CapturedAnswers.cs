// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms;

namespace Honua.Sdk.Field.Records;

// The answers one set of form fields was asked for: the record itself, or one row of a repeatable section.
internal sealed record CapturedAnswers(
    Dictionary<string, object?> Values,
    IReadOnlyList<FieldMediaAttachment> Media)
{
    public string PathPrefix { get; private init; } = string.Empty;

    public int RowIndex { get; private init; }

    public string? RepeatRowId { get; private init; }

    public static CapturedAnswers OfRecord(FieldRecord record)
        => new(record.Values, record.Media.Where(media => string.IsNullOrWhiteSpace(media.RepeatFieldId)).ToArray());

    public static IEnumerable<CapturedAnswers> OfRepeatRows(FormSection section, FieldRecord record)
    {
        if (!record.Repeats.TryGetValue(section.SectionId, out var rows) || rows is null)
        {
            return [];
        }

        return rows.Select((row, index) => new CapturedAnswers(row.Values, MediaOf(row, section, record))
        {
            PathPrefix = $"{section.SectionId}[{index}].",
            RowIndex = index,
            RepeatRowId = row.RepeatRowId,
        });
    }

    // A field the row leaves blank stays blank even when the record has an answer under the same identifier.
    public Dictionary<string, object?> WithParentAnswers(FormSection section, FieldRecord record)
    {
        var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var field in section.Fields)
        {
            values.Remove(field.FieldId);
        }

        foreach (var (fieldId, value) in Values)
        {
            values[fieldId] = value;
        }

        return values;
    }

    private static FieldMediaAttachment[] MediaOf(FieldRepeatInstance row, FormSection section, FieldRecord record)
        => row.Media
            .Concat(record.Media.Where(media =>
                !string.IsNullOrWhiteSpace(row.RepeatRowId)
                && string.Equals(media.RepeatRowId, row.RepeatRowId, StringComparison.Ordinal)
                && string.Equals(media.RepeatFieldId, section.SectionId, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(media => media.AttachmentId)
            .ToArray();
}
