// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Export;

internal sealed record ExportRow(FieldRecord Record, CapturedAnswers Answers);

internal sealed record TableColumn(string Name, Func<ExportRow, object?> Value)
{
    public string Source { get; init; } = Name;

    public static readonly TableColumn RecordId = new("record_id", row => row.Record.RecordId);
    public static readonly TableColumn Status = new("status", row => row.Record.Status.ToString());
    public static readonly TableColumn Latitude = new("latitude", row => row.Record.Location?.Latitude);
    public static readonly TableColumn Longitude = new("longitude", row => row.Record.Location?.Longitude);
    public static readonly TableColumn RowIndex = new("row_index", row => row.Answers.RowIndex);
    public static readonly TableColumn RepeatRowId = new("row_id", row => row.Answers.RepeatRowId);

    public static TableColumn Of(FormField field, string? header = null)
        => new(header ?? field.FieldId, row => ExportValue.Cell(row.Answers, field)) { Source = field.FieldId };
}

internal sealed record ExportTable(IReadOnlyList<TableColumn> Columns, IEnumerable<ExportRow> Rows)
{
    public string? SectionId { get; init; }

    public string PathPrefix => SectionId is null ? string.Empty : $"{SectionId}.";

    public ExportTable WithDistinctNames(List<ExportWarning> warnings)
    {
        var names = ExportValue.DistinctNames(
            Columns.Select(column => column.Name).ToList(),
            (name, message) => warnings.Add(new ExportWarning(null, PathPrefix + name, message)));
        return this with { Columns = Columns.Zip(names, (column, name) => column with { Name = name }).ToList() };
    }
}

internal sealed class ExportSource
{
    private readonly List<FieldRecord> _records;

    public ExportSource(FormDefinition form, IEnumerable<FieldRecord> records)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(records);

        RecordFields = form.Sections.Where(section => !section.Repeatable).SelectMany(section => section.Fields).ToList();
        RepeatSections = form.Sections.Where(section => section.Repeatable).ToList();
        _records = records.ToList();
        Rows = _records.Select(record => new ExportRow(record, CapturedAnswers.OfRecord(record, RecordFields))).ToList();
    }

    public IReadOnlyList<FormField> RecordFields { get; }

    public IReadOnlyList<FormSection> RepeatSections { get; }

    public IReadOnlyList<ExportRow> Rows { get; }

    public ExportTable RecordTable(params TableColumn[] keyColumns)
        => new([.. keyColumns, .. RecordFields.Select(field => TableColumn.Of(field))], Rows);

    public ExportTable ChildTable(FormSection section)
        => new(
            [TableColumn.RecordId, TableColumn.RowIndex, TableColumn.RepeatRowId, .. section.Fields.Select(field => TableColumn.Of(field))],
            RowsOf(section))
        {
            SectionId = section.SectionId,
        };

    public IEnumerable<ExportRow> RowsOf(FormSection section)
        => _records.SelectMany(record => CapturedAnswers.OfRepeatRows(section, record).Select(answers => new ExportRow(record, answers)));

    public List<ExportWarning> WarnForPointFormat()
        => [
            .. WarnAboutAnswersOutsideTheForm(),
            .. _records.Where(record => record.Geometry is not null).Select(record => new ExportWarning(
                record.RecordId, null, "This format holds only points, so the geometry was not exported.")),
        ];

    public List<ExportWarning> WarnAboutAnswersOutsideTheForm()
    {
        var warnings = new List<ExportWarning>();
        foreach (var row in Rows)
        {
            WarnAboutUndeclaredAnswers(warnings, row, RecordFields);
            WarnAboutUndeclaredSections(warnings, row.Record);
            WarnAboutUnplacedMedia(warnings, row);
        }

        foreach (var section in RepeatSections)
        {
            foreach (var row in RowsOf(section))
            {
                WarnAboutUndeclaredAnswers(warnings, row, section.Fields);
            }
        }

        return warnings;
    }

    private static void WarnAboutUndeclaredAnswers(List<ExportWarning> warnings, ExportRow row, IReadOnlyList<FormField> fields)
    {
        var declared = fields.Select(field => field.FieldId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        warnings.AddRange(row.Answers.Values
            .Where(answer => !declared.Contains(answer.Key) && !FieldValue.IsMissing(answer.Value))
            .Select(answer => new ExportWarning(
                row.Record.RecordId,
                row.Answers.PathPrefix + answer.Key,
                "The form does not declare this field here, so the answer was not exported.")));
    }

    private void WarnAboutUndeclaredSections(List<ExportWarning> warnings, FieldRecord record)
        => warnings.AddRange(record.Repeats
            .Where(section => section.Value is { Count: > 0 }
                && !RepeatSections.Any(declared => string.Equals(declared.SectionId, section.Key, StringComparison.OrdinalIgnoreCase)))
            .Select(section => new ExportWarning(
                record.RecordId,
                section.Key,
                $"The form has no repeatable section with this identifier, so {section.Value.Count} row(s) were not exported.")));

    private void WarnAboutUnplacedMedia(List<ExportWarning> warnings, ExportRow row)
    {
        var record = row.Record;
        var placed = PlacedMedia(row.Answers, RecordFields)
            .Concat(RepeatSections.SelectMany(section =>
                CapturedAnswers.OfRepeatRows(section, record).SelectMany(answers => PlacedMedia(answers, section.Fields))))
            .Select(media => media.AttachmentId)
            .ToHashSet(StringComparer.Ordinal);
        var captured = record.Media.Concat(record.Repeats.Values.Where(rows => rows is not null).SelectMany(rows => rows).Where(repeat => repeat is not null).SelectMany(repeat => repeat.Media));

        warnings.AddRange(captured
            .Where(media => !placed.Contains(media.AttachmentId))
            .Select(media => new ExportWarning(
                record.RecordId,
                media.FieldId ?? media.RepeatFieldId,
                $"Attachment '{media.AttachmentId}' does not belong to a media field of the form, so its name was not exported.")));
    }

    private static IEnumerable<FieldMediaAttachment> PlacedMedia(CapturedAnswers answers, IReadOnlyList<FormField> fields)
        => fields.Where(field => FormFieldTypes.IsMedia(field.Type)).SelectMany(field => ExportValue.MediaOf(answers, field));
}
