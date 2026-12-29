// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Honua.Sdk.Field.Tests.Export;

internal static partial class ExportReaders
{
    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Relationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Kml = "http://www.opengis.net/kml/2.2";

    public static List<Dictionary<string, string>> Csv(string content)
    {
        var rows = CsvCells().Matches(content)
            .Select(match => (Text: match.Groups["quoted"].Success ? match.Groups["quoted"].Value.Replace("\"\"", "\"") : match.Groups["plain"].Value, EndsRow: match.Groups["end"].Value != ","))
            .Aggregate(new List<List<string>> { new() }, (table, cell) =>
            {
                table[^1].Add(cell.Text);
                if (cell.EndsRow)
                {
                    table.Add([]);
                }

                return table;
            })
            .Where(row => row.Count > 1 || row is [not ""])
            .ToList();
        return ToRecords(rows);
    }

    public static Dictionary<string, List<Dictionary<string, string>>> Workbook(ReadOnlyMemory<byte> content)
    {
        var parts = Unzip(content).ToDictionary(part => part.Key, part => part.Value);
        var targets = Xml(parts["xl/_rels/workbook.xml.rels"]).Descendants(Package + "Relationship")
            .ToDictionary(link => (string)link.Attribute("Id")!, link => (string)link.Attribute("Target")!);
        return Xml(parts["xl/workbook.xml"]).Descendants(Sheet + "sheet").ToDictionary(
            sheet => (string)sheet.Attribute("name")!,
            sheet => ToRecords(Xml(parts["xl/" + targets[(string)sheet.Attribute(Relationship + "id")!]])
                .Descendants(Sheet + "row")
                .Select(row => row.Elements(Sheet + "c").Select(cell => cell.Value).ToList())
                .ToList()));
    }

    public static List<Dictionary<string, string>> Placemarks(string content)
        => XDocument.Parse(content).Descendants(Kml + "Placemark")
            .Select(placemark => placemark.Descendants(Kml + "Data")
                .ToDictionary(data => (string)data.Attribute("name")!, data => data.Element(Kml + "value")!.Value))
            .ToList();

    public static List<Dictionary<string, string>> Dbf(byte[] table)
    {
        var recordCount = BinaryPrimitives.ReadInt32LittleEndian(table.AsSpan(4, 4));
        var headerLength = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(8, 2));
        var recordLength = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(10, 2));
        var columns = Enumerable.Range(1, (headerLength / 32) - 1)
            .Select(index => table.AsSpan(index * 32, 32).ToArray())
            .Select(descriptor => (Name: Encoding.ASCII.GetString(descriptor, 0, 11).TrimEnd('\0'), Length: (int)descriptor[16]))
            .ToList();
        return Enumerable.Range(0, recordCount).Select(record =>
        {
            var offset = headerLength + (record * recordLength) + 1;
            var values = new Dictionary<string, string>();
            foreach (var (name, length) in columns)
            {
                values.Add(name, Encoding.UTF8.GetString(table, offset, length).TrimEnd());
                offset += length;
            }

            return values;
        }).ToList();
    }

    public static Dictionary<string, byte[]> Unzip(ReadOnlyMemory<byte> content)
    {
        using var buffer = new MemoryStream(content.ToArray());
        using var archive = new ZipArchive(buffer, ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var source = entry.Open();
            using var copy = new MemoryStream();
            source.CopyTo(copy);
            return copy.ToArray();
        });
    }

    private static XDocument Xml(byte[] part)
    {
        using var stream = new MemoryStream(part);
        return XDocument.Load(stream);
    }

    private static List<Dictionary<string, string>> ToRecords(List<List<string>> rows)
        => rows.Skip(1).Select(row => rows[0].Zip(row).ToDictionary(cell => cell.First, cell => cell.Second)).ToList();

    [GeneratedRegex("""(?:"(?<quoted>(?:[^"]|"")*)"|(?<plain>[^,"\r\n]*))(?<end>,|\r?\n|$)""")]
    private static partial Regex CsvCells();
}
