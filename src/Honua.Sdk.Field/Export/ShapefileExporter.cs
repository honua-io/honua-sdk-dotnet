// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Export;

/// <summary>Exports captured field records to a zipped Shapefile (.shp, .shx, and .dbf).</summary>
public static class ShapefileExporter
{
    private const int FileCode = 9994;
    private const int Version = 1000;
    private const int PointShapeType = 1;
    private const int NullShapeType = 0;

    /// <summary>Exports records to a zipped Shapefile archive as a byte array.</summary>
    public static byte[] Export(FormDefinition form, IEnumerable<FieldRecord> records, string layerName = "records")
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentException.ThrowIfNullOrWhiteSpace(layerName);

        var fields = form.Sections.SelectMany(s => s.Fields).ToList();
        var recordList = records.ToList();

        var shp = BuildShp(recordList);
        var shx = BuildShx(recordList);
        var dbf = BuildDbf(fields, recordList);

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, $"{layerName}.shp", shp);
            WriteEntry(zip, $"{layerName}.shx", shx);
            WriteEntry(zip, $"{layerName}.dbf", dbf);
        }

        return buffer.ToArray();
    }

    private static void WriteEntry(ZipArchive zip, string name, byte[] content)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        stream.Write(content);
    }

    private static byte[] BuildShp(List<FieldRecord> records)
    {
        using var body = new MemoryStream();
        var recordNumber = 1;
        Span<byte> header = stackalloc byte[8];
        foreach (var record in records)
        {
            var content = ShapeContent(record);
            BinaryPrimitives.WriteInt32BigEndian(header[..4], recordNumber++);
            BinaryPrimitives.WriteInt32BigEndian(header[4..], content.Length / 2);
            body.Write(header);
            body.Write(content);
        }

        return WithHeader(body.ToArray(), Bounds(records));
    }

    private static byte[] ShapeContent(FieldRecord record)
    {
        if (record.Location is not { } location)
        {
            var nullShape = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(nullShape, NullShapeType);
            return nullShape;
        }

        var point = new byte[20];
        BinaryPrimitives.WriteInt32LittleEndian(point.AsSpan(0, 4), PointShapeType);
        BinaryPrimitives.WriteDoubleLittleEndian(point.AsSpan(4, 8), location.Longitude);
        BinaryPrimitives.WriteDoubleLittleEndian(point.AsSpan(12, 8), location.Latitude);
        return point;
    }

    private static byte[] WithHeader(byte[] body, (double MinX, double MinY, double MaxX, double MaxY) bounds)
    {
        var file = new byte[100 + body.Length];
        WriteMainHeader(file, file.Length, bounds);
        body.CopyTo(file, 100);
        return file;
    }

    private static byte[] BuildShx(List<FieldRecord> records)
    {
        var file = new byte[100 + (records.Count * 8)];
        var offsetWords = 50;
        var index = 100;
        foreach (var record in records)
        {
            var contentWords = ShapeContent(record).Length / 2;
            BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(index, 4), offsetWords);
            BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(index + 4, 4), contentWords);
            offsetWords += 4 + contentWords;
            index += 8;
        }

        WriteMainHeader(file, file.Length, Bounds(records));
        return file;
    }

    private static void WriteMainHeader(byte[] file, int fileLengthBytes, (double MinX, double MinY, double MaxX, double MaxY) bounds)
    {
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(0, 4), FileCode);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(24, 4), fileLengthBytes / 2);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(28, 4), Version);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(32, 4), PointShapeType);
        BinaryPrimitives.WriteDoubleLittleEndian(file.AsSpan(36, 8), bounds.MinX);
        BinaryPrimitives.WriteDoubleLittleEndian(file.AsSpan(44, 8), bounds.MinY);
        BinaryPrimitives.WriteDoubleLittleEndian(file.AsSpan(52, 8), bounds.MaxX);
        BinaryPrimitives.WriteDoubleLittleEndian(file.AsSpan(60, 8), bounds.MaxY);
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) Bounds(List<FieldRecord> records)
    {
        var points = records.Where(r => r.Location is not null).Select(r => r.Location!).ToList();
        return points.Count == 0
            ? (0, 0, 0, 0)
            : (points.Min(p => p.Longitude), points.Min(p => p.Latitude), points.Max(p => p.Longitude), points.Max(p => p.Latitude));
    }

    private static byte[] BuildDbf(List<FormField> fields, List<FieldRecord> records)
    {
        var columns = BuildColumns(fields);
        var recordLength = 1 + columns.Sum(c => c.Length);
        var headerLength = 32 + (columns.Count * 32) + 1;

        using var output = new MemoryStream();
        Span<byte> header = stackalloc byte[32];
        header[0] = 0x03;
        header[1] = 99;
        header[2] = 1;
        header[3] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(4, 4), records.Count);
        BinaryPrimitives.WriteInt16LittleEndian(header.Slice(8, 2), (short)headerLength);
        BinaryPrimitives.WriteInt16LittleEndian(header.Slice(10, 2), (short)recordLength);
        output.Write(header);

        Span<byte> descriptor = stackalloc byte[32];
        foreach (var column in columns)
        {
            descriptor.Clear();
            var nameBytes = Encoding.ASCII.GetBytes(column.Name);
            nameBytes.AsSpan(0, Math.Min(nameBytes.Length, 11)).CopyTo(descriptor);
            descriptor[11] = (byte)'C';
            descriptor[16] = (byte)column.Length;
            output.Write(descriptor);
        }

        output.WriteByte(0x0D);

        foreach (var record in records)
        {
            output.WriteByte(0x20);
            foreach (var column in columns)
            {
                output.Write(FixedAscii(column.Value(record), column.Length));
            }
        }

        output.WriteByte(0x1A);
        return output.ToArray();
    }

    private static List<DbfColumn> BuildColumns(List<FormField> fields)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var columns = new List<DbfColumn>
        {
            new("record_id", 50, r => r.RecordId),
            new("status", 20, r => r.Status.ToString()),
        };
        columns.ForEach(c => used.Add(c.Name));

        foreach (var field in fields)
        {
            columns.Add(new DbfColumn(UniqueName(field.FieldId, used), 80, r => RecordExporter.CellText(r, field)));
        }

        return columns;
    }

    private static string UniqueName(string fieldId, HashSet<string> used)
    {
        var cleaned = new string(fieldId.Where(c => char.IsAsciiLetterOrDigit(c) || c == '_').ToArray());
        if (cleaned.Length == 0)
        {
            cleaned = "field";
        }

        var baseName = cleaned.Length > 10 ? cleaned[..10] : cleaned;
        var name = baseName;
        var suffix = 1;
        while (!used.Add(name))
        {
            var tag = (suffix++).ToString(CultureInfo.InvariantCulture);
            name = string.Concat(baseName.AsSpan(0, Math.Min(baseName.Length, 10 - tag.Length)), tag);
        }

        return name;
    }

    private static byte[] FixedAscii(string value, int length)
    {
        var buffer = new byte[length];
        buffer.AsSpan().Fill((byte)' ');
        for (var i = 0; i < value.Length && i < length; i++)
        {
            var c = value[i];
            buffer[i] = char.IsAscii(c) ? (byte)c : (byte)'?';
        }

        return buffer;
    }

    private sealed record DbfColumn(string Name, int Length, Func<FieldRecord, string> Value);
}
