// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.IO.Compression;
using System.Security.Cryptography;
using Honua.Sdk.Geometry.Vector.Internal;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class ParquetPageGuardTests
{
    private const int MaxBytes = 1024;

    // Block of 128 values in 4 miniblocks, one value in all, and that value is 7.
    private static readonly byte[] OneDelta = [0x80, 0x01, 0x04, 0x01, 0x0E];

    [Fact]
    public void ThriftStructs_NestedTooDeep_AreInvalid()
    {
        const byte structInFieldOne = 0x1C;

        Assert.Equal(20, SkipStructs([.. Enumerable.Repeat(structInFieldOne, 9), .. new byte[11]]));
        Assert.Throws<InvalidDataException>(() => SkipStructs([.. Enumerable.Repeat(structInFieldOne, 400_000)]));

        static int SkipStructs(byte[] metadata)
        {
            const byte structType = 12;
            var reader = new ThriftCompactReader(metadata);
            reader.SkipValue(structType);
            reader.SkipValue(structType);
            return reader.Position;
        }
    }

    [Fact]
    public void DeltaPage_ThatIsWhole_IsRead()
        => Assert.Equal([7, 0, 0, 0], ParquetPlainValues.FromDeltaIntegers(OneDelta, 1, sizeof(int)));

    [Theory]
    [InlineData(new byte[] { }, 1)]
    [InlineData(new byte[] { 0x80, 0x01, 0x04, 0x01, 0x0E }, 2)]
    [InlineData(new byte[] { 0x80, 0x01, 0x00, 0x01, 0x0E }, 1)]
    [InlineData(new byte[] { 0x81, 0x01, 0x04, 0x01, 0x0E }, 1)]
    [InlineData(new byte[] { 0x80, 0x01, 0x04, 0x02, 0x0E }, 2)]
    [InlineData(new byte[] { 0x80, 0x01, 0x04, 0x02, 0x0E, 0x00, 0x01, 0x00 }, 2)]
    [InlineData(new byte[] { 0x80, 0x01, 0x04, 0x02, 0x0E, 0x00, 0x41, 0x00, 0x00, 0x00 }, 2)]
    [InlineData(new byte[] { 0x80, 0x01, 0x04, 0x02, 0x0E, 0x00, 0x20, 0x00, 0x00, 0x00, 0x01 }, 2)]
    public void DeltaPage_WithABrokenHeaderOrMissingBytes_Throws(byte[] page, int count)
        => Assert.Throws<InvalidDataException>(() => ParquetPlainValues.FromDeltaIntegers(page, count, sizeof(int)));

    [Theory]
    [InlineData(0x0D, 0)]
    [InlineData(0x0E, 6)]
    [InlineData(0x0E, 7)]
    public void DeltaLengths_AreCheckedAgainstTheBytesThatFollow(byte zigZagLength, int byteCount)
    {
        byte[] page = [.. OneDelta[..4], zigZagLength, .. new byte[byteCount]];

        if (zigZagLength == 0x0E && byteCount == 7)
        {
            Assert.Equal(sizeof(int) + 7, ParquetPlainValues.FromDeltaLengthByteArrays(page, 1, MaxBytes).Length);
            return;
        }

        Assert.Throws<InvalidDataException>(() => ParquetPlainValues.FromDeltaLengthByteArrays(page, 1, MaxBytes));
    }

    [Fact]
    public void DeltaLengths_AboveTheSizeLimit_Throw()
    {
        byte[] page = [.. OneDelta, .. new byte[7]];

        Assert.Throws<InvalidDataException>(() => ParquetPlainValues.FromDeltaLengthByteArrays(page, 1, maxBytes: 10));
    }

    [Fact]
    public void DeltaByteArray_ThatRepeatsBytesOfNoEarlierValue_Throws()
        => Assert.Throws<InvalidDataException>(
            () => ParquetPlainValues.FromDeltaByteArrays([.. OneDelta, .. OneDelta, .. new byte[7]], 1, MaxBytes));

    [Fact]
    public void ByteStreamSplit_WithMissingBytes_Throws()
        => Assert.Throws<InvalidDataException>(() => ParquetPlainValues.FromByteStreamSplit(new byte[7], 1, sizeof(double)));

    [Fact]
    public void RunLengthBooleans_ReadRepeatedAndPackedRuns()
        => Assert.Equal(
            [true, true, true, false, true, false, false],
            ParquetPageDecoder.ReadRunLengthBooleans([4, 0, 0, 0, 0x06, 1, 0x03, 0b0010], 7));

    [Theory]
    [InlineData(new byte[] { 2, 0, 0 }, 1)]
    [InlineData(new byte[] { 2, 0, 0, 0, 0x06, 1 }, 4)]
    [InlineData(new byte[] { 1, 0, 0, 0, 0x06 }, 3)]
    [InlineData(new byte[] { 9, 0, 0, 0, 0x06, 1 }, 3)]
    [InlineData(new byte[] { 255, 255, 255, 255, 0x06, 1 }, 3)]
    public void RunLengthBooleans_ThatEndEarly_Throw(byte[] page, int count)
        => Assert.Throws<InvalidDataException>(() => ParquetPageDecoder.ReadRunLengthBooleans(page, count));

    [Theory]
    [InlineData(new byte[] { 0 }, "a,a,a")]
    [InlineData(new byte[] { 1, 0x06, 1 }, "b,b,b")]
    [InlineData(new byte[] { 1, 0x03, 0b0101 }, "b,a,b")]
    public void DictionaryIndices_NameTheirEntries(byte[] page, string expected)
        => Assert.Equal(expected.Split(','), ParquetPageDecoder.ReadDictionaryIndices(page, 3, ["a", "b"]));

    [Theory]
    [InlineData(new byte[] { }, 2)]
    [InlineData(new byte[] { 0 }, 0)]
    [InlineData(new byte[] { 2, 0x06, 2 }, 2)]
    [InlineData(new byte[] { 32, 0x06, 255, 255, 255, 255 }, 2)]
    [InlineData(new byte[] { 33, 0x06, 0, 0, 0, 0, 0 }, 2)]
    [InlineData(new byte[] { 1, 0x04, 1 }, 2)]
    [InlineData(new byte[] { 9, 0x06, 1 }, 2)]
    public void DictionaryIndices_ThatNameNoEntryOrEndEarly_Throw(byte[] page, int entries)
        => Assert.Throws<InvalidDataException>(() => ParquetPageDecoder.ReadDictionaryIndices(page, 3, new object?[entries]));

    [Fact]
    public void PlainValues_ThatEndEarly_Throw()
    {
        Assert.Throws<InvalidDataException>(() => ParquetPageDecoder.ReadPlainBooleans([0xFF], 9));
        Assert.Throws<InvalidDataException>(() => ParquetPageDecoder.ReadFixedWidth([1, 2, 3, 4, 5], 2, 4, static bytes => bytes[0]));
        Assert.Throws<InvalidDataException>(() => ParquetPageDecoder.ReadPlainByteArrays([2, 0, 0, 0, 65], 1));
        Assert.Throws<InvalidDataException>(() => ParquetPageDecoder.ReadPlainByteArrays([1, 0, 0, 0, 65, 1, 0, 0], 2));
        Assert.Throws<InvalidDataException>(() => ParquetPageDecoder.ReadPlainByteArrays([255, 255, 255, 255], 1));
    }

    [Fact]
    public void UncompressedPage_OfAnotherSizeThanItsHeaderSays_Throws()
        => Assert.Throws<InvalidDataException>(
            () => ParquetThriftFooterParser.DecompressPage([1, 2], ParquetThriftFooterParser.CodecUncompressed, 3, MaxBytes));

    [Theory]
    [InlineData(ParquetThriftFooterParser.CodecGzip)]
    [InlineData(ParquetThriftFooterParser.CodecZstd)]
    public void CompressedPage_ThatIsCutShort_Throws(int codec)
    {
        var values = RandomNumberGenerator.GetBytes(MaxBytes);
        var page = Compress(values, codec);

        Assert.Equal(values, ParquetThriftFooterParser.DecompressPage(page, codec, values.Length, MaxBytes));
        Assert.Throws<InvalidDataException>(
            () => ParquetThriftFooterParser.DecompressPage(page.AsSpan(0, page.Length / 2), codec, values.Length, MaxBytes));
    }

    [Fact]
    public void ThriftBoolList_ConsumesOneBytePerElement_AndRejectsHugeCountFast()
    {
        byte[] valid = [0x32, 0x01, 0x02, 0x01];
        var reader = new ThriftCompactReader(valid);
        reader.SkipValue(9);
        Assert.Equal(valid.Length, reader.Position);

        byte[] huge = [0xF2, 0x80, 0x94, 0xEB, 0xDC, 0x03];
        Assert.Throws<InvalidDataException>(() =>
        {
            var r = new ThriftCompactReader(huge);
            r.SkipValue(9);
        });
    }

    [Fact]
    public void ThriftVarint_WithOverflowHighBits_ThrowsInvalidData()
    {
        byte[] overflow = [0x80, 0x80, 0x80, 0x80, 0x10];
        Assert.Throws<InvalidDataException>(() =>
        {
            var reader = new ThriftCompactReader(overflow);
            _ = reader.ReadInt32();
        });
    }

    [Fact]
    public void DictionaryIndices_WithOverflowingVarintHeader_ThrowsInvalidData()
    {
        byte[] crafted = [1, 0x80, 0x80, 0x80, 0x80, 0x12, 0x00];
        Assert.Throws<InvalidDataException>(() => ParquetPageDecoder.ReadDictionaryIndices(crafted, 1, ["a", "b"]));
    }

    [Fact]
    public void FlatBufferTableReader_OverflowVectorAndNegativeOffset_ThrowInvalidData()
    {
        byte[] crafted =
        [
            0x08, 0x00, 0x00, 0x00, // root offset = 8
            0x06, 0x00, 0x08, 0x00, // vtable size = 6, table size = 8
            0x04, 0x00,             // slot 0 rel offset = 4 (at pos 12)
            0x00, 0x00,             // padding
            0x04, 0x00, 0x00, 0x00, // vtable soffset = 4
            0x04, 0x00, 0x00, 0x00, // slot 0 relative offset -> vector at pos 16 (actually offset 4 from pos 12)
            0x00, 0x00, 0x00, 0x40, // count = 0x40000000 (count * 4 overflows int32)
        ];
        // Fix root to point to table at pos 12, vtable at pos 4 (soffset = 8)
        crafted[0] = 0x0C;
        crafted[12] = 0x08;
        Assert.Throws<InvalidDataException>(() =>
        {
            var table = FlatBufferTableReader.ReadRoot(crafted);
            _ = table.ReadUInt32Vector(0);
        });

        byte[] backward =
        [
            0x0C, 0x00, 0x00, 0x00,
            0x06, 0x00, 0x08, 0x00,
            0x04, 0x00,
            0x00, 0x00,
            0x08, 0x00, 0x00, 0x00,
            0xF8, 0xFF, 0xFF, 0xFF, // relative uint offset >= 0x80000000
        ];
        Assert.Throws<InvalidDataException>(() =>
        {
            var table = FlatBufferTableReader.ReadRoot(backward);
            _ = table.TryReadTable(0, out _);
        });
    }

    private static byte[] Compress(byte[] values, int codec)
    {
        using var output = new MemoryStream();
        using (Stream stream = codec == ParquetThriftFooterParser.CodecGzip
            ? new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true)
            : new ZstandardStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            stream.Write(values);
        }

        return output.ToArray();
    }
}
