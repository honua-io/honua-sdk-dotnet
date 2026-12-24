// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Export;

/// <summary>Exports captured field records to a zipped Shapefile (.shp, .shx, .dbf, .prj, and .cpg).</summary>
public static class ShapefileExporter
{
    private static readonly byte[] CodePage = "UTF-8"u8.ToArray();
    private static readonly byte[] Wgs84 =
        """GEOGCS["GCS_WGS_1984",DATUM["D_WGS_1984",SPHEROID["WGS_1984",6378137.0,298.257223563]],PRIMEM["Greenwich",0.0],UNIT["Degree",0.0174532925199433]]"""u8.ToArray();
    private const string UnsafeFileNameCharacters = "<>:\"/\\|?*";
    private const int FileCode = 9994;
    private const int Version = 1000;
    private const int PointShapeType = 1;
    private const int NullShapeType = 0;

    /// <summary>Exports records to a zipped Shapefile archive with one attribute table (.dbf) per repeatable section.</summary>
    public static RecordBinaryExport Export(FormDefinition form, IEnumerable<FieldRecord> records, string layerName = "records")
    {
        var source = new ExportSource(form, records);
        ArgumentException.ThrowIfNullOrWhiteSpace(layerName);

        var warnings = source.WarnForPointFormat();
        var requestedLayerName = layerName;
        layerName = SafeFileName(layerName);
        if (!string.Equals(layerName, requestedLayerName, StringComparison.Ordinal))
        {
            warnings.Add(new ExportWarning(null, null, $"The layer name is not a usable file name, so the layer is named '{layerName}'."));
        }

        var recordList = source.Rows.Select(row => row.Record).ToList();

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, $"{layerName}.shp", BuildShp(recordList));
            WriteEntry(zip, $"{layerName}.shx", BuildShx(recordList));
            WriteEntry(zip, $"{layerName}.prj", Wgs84);
            WriteTable(zip, layerName, DbfTable.Write(source.RecordTable(TableColumn.RecordId, TableColumn.Status), warnings));

            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { layerName };
            foreach (var section in source.RepeatSections)
            {
                var requestedName = $"{layerName}_{section.SectionId}";
                var name = UniqueTableName(requestedName, usedNames);
                if (!string.Equals(name, requestedName, StringComparison.Ordinal))
                {
                    warnings.Add(new ExportWarning(null, section.SectionId, $"The section name is not a usable file name, so its table is named '{name}'."));
                }

                WriteTable(zip, name, DbfTable.Write(source.ChildTable(section), warnings));
            }
        }

        return new RecordBinaryExport(buffer.ToArray(), warnings);
    }

    private static void WriteTable(ZipArchive zip, string name, byte[] table)
    {
        WriteEntry(zip, $"{name}.dbf", table);
        WriteEntry(zip, $"{name}.cpg", CodePage);
    }

    private static string UniqueTableName(string requested, HashSet<string> used)
        => ExportValue.UniqueName(SafeFileName(requested), used);

    private static string SafeFileName(string requested)
    {
        var name = string.Concat(requested.Select(c => char.IsControl(c) || UnsafeFileNameCharacters.Contains(c, StringComparison.Ordinal) ? '_' : c)).TrimEnd('.', ' ');
        return name.Length == 0 ? "records" : name;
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
        foreach (var content in records.Select(ShapeContent))
        {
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
        foreach (var contentWords in records.Select(r => ShapeContent(r).Length / 2))
        {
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
}
