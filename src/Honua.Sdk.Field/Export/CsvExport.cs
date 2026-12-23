// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Field.Forms;

namespace Honua.Sdk.Field.Export;

internal static class CsvExport
{
    private static readonly char[] QuoteTriggers = ['"', ',', '\n', '\r'];

    public static RecordTextExport Write(ExportSource source)
        => new(
            Table(source.RecordTable(TableColumn.RecordId, TableColumn.Status, TableColumn.Latitude, TableColumn.Longitude)),
            source.WarnAboutAnswersOutsideTheForm())
        {
            ChildTables = source.RepeatSections
                .Select(section => new ExportChildTable(section.SectionId, Table(source.ChildTable(section))))
                .ToList(),
        };

    public static RecordTextExport WriteMapped(ExportSource source, ExportFieldMapping mapping)
    {
        var recordKey = TableColumn.RecordId with
        {
            Name = mapping.Columns.FirstOrDefault(column => Matches(column, TableColumn.RecordId.Name))?.ResolvedHeader
                ?? TableColumn.RecordId.Name,
        };
        var repeatTables = source.RepeatSections
            .Select(section => (Section: section, Columns: MappedColumns(mapping, section.Fields).ToList()))
            .Where(table => table.Columns.Count > 0)
            .ToList();
        var warnings = new List<ExportWarning>();
        var recordColumns = mapping.Columns
            .Select(column => RecordColumn(column, source, warnings))
            .OfType<TableColumn>()
            .ToList();

        return new RecordTextExport(
            Table(new ExportTable(recordColumns.Count > 0 ? recordColumns : [recordKey], source.Rows)),
            warnings)
        {
            ChildTables = repeatTables
                .Select(table => new ExportChildTable(
                    table.Section.SectionId,
                    Table(new ExportTable([recordKey, TableColumn.RowIndex, TableColumn.RepeatRowId, .. table.Columns], source.RowsOf(table.Section)))))
                .ToList(),
        };
    }

    private static TableColumn? RecordColumn(ExportColumn column, ExportSource source, List<ExportWarning> warnings)
    {
        TableColumn[] fixedColumns = [TableColumn.RecordId, TableColumn.Status, TableColumn.Latitude, TableColumn.Longitude];
        if (fixedColumns.FirstOrDefault(known => Matches(column, known.Name)) is { } fixedColumn)
        {
            return fixedColumn with { Name = column.ResolvedHeader };
        }

        if (source.RecordFields.FirstOrDefault(field => Matches(column, field.FieldId)) is { } recordField)
        {
            return TableColumn.Of(recordField, column.ResolvedHeader);
        }

        if (source.RepeatSections.Any(section => section.Fields.Any(field => Matches(column, field.FieldId))))
        {
            return null;
        }

        warnings.Add(new ExportWarning(null, column.Source, "The form does not declare this field, so its column is blank."));
        return new TableColumn(column.ResolvedHeader, _ => null);
    }

    private static IEnumerable<TableColumn> MappedColumns(ExportFieldMapping mapping, IReadOnlyList<FormField> fields)
        => mapping.Columns.SelectMany(column => fields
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
