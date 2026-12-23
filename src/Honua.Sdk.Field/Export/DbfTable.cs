// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Honua.Sdk.Field.Forms;

namespace Honua.Sdk.Field.Export;

// Writes the dBASE table of a Shapefile with UTF-8 text, reporting what its limits cut.
internal sealed class DbfTable
{
    private const int MaxTextBytes = 254;
    private const int MaxColumns = 255;
    private const int MaxNameLength = 10;
    private const int MinimumTextBytes = 80;

    private readonly List<ExportWarning> _warnings;
    private readonly string _columnPathPrefix;
    private readonly List<Column> _columns;
    private readonly List<ExportRow> _rows;

    private DbfTable(ExportTable table, List<ExportWarning> warnings)
    {
        _warnings = warnings;
        _columnPathPrefix = table.SectionId is null ? string.Empty : $"{table.SectionId}.";
        _rows = table.Rows.ToList();

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _columns = table.Columns.Take(MaxColumns).Select(column => CreateColumn(column, used)).ToList();
        warnings.AddRange(table.Columns.Skip(MaxColumns).Select(column => new ExportWarning(
            null,
            _columnPathPrefix + column.Name,
            $"A Shapefile table holds {MaxColumns} fields, so this field was not exported.")));
    }

    public static byte[] Write(ExportTable table, List<ExportWarning> warnings) => new DbfTable(table, warnings).ToBytes();

    private Column CreateColumn(TableColumn source, HashSet<string> used)
    {
        var name = UniqueName(source.Name, used);
        if (!string.Equals(name, source.Name, StringComparison.Ordinal))
        {
            _warnings.Add(new ExportWarning(
                null,
                _columnPathPrefix + source.Name,
                $"A Shapefile field name holds {MaxNameLength} letters, digits or underscores, so this field is named '{name}'."));
        }

        var values = _rows.Select(row => FitText(row, source)).ToList();
        return new Column(name, values.Select(value => value.Length).Append(MinimumTextBytes).Max(), values);
    }

    private byte[] FitText(ExportRow row, TableColumn source)
    {
        var text = FieldValue.Text(source.Value(row));
        var fitted = ExportValue.CutToFit(text, MaxTextBytes, rune => rune.Utf8SequenceLength);
        if (fitted.Length < text.Length)
        {
            _warnings.Add(new ExportWarning(
                row.Record.RecordId,
                row.Answers.PathPrefix + source.Name,
                $"Text of {Encoding.UTF8.GetByteCount(text)} bytes was cut to {Encoding.UTF8.GetByteCount(fitted)}; a Shapefile field holds {MaxTextBytes}."));
        }

        return Encoding.UTF8.GetBytes(fitted);
    }

    private static string UniqueName(string fieldId, HashSet<string> used)
    {
        var cleaned = new string(fieldId.Where(c => char.IsAsciiLetterOrDigit(c) || c == '_').ToArray());
        if (cleaned.Length == 0)
        {
            cleaned = "field";
        }

        var baseName = cleaned[..Math.Min(cleaned.Length, MaxNameLength)];
        var name = baseName;
        for (var suffix = 1; !used.Add(name); suffix++)
        {
            var tag = suffix.ToString(CultureInfo.InvariantCulture);
            name = string.Concat(baseName.AsSpan(0, Math.Min(baseName.Length, MaxNameLength - tag.Length)), tag);
        }

        return name;
    }

    private byte[] ToBytes()
    {
        using var output = new MemoryStream();
        WriteHeader(output);

        for (var row = 0; row < _rows.Count; row++)
        {
            output.WriteByte((byte)' ');
            foreach (var column in _columns)
            {
                var cell = new byte[column.Length];
                cell.AsSpan().Fill((byte)' ');
                column.Values[row].CopyTo(cell, 0);
                output.Write(cell);
            }
        }

        output.WriteByte(0x1A);
        return output.ToArray();
    }

    private void WriteHeader(MemoryStream output)
    {
        var header = new byte[32];
        header[0] = 0x03;
        header[1] = 99;
        header[2] = 1;
        header[3] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4, 4), _rows.Count);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8, 2), (ushort)(32 + (_columns.Count * 32) + 1));
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10, 2), (ushort)(1 + _columns.Sum(column => column.Length)));
        output.Write(header);

        foreach (var column in _columns)
        {
            var descriptor = new byte[32];
            Encoding.ASCII.GetBytes(column.Name, descriptor);
            descriptor[11] = (byte)'C';
            descriptor[16] = (byte)column.Length;
            output.Write(descriptor);
        }

        output.WriteByte(0x0D);
    }

    private sealed record Column(string Name, int Length, IReadOnlyList<byte[]> Values);
}
