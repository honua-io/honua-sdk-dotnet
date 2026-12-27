// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal ref struct ThriftCompactReader(ReadOnlySpan<byte> buffer)
{
    private const int DeepestNesting = 64;

    private readonly ReadOnlySpan<byte> _buffer = buffer;

    private int _depth;

    internal int Position { get; private set; }

    internal bool TryReadFieldHeader(ref short lastFieldId, out short fieldId, out byte fieldType)
    {
        var header = ReadByte();
        if (header == 0)
        {
            fieldId = 0;
            fieldType = 0;
            return false;
        }

        var delta = (header & 0xF0) >> 4;
        fieldType = (byte)(header & 0x0F);
        fieldId = delta == 0 ? (short)ReadZigZagInt32() : (short)(lastFieldId + delta);
        lastFieldId = fieldId;
        return true;
    }

    internal int ReadInt32() => ReadZigZagInt32();

    internal long ReadInt64() => ReadZigZagInt64();

    internal string ReadString()
    {
        var length = (int)ReadVarUInt32();
        EnsureRemaining(length);
        var value = Encoding.UTF8.GetString(_buffer.Slice(Position, length));
        Position += length;
        return value;
    }

    internal (byte ElementType, int Count) ReadListHeader()
    {
        var sizeAndType = ReadByte();
        var size = (sizeAndType >> 4) & 0x0F;
        var elemType = (byte)(sizeAndType & 0x0F);
        if (size == 15)
        {
            size = (int)ReadVarUInt32();
        }

        return (elemType, size);
    }

    // The containers are skipped recursively, and a stack overflow cannot be caught.
    internal void SkipValue(byte type)
    {
        if (++_depth > DeepestNesting)
        {
            throw new InvalidDataException($"The Thrift metadata nests values deeper than {DeepestNesting} levels.");
        }

        switch (type)
        {
            case 1 or 2: break;
            case 3: ReadByte(); break;
            case 4 or 5: _ = ReadZigZagInt32(); break;
            case 6: _ = ReadZigZagInt64(); break;
            case 7: EnsureRemaining(8); Position += 8; break;
            case 8: var len = (int)ReadVarUInt32(); EnsureRemaining(len); Position += len; break;
            case 9 or 10: SkipList(); break;
            case 11: SkipMap(); break;
            case 12: SkipStruct(); break;
            default: throw new InvalidDataException($"Unsupported Thrift compact field type: {type}.");
        }

        _depth--;
    }

    private void SkipList()
    {
        var (elemType, count) = ReadListHeader();
        if (count < 0 || count > _buffer.Length - Position)
        {
            throw new InvalidDataException("Parquet Thrift list length exceeds remaining metadata bytes.");
        }

        for (var i = 0; i < count; i++)
        {
            SkipCollectionElement(elemType);
        }
    }

    private void SkipMap()
    {
        var mapSize = (int)ReadVarUInt32();
        if (mapSize < 0)
        {
            throw new InvalidDataException("Parquet Thrift map length is invalid.");
        }

        if (mapSize == 0)
        {
            return;
        }

        var kvTypes = ReadByte();
        if (mapSize > (_buffer.Length - Position) / 2)
        {
            throw new InvalidDataException("Parquet Thrift map length exceeds remaining metadata bytes.");
        }

        var kType = (byte)((kvTypes >> 4) & 0x0F);
        var vType = (byte)(kvTypes & 0x0F);
        for (var i = 0; i < mapSize; i++)
        {
            SkipCollectionElement(kType);
            SkipCollectionElement(vType);
        }
    }

    // In Thrift compact protocol, bool elements inside lists/sets/maps occupy 1 byte each.
    private void SkipCollectionElement(byte type)
    {
        if (type is 1 or 2)
        {
            ReadByte();
            return;
        }

        SkipValue(type);
    }

    private void SkipStruct()
    {
        short last = 0;
        while (TryReadFieldHeader(ref last, out _, out var ft))
        {
            SkipValue(ft);
        }
    }

    internal byte ReadByte()
    {
        EnsureRemaining(1);
        return _buffer[Position++];
    }

    private uint ReadVarUInt32()
    {
        uint result = 0;
        var shift = 0;
        while (true)
        {
            var b = ReadByte();
            if (shift == 28 && b > 0x0F)
            {
                throw new InvalidDataException("Parquet Thrift varint32 overflow.");
            }

            result |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                return result;
            }

            shift += 7;
        }
    }

    private ulong ReadVarUInt64()
    {
        ulong result = 0;
        var shift = 0;
        while (true)
        {
            var b = ReadByte();
            if (shift == 63 && b > 0x01)
            {
                throw new InvalidDataException("Parquet Thrift varint64 overflow.");
            }

            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                return result;
            }

            shift += 7;
        }
    }

    private int ReadZigZagInt32()
    {
        var n = ReadVarUInt32();
        return (int)(n >> 1) ^ -(int)(n & 1);
    }

    private long ReadZigZagInt64()
    {
        var n = ReadVarUInt64();
        return (long)(n >> 1) ^ -(long)(n & 1);
    }

    private void EnsureRemaining(int count)
    {
        if (count < 0 || Position + count > _buffer.Length)
        {
            throw new InvalidDataException("Unexpected end of Parquet Thrift metadata buffer.");
        }
    }
}
