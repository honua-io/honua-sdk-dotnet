// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Honua.Sdk.Geometry;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.Geometry.Vector.Internal;
using NetTopologySuite;
using Xunit;

namespace Honua.Sdk.Geometry.Tests.Fuzz;

#pragma warning disable CA5394 // Deterministic seeded regression tests.
public sealed class ParserFuzzRegressionTests
{
    private const int Seed = 20261226;

    [Fact]
    public void SqlLike_BacktrackingPattern_CompletesLinearlyAndMatchesRunes()
    {
        var columns = new FileColumns(
        [
            KeyValuePair.Create("name", FileColumnKind.Value),
            KeyValuePair.Create("value", FileColumnKind.Value),
        ]);
        var row = new VectorPayloadFeature
        {
            Attributes = new Dictionary<string, JsonElement>
            {
                ["name"] = JsonElement.Parse("\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab\""),
                ["value"] = JsonElement.Parse("42"),
            },
        };

        var sw = Stopwatch.StartNew();
        var condition = SqlConditionParser.Parse("name LIKE '%a%a%a%a%a%a%a%a%a%a%a%a%a%c'", columns);
        Assert.False(condition(row));
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 200, $"LIKE matcher took {sw.ElapsedMilliseconds} ms.");

        var emojiRow = new VectorPayloadFeature
        {
            Attributes = new Dictionary<string, JsonElement> { ["name"] = JsonElement.Parse("\"\uD83D\uDE00x1\"") },
        };
        Assert.True(SqlConditionParser.Parse("name LIKE '_x%'", columns)(emojiRow));
        Assert.Throws<ArgumentException>(() => SqlConditionParser.Parse("value = 1e9999", columns));
    }

    [Fact]
    public void NonFiniteAndMalformedInputs_RejectCleanly()
    {
        Assert.Throws<ArgumentException>(() => GeometryText.ReadWkt("POINT (1e9999 2)"));
        Assert.Throws<JsonException>(() => GeoJsonGeometryConverter.ReadGeometry("""{"type":"Point","coordinates":[1e9999,2]}"""));

        using var infPoint = JsonDocument.Parse("""{"x":1e9999,"y":2}""");
        Assert.Throws<JsonException>(() => GeoServicesGeometryConverter.ReadGeometry(infPoint.RootElement));
        using var badCoord = JsonDocument.Parse("""{"points":[[0,0],["bad",1]]}""");
        Assert.Throws<JsonException>(() => GeoServicesGeometryConverter.ReadGeometry(badCoord.RootElement));

        Assert.Throws<FormatException>(() => ColumnValue.ReadNumber("1e9999"));
        Assert.Throws<InvalidDataException>(() => GeoParquetMetadataParser.Parse("[]"));
        Assert.Null(GeoParquetMetadataParser.Parse("""{"columns":{"g":{"bbox":[1e9999,0,1,1]}}}""").Columns["g"].BoundingBox);

        Assert.Throws<InvalidDataException>(() => FlatGeobufBinaryDecoder.ComputeSpatialIndexSize(ulong.MaxValue - 1, 1));
        Assert.Throws<InvalidDataException>(() => new ParquetDecimal(new BigInteger(12345), int.MinValue).ToString());
        Assert.Throws<InvalidDataException>(() => new ParquetDecimal(new BigInteger(12345), int.MaxValue).ToString());
        Assert.Throws<InvalidDataException>(() => ParquetPlainValues.FromByteStreamSplit([1, 2, 3], -1, 5));

        var int96 = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(int96.AsSpan(8), int.MinValue);
        Assert.Throws<InvalidDataException>(() => ParquetTimestamp.FormatInt96(int96, "ts"));

        Assert.Throws<FormatException>(() => GmlPositions.Read(XElement.Parse("<Point><pos>1e9999 2</pos></Point>")));
        Assert.Throws<FormatException>(() => GmlPositions.Read(XElement.Parse("""<LineString srsDimension="999999999999999"><posList>1 2 3 4</posList></LineString>""")));

        var deepXml = new StringBuilder();
        for (var i = 0; i < 80; i++) deepXml.Append("<a>");
        deepXml.Append('1');
        for (var i = 0; i < 80; i++) deepXml.Append("</a>");
        Assert.Throws<InvalidDataException>(() => XmlPropertyValues.ReadAll([XElement.Parse(deepXml.ToString())], new HashSet<string>()));
    }

    [Fact]
    public void ParquetDeltaByteArrays_LargePrefixSum_RejectsBeforeAllocation()
    {
        // Header: blockSize=128, miniblockCount=4, totalCount=1, firstPrefix=0, then suffixLength=100 (> maxBytes=16).
        byte[] data = [0x80, 0x01, 0x04, 0x01, 0x00, 0x80, 0x01, 0x04, 0x01, 0xC8, 0x01];
        Assert.Throws<InvalidDataException>(() => ParquetPlainValues.FromDeltaByteArrays(data, 1, 16));
    }

    [Fact]
    public void SeededFuzzSweep_RemainsCrashAndOverflowFree()
    {
        var rng = new Random(Seed);
        var gf = NtsGeometryServices.Instance.CreateGeometryFactory();
        var columns = new FileColumns([KeyValuePair.Create("name", FileColumnKind.Value), KeyValuePair.Create("v", FileColumnKind.Value)]);
        var row = new VectorPayloadFeature
        {
            Attributes = new Dictionary<string, JsonElement>
            {
                ["name"] = JsonElement.Parse("\"abcdef\""),
                ["v"] = JsonElement.Parse("7"),
            },
        };

        for (var i = 0; i < 1_000; i++)
        {
            var buf = new byte[rng.Next(0, 64)];
            rng.NextBytes(buf);
            TryInvoke<InvalidDataException>(() => SnappyDecoder.Decompress(buf, rng.Next(-2, 64), 512));
            TryInvoke<InvalidDataException>(() => ParquetThriftFooterParser.ParseFooter(buf));
            TryInvoke<InvalidDataException>(() => ParquetPlainValues.FromByteStreamSplit(buf, rng.Next(-1, 12), rng.Next(0, 8)));
            TryInvoke<InvalidDataException>(() => ParquetPlainValues.FromDeltaIntegers(buf, rng.Next(-1, 12), 4));
            TryInvoke<InvalidDataException>(() => ParquetPlainValues.FromDeltaLengthByteArrays(buf, rng.Next(-1, 12), 128));
            TryInvoke<InvalidDataException>(() => ParquetPlainValues.FromDeltaByteArrays(buf, rng.Next(-1, 12), 128));
            TryInvoke<InvalidDataException, NotSupportedException>(() => FlatGeobufBinaryDecoder.DecodeHeader(buf));
            TryInvoke<InvalidDataException>(() => FlatGeobufPropertyDecoder.DecodeProperties(buf, []));
            TryInvoke<NetTopologySuite.IO.ParseException, ArgumentException>(() => GeometryText.ReadWkb(buf));

            var text = RandomTokenString(rng, "POINT (1 2) name LIKE '%a_%' v = 1e9999 {\"x\":1,\"y\":2}");
            if (!string.IsNullOrWhiteSpace(text))
            {
                TryInvoke<NetTopologySuite.IO.ParseException, ArgumentException>(() => GeometryText.ReadWkt(text));
                TryInvoke<JsonException, ArgumentException>(() => GeoJsonGeometryConverter.ReadGeometry(text));
                TryInvoke<ArgumentException>(() => _ = SqlConditionParser.Parse(text, columns)(row));
            }
        }

        _ = gf;
    }

    private static void TryInvoke<T1>(Action action)
        where T1 : Exception
    {
        try
        {
            action();
        }
        catch (T1)
        {
        }
    }

    private static void TryInvoke<T1, T2>(Action action)
        where T1 : Exception
        where T2 : Exception
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is T1 or T2)
        {
        }
    }

    private static string RandomTokenString(Random rng, string seed)
    {
        const string alphabet = "0123456789.-+eE,()[]{}:\"' %_abc";
        var chars = seed.ToCharArray();
        var swaps = rng.Next(1, 5);
        for (var s = 0; s < swaps; s++)
        {
            chars[rng.Next(chars.Length)] = alphabet[rng.Next(alphabet.Length)];
        }

        return new string(chars);
    }
}
