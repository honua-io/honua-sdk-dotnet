// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Geometry.Vector;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Xunit;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class GeoParquetReaderTests
{
    private const int UnsignedInt32 = 13;
    private const int Date = 6;

    [Fact]
    public async Task GeoParquet_ReadsMetadataAndDecodesWkbFeaturesUncompressedAndGzip()
    {
        var uncompressed = BuildSyntheticGeoParquet(codec: 0);
        var gzipped = BuildSyntheticGeoParquet(codec: 2);

        using var metaStream = new MemoryStream(uncompressed);
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(metaStream);
        Assert.Equal(2, metadata.FormatVersion);
        Assert.Equal(1, metadata.RowCount);
        Assert.NotNull(metadata.Geo);
        Assert.Equal("1.1.0", metadata.Geo!.Version);
        Assert.Equal("geometry", metadata.Geo.PrimaryColumn);
        Assert.Equal("EPSG:4326", metadata.Geo.Columns["geometry"].Crs);

        foreach (var candidate in new[] { uncompressed, gzipped })
        {
            using var stream = new MemoryStream(candidate);
            var set = await VectorPayloadReaders.ReadAsync(stream, VectorPayloadFormat.GeoParquet);
            Assert.Equal(VectorPayloadFormat.GeoParquet, set.Format);
            Assert.Equal(1, set.NumberReturned);
            Assert.Equal("EPSG:4326", set.Crs);
            Assert.Single(set.Features);

            var feature = set.Features[0];
            var pt = Assert.IsType<Point>(feature.Geometry);
            Assert.Equal(-157.8583, pt.X, 4);
            Assert.Equal(21.3069, pt.Y, 4);
            Assert.Equal("Honolulu", feature.Attributes["city"].GetString());
            Assert.Equal(101L, feature.Attributes["id"].GetInt64());
        }
    }

    [Fact]
    public async Task GeoParquet_PageLargerThanALowLimitOfThePayload_IsRead()
    {
        const int page = 5 * 1024 * 1024;
        var file = BuildSyntheticGeoParquet(codec: 2, new string('x', page));
        var low = new VectorPayloadReadOptions { MaxPayloadBytes = 1024 * 1024 };

        var read = await VectorPayloadReaders.ReadAsync(new MemoryStream(file), VectorPayloadFormat.GeoParquet, low);

        Assert.InRange(file.Length, 0, low.MaxPayloadBytes);
        Assert.Equal(page, read.Features.Single().Attributes["city"].GetString()!.Length);
    }

    [Fact]
    public async Task GeoParquet_LargerThanTheDefaultLimit_IsReadWhenTheCallerRaisesTheLimit()
    {
        const int largePage = 65 * 1024 * 1024;
        var file = BuildSyntheticGeoParquet(codec: 2, new string('x', largePage));
        var raised = new VectorPayloadReadOptions { MaxPayloadBytes = 2 * largePage };

        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(options: null));
        var tooSmall = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(new() { MaxPayloadBytes = 100 }));
        var read = await ReadAsync(raised);
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(new MemoryStream(file), raised);

        Assert.Contains("VectorPayloadReadOptions.MaxPayloadBytes", refused.Message, StringComparison.Ordinal);
        Assert.Contains("VectorPayloadReadOptions.MaxPayloadBytes", tooSmall.Message, StringComparison.Ordinal);
        Assert.Equal(largePage, read.Features.Single().Attributes["city"].GetString()!.Length);
        Assert.Equal(1, metadata.RowCount);

        async Task<VectorPayloadFeatureSet> ReadAsync(VectorPayloadReadOptions? options) =>
            await VectorPayloadReaders.ReadAsync(new MemoryStream(file), VectorPayloadFormat.GeoParquet, options);
    }

    [Theory]
    [InlineData("\"code\":\"CRS84\"", "CRS84")]
    [InlineData("\"code\":\"4326\"", "EPSG:4326")]
    [InlineData("\"code\":\"\"", null)]
    public async Task GeoParquet_CrsIdentifierWithoutAuthority_IsReadByItsCode(string identifier, string? expected)
    {
        const string original = "\"authority\":\"EPSG\",\"code\":4326";
        var file = Encoding.Latin1.GetString(BuildSyntheticGeoParquet(codec: 0));
        Assert.Contains(original, file);

        using var stream = new MemoryStream(Encoding.Latin1.GetBytes(file.Replace(original, identifier.PadRight(original.Length))));
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(stream);

        Assert.Equal(expected, metadata.Geo!.Columns["geometry"].Crs);
    }

    [Fact]
    public async Task GeoParquet_UnsupportedCodecReportsActionableNotSupportedWhileMetadataSucceeds()
    {
        var lzo = BuildSyntheticGeoParquet(codec: 3);

        using var metaStream = new MemoryStream(lzo);
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(metaStream);
        Assert.Equal(1, metadata.RowCount);
        Assert.Equal("1.1.0", metadata.Geo!.Version);

        using var dataStream = new MemoryStream(lzo);
        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => VectorPayloadReaders.ReadAsync(dataStream, VectorPayloadFormat.GeoParquet));
        Assert.Contains("LZO", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GeoParquet_Supports3DBboxNullCrsUnsignedIntegersAndUncompressedDataPageV2()
    {
        var payload = BuildExtendedGeoParquet();

        using var metaStream = new MemoryStream(payload);
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(metaStream);
        var geomCol = metadata.Geo!.Columns["geometry"];
        Assert.Null(geomCol.Crs);
        Assert.Null(geomCol.Srid);
        Assert.Equal(-158.0, geomCol.BoundingBox!.MinX, 4);
        Assert.Equal(-157.0, geomCol.BoundingBox.MaxX, 4);
        Assert.Equal(21.0, geomCol.BoundingBox.MinY, 4);
        Assert.Equal(22.0, geomCol.BoundingBox.MaxY, 4);

        using var dataStream = new MemoryStream(payload);
        var set = await VectorPayloadReaders.ReadAsync(dataStream, VectorPayloadFormat.GeoParquet);
        Assert.Null(set.Crs);
        Assert.Single(set.Features);
        Assert.Equal(uint.MaxValue, set.Features[0].Attributes["uid"].GetUInt32());
    }

    [Theory]
    [InlineData(4, 4)]
    [InlineData(12, 19)]
    public async Task GeoParquet_TextThatIsAnEnumOrJson_IsReadAsText(short logicalType, int convertedType)
    {
        const int byteArray = 6;
        byte[] stored = [2, 0, 0, 0, .. "{}"u8];

        var logical = await ReadSeenAsync(byteArray, stored, writer =>
        {
            writer.WriteFieldStructBegin(10);
            writer.WriteFieldStructBegin(logicalType);
            writer.WriteStructEnd();
            writer.WriteStructEnd();
        });
        var converted = await ReadSeenAsync(byteArray, stored, writer => writer.WriteFieldInt32(6, convertedType));

        Assert.Equal(("{}", "{}"), (logical.GetString(), converted.GetString()));
    }

    [Theory]
    [InlineData("4326", 4326)]
    [InlineData("null", 3857)]
    public async Task GeoParquet_SridInsideAGeometry_CountsOnlyWithoutAFileCrs(string code, int expected)
    {
        var crs = code == "null" ? "null" : $$$"""{"id":{"authority":"EPSG","code":{{{code}}}}}""";
        using var file = new MemoryStream(BuildSyntheticGeoParquet(codec: 0, geometrySrid: 3857, crs: crs));

        var set = await VectorPayloadReaders.ReadAsync(file, VectorPayloadFormat.GeoParquet);

        Assert.Equal(expected, set.Features[0].Geometry!.SRID);
    }

    [Theory]
    [InlineData("""{"name":"Local Grid"}""", false)]
    [InlineData("null", false)]
    [InlineData("""{"id":{"authority":"EPSG","code":4326}}""", true)]
    public async Task GeoParquet_SwappedBoundsWithin180_WrapOnlyWhenCrsIsGeographic(string crs, bool wraps)
    {
        using var stream = new MemoryStream(BuildSyntheticGeoParquet(codec: 0, crs: crs, bbox: "[100.0,0.0,-100.0,10.0]"));

        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(stream);
        var bounds = metadata.Geo!.Columns["geometry"].BoundingBox;

        if (wraps)
        {
            Assert.Equal(new Envelope(100.0, 260.0, 0.0, 10.0), bounds);
        }
        else
        {
            Assert.Null(bounds);
        }
    }

    [Fact]
    public async Task GeoParquet_DateDeclaredByConvertedTypeOnly_IsReadAsAnIsoDate()
    {
        using var stream = new MemoryStream(BuildExtendedGeoParquet(uid: 19_782, uidConvertedType: Date));

        var set = await VectorPayloadReaders.ReadAsync(stream, VectorPayloadFormat.GeoParquet);

        Assert.Equal("2024-02-29", set.Features[0].Attributes["uid"].GetString());
    }

    [Fact]
    public async Task GeoParquet_DateAfterYear9999_NamesTheColumn()
    {
        using var stream = new MemoryStream(BuildExtendedGeoParquet(uid: int.MaxValue, uidConvertedType: Date));

        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => VectorPayloadReaders.ReadAsync(stream, VectorPayloadFormat.GeoParquet));

        Assert.Contains("'uid'", error.Message);
    }

    [Theory]
    [InlineData(9, 1_709_209_845_250L, "2024-02-29T12:30:45.25Z")]
    [InlineData(10, 1_709_209_845_250_001L, "2024-02-29T12:30:45.250001Z")]
    [InlineData(10, 1_709_209_845_000_000L, "2024-02-29T12:30:45Z")]
    [InlineData(10, -1L, "1969-12-31T23:59:59.999999Z")]
    [InlineData(9, -62_135_596_800_000L, "0001-01-01T00:00:00Z")]
    [InlineData(9, 253_402_300_799_999L, "9999-12-31T23:59:59.999Z")]
    public async Task GeoParquet_TimestampDeclaredByConvertedType_IsReadAsUtcIsoText(int convertedType, long stored, string expected)
        => Assert.Equal(expected, (await ReadTimestampAsync(stored, writer => writer.WriteFieldInt32(6, convertedType))).GetString());

    [Theory]
    [InlineData(1, true, 1_709_209_845_250L, "2024-02-29T12:30:45.25Z")]
    [InlineData(2, true, 1_709_209_845_250_001L, "2024-02-29T12:30:45.250001Z")]
    [InlineData(3, true, 1_709_209_845_250_000_001L, "2024-02-29T12:30:45.250000001Z")]
    [InlineData(3, true, long.MinValue, "1677-09-21T00:12:43.145224192Z")]
    [InlineData(1, false, 1_709_209_845_250L, "2024-02-29T12:30:45.25")]
    [InlineData(2, false, 1_709_209_845_250_001L, "2024-02-29T12:30:45.250001")]
    [InlineData(3, false, -1L, "1969-12-31T23:59:59.999999999")]
    public async Task GeoParquet_TimestampDeclaredByLogicalType_KeepsItsUnitAndZone(short unit, bool isUtc, long stored, string expected)
        => Assert.Equal(expected, (await ReadTimestampAsync(stored, writer => WriteTimeLogicalType(writer, 8, unit, isUtc))).GetString());

    [Theory]
    [InlineData(1, 1, 45_045_250, "12:30:45.25")]
    [InlineData(1, 1, 0, "00:00:00")]
    [InlineData(2, 2, 86_399_999_999, "23:59:59.999999")]
    [InlineData(2, 3, 45_045_000_000_001, "12:30:45.000000001")]
    public async Task GeoParquet_TimeOfDayDeclaredByLogicalType_IsReadAsATime(int physicalType, short unit, long stored, string expected)
        => Assert.Equal(expected, (await ReadSeenAsync(physicalType, Plain(physicalType, stored), writer => WriteTimeLogicalType(writer, 7, unit, isUtc: true))).GetString());

    [Theory]
    [InlineData(1, 7, 45_045_250, "12:30:45.25")]
    [InlineData(2, 8, 45_045_250_001, "12:30:45.250001")]
    public async Task GeoParquet_TimeOfDayDeclaredByConvertedType_IsReadAsATime(int physicalType, int convertedType, long stored, string expected)
        => Assert.Equal(expected, (await ReadSeenAsync(physicalType, Plain(physicalType, stored), writer => writer.WriteFieldInt32(6, convertedType))).GetString());

    [Theory]
    [InlineData(-1)]
    [InlineData(86_400_000)]
    public async Task GeoParquet_TimeOfDayOutsideTheDay_NamesTheColumn(int stored)
    {
        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => ReadSeenAsync(physicalType: 1, Plain(1, stored), writer => writer.WriteFieldInt32(6, 7)));

        Assert.Contains("'seen'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("seen = '12:30:45'", 1)]
    [InlineData("seen > '09:00'", 1)]
    [InlineData("seen BETWEEN '13:00' AND '14:00'", 0)]
    public async Task GeoParquet_TimeOfDay_IsComparedAsATime(string where, int rows)
    {
        using var file = SeenFile(physicalType: 1, Plain(1, 45_045_000), writer => writer.WriteFieldInt32(6, 7));

        var set = await VectorPayloadReaders.ReadAsync(
            file, VectorPayloadFormat.GeoParquet, new VectorPayloadReadOptions { Query = new() { Where = where } });

        Assert.Equal(rows, set.Features.Count);
    }

    [Fact]
    public async Task GeoParquet_LastNanosecondOfTheDay_IsComparedAsATime()
    {
        using var file = SeenFile(physicalType: 2, Plain(2, 86_399_999_999_999), writer => WriteTimeLogicalType(writer, 7, unit: 3, isUtc: true));

        var set = await VectorPayloadReaders.ReadAsync(
            file, VectorPayloadFormat.GeoParquet, new VectorPayloadReadOptions { Query = new() { Where = "seen > '23:00'" } });

        Assert.Equal("23:59:59.999999999", Assert.Single(set.Features).Attributes["seen"].GetString());
    }

    [Theory]
    [InlineData("24:00")]
    [InlineData("2024-01-01T09:00:00")]
    [InlineData("09:00 PM")]
    public async Task GeoParquet_TimeOfDayComparedWithOtherText_IsRefused(string text)
    {
        using var file = SeenFile(physicalType: 1, Plain(1, 45_045_000), writer => writer.WriteFieldInt32(6, 7));
        var options = new VectorPayloadReadOptions { Query = new() { Where = $"seen < '{text}'" } };

        var error = await Assert.ThrowsAsync<ArgumentException>(
            () => VectorPayloadReaders.ReadAsync(file, VectorPayloadFormat.GeoParquet, options));

        Assert.Contains(text, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2_440_588, 0, "1970-01-01T00:00:00")]
    [InlineData(2_460_370, 45_045_250_000_001, "2024-02-29T12:30:45.250000001")]
    [InlineData(2_440_587, 86_399_000_000_000, "1969-12-31T23:59:59")]
    public async Task GeoParquet_Int96_IsReadAsATimestampWithoutAZone(int julianDay, long nanosecondsOfDay, string expected)
    {
        using var file = SeenFile(physicalType: 3, Int96(julianDay, nanosecondsOfDay), static _ => { });

        var set = await VectorPayloadReaders.ReadAsync(
            file, VectorPayloadFormat.GeoParquet, new VectorPayloadReadOptions { Query = new() { Where = $"seen = '{expected}Z'" } });

        Assert.Equal(expected, Assert.Single(set.Features).Attributes["seen"].GetString());
    }

    [Fact]
    public async Task GeoParquet_Int96OutsideTheCalendar_NamesTheColumn()
    {
        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => ReadSeenAsync(physicalType: 3, Int96(int.MaxValue, 0), static _ => { }));

        Assert.Contains("'seen'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BoundingBoxAcrossTheAntimeridian_StaysNarrow()
    {
        var file = Encoding.Latin1.GetString(BuildSyntheticGeoParquet(codec: 0))
            .Replace("[-158.0,21.0,-157.0,22.0]", "[ 177.0,21.0,-178.0,22.0]", StringComparison.Ordinal);

        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(new MemoryStream(Encoding.Latin1.GetBytes(file)));

        Assert.Equal(new Envelope(177, 182, 21, 22), metadata.Geo!.Columns["geometry"].BoundingBox);
    }

    private static byte[] Int96(int julianDay, long nanosecondsOfDay)
    {
        var plain = new byte[12];
        BinaryPrimitives.WriteInt64LittleEndian(plain, nanosecondsOfDay);
        BinaryPrimitives.WriteInt32LittleEndian(plain.AsSpan(8), julianDay);
        return plain;
    }

    private static byte[] Plain(int physicalType, long stored)
        => physicalType == 1 ? BitConverter.GetBytes((int)stored) : BitConverter.GetBytes(stored);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MaxPayloadBytes_ThatIsNotPositive_IsRefused(long limit)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new VectorPayloadReadOptions { MaxPayloadBytes = limit });

    [Fact]
    public async Task GeoParquet_TimestampAfterYear9999_NamesTheColumn()
    {
        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => ReadTimestampAsync(long.MaxValue, writer => writer.WriteFieldInt32(6, 9)));

        Assert.Contains("'seen'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "12345", 2, "123.45")]
    [InlineData(2, "-5", 3, "-0.005")]
    [InlineData(6, "-12345", 2, "-123.45")]
    [InlineData(6, "0", 0, "0")]
    public async Task GeoParquet_DecimalDeclaredByConvertedType_KeepsItsScale(
        int physicalType, string unscaled, int scale, string expected)
    {
        var value = System.Numerics.BigInteger.Parse(unscaled, System.Globalization.CultureInfo.InvariantCulture);
        var bigEndian = value.ToByteArray(isUnsigned: false, isBigEndian: true);
        byte[] plain = physicalType == 6 ? [(byte)bigEndian.Length, 0, 0, 0, .. bigEndian] : Plain(physicalType, (long)value);

        var actual = await ReadSeenAsync(physicalType, plain, writer => DeclareDecimal(writer, scale));

        Assert.Equal(expected, actual.GetRawText());
    }

    [Fact]
    public async Task GeoParquet_DecimalWithANegativeScale_NamesTheColumn()
    {
        var error = await Assert.ThrowsAsync<NotSupportedException>(
            () => ReadSeenAsync(physicalType: 1, Plain(1, 5), writer => DeclareDecimal(writer, scale: -2)));

        Assert.Contains("'seen'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public Task GeoParquet_FixedLengthDecimalWithoutALength_IsRefused()
        => Assert.ThrowsAsync<InvalidDataException>(
            () => ReadSeenAsync(physicalType: 7, Plain(1, 5), writer => DeclareDecimal(writer, scale: 2)));

    private static void DeclareDecimal(MiniThriftCompactWriter writer, int scale)
    {
        const int decimalConvertedType = 5;
        writer.WriteFieldInt32(6, decimalConvertedType);
        writer.WriteFieldInt32(7, scale);
        writer.WriteFieldInt32(8, 9);
    }

    private static void WriteTimeLogicalType(MiniThriftCompactWriter writer, short type, short unit, bool isUtc)
    {
        writer.WriteFieldStructBegin(10);
        writer.WriteFieldStructBegin(type);
        writer.WriteFieldBoolean(1, isUtc);
        writer.WriteFieldStructBegin(2);
        writer.WriteFieldStructBegin(unit);
        writer.WriteStructEnd();
        writer.WriteStructEnd();
        writer.WriteStructEnd();
        writer.WriteStructEnd();
    }

    private static Task<JsonElement> ReadTimestampAsync(long stored, Action<MiniThriftCompactWriter> declareType)
        => ReadSeenAsync(physicalType: 2, Plain(2, stored), declareType);

    private static async Task<JsonElement> ReadSeenAsync(int physicalType, byte[] plain, Action<MiniThriftCompactWriter> declareType)
    {
        using var file = SeenFile(physicalType, plain, declareType);
        var set = await VectorPayloadReaders.ReadAsync(file, VectorPayloadFormat.GeoParquet);
        return set.Features[0].Attributes["seen"];
    }

    private static MemoryStream SeenFile(int physicalType, byte[] plain, Action<MiniThriftCompactWriter> declareType)
    {
        var file = new MemoryStream();
        file.Write("PAR1"u8);
        var (offset, size) = WriteUncompressedDataPageV2(file, plain, numValues: 1);

        (string, int, long, long, int?)[] columns = [("seen", physicalType, offset, size, null)];
        using var footer = new MemoryStream();
        var writer = new MiniThriftCompactWriter(footer);
        writer.WriteFieldInt32(1, 2);
        WriteFooterSchema(writer, columns, declareType);
        writer.WriteFieldInt64(3, 1);
        WriteFooterRowGroup(writer, codec: 0, columns);
        writer.WriteStructEnd();

        footer.WriteTo(file);
        var footerLength = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(footerLength, (int)footer.Length);
        file.Write(footerLength);
        file.Write("PAR1"u8);
        file.Position = 0;
        return file;
    }

    private static byte[] BuildExtendedGeoParquet(uint uid = uint.MaxValue, int uidConvertedType = UnsignedInt32)
    {
        var wkb = new WKBWriter().Write(new Point(-157.5, 21.5));
        using var file = new MemoryStream();
        file.Write("PAR1"u8);

        var uidPlain = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(uidPlain, uid);
        var (uidOffset, uidCompSize) = WriteUncompressedDataPageV2(file, uidPlain, numValues: 1);

        var geomPlain = new byte[4 + wkb.Length];
        BinaryPrimitives.WriteInt32LittleEndian(geomPlain, wkb.Length);
        wkb.CopyTo(geomPlain, 4);
        var (geomOffset, geomCompSize) = WriteUncompressedDataPageV2(file, geomPlain, numValues: 1);

        const string geoJson = """
            {"version":"1.1.0","primary_column":"geometry","columns":{"geometry":{
             "encoding":"WKB","geometry_types":["Point"],"bbox":[-158.0,21.0,0.0,-157.0,22.0,100.0],"crs":null}}}
            """;
        var footerBytes = BuildParquetFooterBytes(
            codec: 2,
            geoJson,
            ("uid", 1, uidOffset, uidCompSize, (int?)uidConvertedType),
            ("geometry", 6, geomOffset, geomCompSize, (int?)null));

        file.Write(footerBytes);
        Span<byte> footerLen = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(footerLen, footerBytes.Length);
        file.Write(footerLen);
        file.Write("PAR1"u8);
        return file.ToArray();
    }

    private static (long Offset, long TotalSize) WriteUncompressedDataPageV2(Stream file, byte[] plainPayload, int numValues)
    {
        var offset = file.Position;
        using var hdr = new MemoryStream();
        var w = new MiniThriftCompactWriter(hdr);
        w.WriteFieldInt32(1, 3);
        w.WriteFieldInt32(2, plainPayload.Length);
        w.WriteFieldInt32(3, plainPayload.Length);
        w.WriteFieldStructBegin(8);
        w.WriteFieldInt32(1, numValues);
        w.WriteFieldInt32(4, 0);
        w.WriteFieldInt32(5, 0);
        w.WriteFieldInt32(6, 0);
        w.WriteFieldFalse(7);
        w.WriteStructEnd();
        w.WriteStructEnd();

        var hdrBytes = hdr.ToArray();
        file.Write(hdrBytes);
        file.Write(plainPayload);
        return (offset, hdrBytes.Length + plainPayload.Length);
    }

    private static byte[] BuildSyntheticGeoParquet(
        int codec,
        string city = "Honolulu",
        int geometrySrid = 0,
        string crs = """{"id":{"authority":"EPSG","code":4326}}""",
        string bbox = "[-158.0,21.0,-157.0,22.0]")
    {
        var wkb = new WKBWriter(ByteOrder.LittleEndian, handleSRID: geometrySrid > 0)
            .Write(new Point(-157.8583, 21.3069) { SRID = geometrySrid });
        using var file = new MemoryStream();
        file.Write("PAR1"u8);

        var idPlain = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(idPlain, 101L);
        var (idOffset, idCompSize) = WriteParquetDataPage(file, idPlain, codec, numValues: 1);

        var cityBytes = Encoding.UTF8.GetBytes(city);
        var cityPlain = new byte[4 + cityBytes.Length];
        BinaryPrimitives.WriteInt32LittleEndian(cityPlain, cityBytes.Length);
        cityBytes.CopyTo(cityPlain, 4);
        var (cityOffset, cityCompSize) = WriteParquetDataPage(file, cityPlain, codec, numValues: 1);

        var geomPlain = new byte[4 + wkb.Length];
        BinaryPrimitives.WriteInt32LittleEndian(geomPlain, wkb.Length);
        wkb.CopyTo(geomPlain, 4);
        var (geomOffset, geomCompSize) = WriteParquetDataPage(file, geomPlain, codec, numValues: 1);

        var footerBytes = BuildParquetFooterBytes(
            codec,
            $$$"""
            {"version":"1.1.0","primary_column":"geometry","columns":{"geometry":{
             "encoding":"WKB","geometry_types":["Point"],"bbox":{{{bbox}}},
             "crs":{{{crs}}}
            }}
            }
            """,
            ("id", 2, idOffset, idCompSize, (int?)null),
            ("city", 6, cityOffset, cityCompSize, (int?)0),
            ("geometry", 6, geomOffset, geomCompSize, (int?)null));

        file.Write(footerBytes);
        Span<byte> footerLen = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(footerLen, footerBytes.Length);
        file.Write(footerLen);
        file.Write("PAR1"u8);
        return file.ToArray();
    }

    private static (long Offset, long TotalSize) WriteParquetDataPage(Stream file, byte[] plainPayload, int codec, int numValues)
    {
        var offset = file.Position;
        var encoded = codec == 2 ? GzipCompress(plainPayload) : plainPayload;

        using var hdr = new MemoryStream();
        var w = new MiniThriftCompactWriter(hdr);
        w.WriteFieldInt32(1, 0);
        w.WriteFieldInt32(2, plainPayload.Length);
        w.WriteFieldInt32(3, encoded.Length);
        w.WriteFieldStructBegin(5);
        w.WriteFieldInt32(1, numValues);
        w.WriteFieldInt32(2, 0);
        w.WriteFieldInt32(3, 3);
        w.WriteFieldInt32(4, 3);
        w.WriteStructEnd();
        w.WriteStructEnd();

        var hdrBytes = hdr.ToArray();
        file.Write(hdrBytes);
        file.Write(encoded);
        return (offset, hdrBytes.Length + encoded.Length);
    }

    private static byte[] BuildParquetFooterBytes(
        int codec,
        string geoJson,
        params (string Name, int PhysicalType, long DataPageOffset, long TotalCompSize, int? ConvertedType)[] cols)
    {
        using var ms = new MemoryStream();
        var w = new MiniThriftCompactWriter(ms);
        w.WriteFieldInt32(1, 2);
        WriteFooterSchema(w, cols);
        w.WriteFieldInt64(3, 1);
        WriteFooterRowGroup(w, codec, cols);
        w.WriteFieldListBegin(5, 12, 1);
        w.PushStruct();
        w.WriteFieldString(1, "geo");
        w.WriteFieldString(2, geoJson);
        w.WriteStructEnd();
        w.WriteFieldString(6, "honua-test");
        w.WriteStructEnd();
        return ms.ToArray();
    }

    private static void WriteFooterSchema(
        MiniThriftCompactWriter w,
        (string Name, int PhysicalType, long DataPageOffset, long TotalCompSize, int? ConvertedType)[] cols,
        Action<MiniThriftCompactWriter>? declareType = null)
    {
        w.WriteFieldListBegin(2, 12, cols.Length + 1);
        w.PushStruct();
        w.WriteFieldString(4, "schema");
        w.WriteFieldInt32(5, cols.Length);
        w.WriteStructEnd();
        foreach (var col in cols)
        {
            w.PushStruct();
            w.WriteFieldInt32(1, col.PhysicalType);
            w.WriteFieldInt32(3, 0);
            w.WriteFieldString(4, col.Name);
            if (col.ConvertedType.HasValue)
            {
                w.WriteFieldInt32(6, col.ConvertedType.Value);
            }

            declareType?.Invoke(w);

            w.WriteStructEnd();
        }
    }

    private static void WriteFooterRowGroup(
        MiniThriftCompactWriter w,
        int codec,
        (string Name, int PhysicalType, long DataPageOffset, long TotalCompSize, int? ConvertedType)[] cols)
    {
        w.WriteFieldListBegin(4, 12, 1);
        w.PushStruct();
        w.WriteFieldListBegin(1, 12, cols.Length);
        foreach (var col in cols)
        {
            w.PushStruct();
            w.WriteFieldStructBegin(3);
            w.WriteFieldInt32(1, col.PhysicalType);
            w.WriteFieldListBegin(3, 8, 1);
            w.WriteString(col.Name);
            w.WriteFieldInt32(4, codec);
            w.WriteFieldInt64(5, 1);
            w.WriteFieldInt64(7, col.TotalCompSize);
            w.WriteFieldInt64(9, col.DataPageOffset);
            w.WriteStructEnd();
            w.WriteStructEnd();
        }

        w.WriteFieldInt64(3, 1);
        w.WriteStructEnd();
    }

    private static byte[] GzipCompress(byte[] input)
    {
        using var ms = new MemoryStream();
        using (var gzip = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(input);
        }

        return ms.ToArray();
    }

    [Fact]
    public async Task GeoParquet_ReadMetadataAsync_SeekableStreamReadsOnlyHeaderAndFooterAndParsesNativeSpatialTypes()
    {
        var payload = BuildNativeSpatialParquet(
            logicalFieldId: 23,
            crs: "OGC:CRS84",
            algorithm: 4,
            geoJson: null,
            paddingDataBytes: 65536);

        using var tracked = new TrackingSeekableStream(payload);
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(tracked);
        Assert.Equal(1, metadata.RowCount);
        var geogCol = Assert.Single(metadata.Columns, c => c.Name == "geom");
        Assert.Equal("GEOGRAPHY", geogCol.ConvertedType);
        Assert.Equal("OGC:CRS84", geogCol.Crs);
        Assert.Equal("KARNEY", geogCol.EdgeAlgorithm);
        Assert.True(tracked.TotalBytesRead < 4096, $"Expected footer-only read (<4096 bytes), but read {tracked.TotalBytesRead} bytes.");

        var geometryPayload = BuildNativeSpatialParquet(
            logicalFieldId: 22,
            crs: "EPSG:3857",
            algorithm: null,
            geoJson: null);
        using var geomStream = new MemoryStream(geometryPayload);
        var geomMetadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(geomStream);
        var geomCol = Assert.Single(geomMetadata.Columns, c => c.Name == "geom");
        Assert.Equal("GEOMETRY", geomCol.ConvertedType);
        Assert.Equal("EPSG:3857", geomCol.Crs);
        Assert.Null(geomCol.EdgeAlgorithm);
    }

    private static byte[] BuildNativeSpatialParquet(
        short logicalFieldId,
        string? crs,
        int? algorithm,
        string? geoJson,
        int codec = 0,
        int paddingDataBytes = 0)
    {
        var wkb = new WKBWriter().Write(new Point(-157.8583, 21.3069));
        using var file = new MemoryStream();
        file.Write("PAR1"u8);

        if (paddingDataBytes > 0)
        {
            file.Write(new byte[paddingDataBytes]);
        }

        var geomPlain = new byte[4 + wkb.Length];
        BinaryPrimitives.WriteInt32LittleEndian(geomPlain, wkb.Length);
        wkb.CopyTo(geomPlain, 4);
        var (geomOffset, geomCompSize) = WriteParquetDataPage(file, geomPlain, codec, numValues: 1);

        using var footer = new MemoryStream();
        var w = new MiniThriftCompactWriter(footer);
        w.WriteFieldInt32(1, 2);
        w.WriteFieldListBegin(2, 12, 2);
        w.PushStruct();
        w.WriteFieldString(4, "schema");
        w.WriteFieldInt32(5, 1);
        w.WriteStructEnd();
        w.PushStruct();
        w.WriteFieldInt32(1, 6);
        w.WriteFieldInt32(3, 0);
        w.WriteFieldString(4, "geom");
        w.WriteFieldStructBegin(10);
        w.WriteFieldStructBegin(logicalFieldId);
        if (crs is not null)
        {
            w.WriteFieldString(1, crs);
        }

        if (algorithm.HasValue)
        {
            w.WriteFieldInt32(2, algorithm.Value);
        }

        w.WriteStructEnd();
        w.WriteStructEnd();
        w.WriteStructEnd();

        w.WriteFieldInt64(3, 1);
        WriteFooterRowGroup(w, codec, [("geom", 6, geomOffset, geomCompSize, (int?)null)]);
        if (geoJson is not null)
        {
            w.WriteFieldListBegin(5, 12, 1);
            w.PushStruct();
            w.WriteFieldString(1, "geo");
            w.WriteFieldString(2, geoJson);
            w.WriteStructEnd();
        }

        w.WriteStructEnd();

        var footerBytes = footer.ToArray();
        file.Write(footerBytes);
        Span<byte> footerLen = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(footerLen, footerBytes.Length);
        file.Write(footerLen);
        file.Write("PAR1"u8);
        return file.ToArray();
    }

    private sealed class TrackingSeekableStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data, writable: false);

        public long TotalBytesRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position { get => _inner.Position; set => _inner.Position = value; }
        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = _inner.Read(buffer, offset, count);
            TotalBytesRead += read;
            return read;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = _inner.Read(buffer.Span);
            TotalBytesRead += read;
            return ValueTask.FromResult(read);
        }

        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class MiniThriftCompactWriter(Stream stream)
    {
        private readonly Stack<short> _lastFields = new([0]);

        public void PushStruct() => _lastFields.Push(0);
        public void WriteFieldFalse(short id) => WriteFieldBoolean(id, false);
        public void WriteFieldBoolean(short id, bool value) => WriteFieldHeader(id, (byte)(value ? 1 : 2));
        public void WriteFieldInt32(short id, int value) { WriteFieldHeader(id, 5); WriteVarUInt32((uint)((value << 1) ^ (value >> 31))); }
        public void WriteFieldInt64(short id, long value) { WriteFieldHeader(id, 6); WriteVarUInt64((ulong)((value << 1) ^ (value >> 63))); }
        public void WriteFieldString(short id, string value) { WriteFieldHeader(id, 8); WriteString(value); }
        public void WriteFieldStructBegin(short id) { WriteFieldHeader(id, 12); _lastFields.Push(0); }

        public void WriteFieldListBegin(short id, byte elemType, int count)
        {
            WriteFieldHeader(id, 9);
            if (count < 15)
            {
                stream.WriteByte((byte)((count << 4) | elemType));
            }
            else
            {
                stream.WriteByte((byte)(0xF0 | elemType));
                WriteVarUInt32((uint)count);
            }
        }

        public void WriteString(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            WriteVarUInt32((uint)bytes.Length);
            stream.Write(bytes);
        }

        public void WriteStructEnd()
        {
            stream.WriteByte(0);
            _lastFields.Pop();
        }

        private void WriteFieldHeader(short id, byte type)
        {
            var last = _lastFields.Pop();
            var delta = id - last;
            if (delta is > 0 and <= 15)
            {
                stream.WriteByte((byte)((delta << 4) | type));
            }
            else
            {
                stream.WriteByte(type);
                WriteVarUInt32((uint)((id << 1) ^ (id >> 15)));
            }

            _lastFields.Push(id);
        }

        private void WriteVarUInt32(uint v)
        {
            while (v >= 0x80)
            {
                stream.WriteByte((byte)((v & 0x7F) | 0x80));
                v >>= 7;
            }

            stream.WriteByte((byte)v);
        }

        private void WriteVarUInt64(ulong v)
        {
            while (v >= 0x80)
            {
                stream.WriteByte((byte)((v & 0x7F) | 0x80));
                v >>= 7;
            }

            stream.WriteByte((byte)v);
        }
    }
}
