// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Field.Forms;

namespace Honua.Sdk.Field.Export;

internal static class CsvExport
{
    private static readonly char[] QuoteTriggers = ['"', ',', '\n', '\r'];

    private static readonly TableColumn[] RecordColumns =
        [TableColumn.RecordId, TableColumn.Status, TableColumn.Latitude, TableColumn.Longitude];

    public static RecordTextExport Write(ExportSource source)
    {
        var warnings = source.WarnAboutAnswersOutsideTheForm();
        var records = Table(source.RecordTable(RecordColumns).WithDistinctNames(warnings));
        var children = source.RepeatSections
            .Select(section => new ExportChildTable(section.SectionId, Table(source.ChildTable(section).WithDistinctNames(warnings))))
            .ToList();
        return new RecordTextExport(records, warnings) { ChildTables = children };
    }

    public static RecordTextExport WriteMapped(ExportSource source, ExportFieldMapping mapping)
    {
        var warnings = new List<ExportWarning>();
        var recordColumns = mapping.Columns
            .Select(column => MappedRecordColumn(column, source, warnings))
            .OfType<TableColumn>()
            .ToList();
        var recordKey = mapping.Columns.FirstOrDefault(column => RecordColumnOf(column, source)?.Source == TableColumn.RecordId.Source) is { } mapped
            ? TableColumn.RecordId with { Name = mapped.ResolvedHeader }
            : TableColumn.RecordId;
        var repeatTables = source.RepeatSections
            .Select(section => (Section: section, Columns: MappedColumns(mapping, section.Fields).ToList()))
            .Where(table => table.Columns.Count > 0)
            .ToList();

        var records = Table(new ExportTable(recordColumns.Count > 0 ? recordColumns : [recordKey], source.Rows).WithDistinctNames(warnings));
        var childTables = repeatTables
            .Select(table => new ExportChildTable(table.Section.SectionId, Table(new ExportTable(
                [recordKey, TableColumn.RowIndex, TableColumn.RepeatRowId, .. table.Columns], source.RowsOf(table.Section))
                { SectionId = table.Section.SectionId }.WithDistinctNames(warnings))))
            .ToList();
        return new RecordTextExport(records, warnings) { ChildTables = childTables };
    }

    private static TableColumn? MappedRecordColumn(ExportColumn column, ExportSource source, List<ExportWarning> warnings)
    {
        if (RecordColumnOf(column, source) is { } recordColumn)
        {
            return recordColumn with { Name = column.ResolvedHeader };
        }

        if (!column.IsRecordColumn && source.RecordFields.FirstOrDefault(field => Matches(column, field.FieldId)) is { } recordField)
        {
            return TableColumn.Of(recordField, column.ResolvedHeader);
        }

        if (!column.IsRecordColumn && InRepeatSection(column, source))
        {
            return null;
        }

        warnings.Add(new ExportWarning(null, column.Source, column.IsRecordColumn
            ? "Records have no column with this name, so it is blank."
            : "The form does not declare this field, so its column is blank."));
        return new TableColumn(column.ResolvedHeader, _ => null);
    }

    // A name that the form declares means the form's field unless the mapping asks for the record's own column.
    private static TableColumn? RecordColumnOf(ExportColumn column, ExportSource source)
        => column.IsRecordColumn || !(source.RecordFields.Any(field => Matches(column, field.FieldId)) || InRepeatSection(column, source))
            ? RecordColumns.FirstOrDefault(known => Matches(column, known.Name))
            : null;

    private static bool InRepeatSection(ExportColumn column, ExportSource source)
        => source.RepeatSections.Any(section => section.Fields.Any(field => Matches(column, field.FieldId)));

    private static IEnumerable<TableColumn> MappedColumns(ExportFieldMapping mapping, IReadOnlyList<FormField> fields)
        => mapping.Columns.Where(column => !column.IsRecordColumn).SelectMany(column => fields
            .Where(field => Matches(column, field.FieldId))
            .Select(field => TableColumn.Of(field, column.ResolvedHeader)));

    private static bool Matches(ExportColumn column, string source)
        => string.Equals(column.Source, source, StringComparison.OrdinalIgnoreCase);

    private static string Table(ExportTable table)
    {
        var builder = new StringBuilder();
        AppendLine(builder, table.Columns.Select(column => column.Name));
        foreach (var row in table.Rows)
        {
            AppendLine(builder, table.Columns.Select(column => FieldValue.Text(column.Value(row))));
        }

        return builder.ToString();
    }

    private static void AppendLine(StringBuilder builder, IEnumerable<string> cells)
        => builder.AppendLine(string.Join(',', cells.Select(Escape)));

    private static string Escape(string value)
    {
        var safe = ExportValue.NeutralizeFormula(value);
        return safe.IndexOfAny(QuoteTriggers) < 0
            ? safe
            : $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
