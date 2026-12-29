// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal readonly ref struct FlatBufferTableReader
{
    private readonly ReadOnlySpan<byte> _buffer;
    private readonly int _tablePos;
    private readonly int _vtablePos;
    private readonly int _vtableSize;

    internal FlatBufferTableReader(ReadOnlySpan<byte> buffer, int tablePos)
    {
        if (tablePos < 0 || tablePos + 4 > buffer.Length)
        {
            throw new InvalidDataException("FlatBuffers table offset is out of bounds.");
        }

        var vtableOffset = BinaryPrimitives.ReadInt32LittleEndian(buffer[tablePos..]);
        var vtablePos = checked(tablePos - vtableOffset);
        if (vtablePos < 0 || vtablePos + 4 > buffer.Length)
        {
            throw new InvalidDataException("FlatBuffers vtable offset is out of bounds.");
        }

        var vtableSize = BinaryPrimitives.ReadUInt16LittleEndian(buffer[vtablePos..]);
        if (vtableSize < 4 || vtablePos + vtableSize > buffer.Length)
        {
            throw new InvalidDataException("FlatBuffers vtable size is out of bounds.");
        }

        _buffer = buffer;
        _tablePos = tablePos;
        _vtablePos = vtablePos;
        _vtableSize = vtableSize;
    }

    internal static FlatBufferTableReader ReadRoot(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < 4)
        {
            throw new InvalidDataException("FlatBuffers message is shorter than 4 bytes.");
        }

        var rootOffset = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        if (rootOffset > (uint)(buffer.Length - 4))
        {
            throw new InvalidDataException("FlatBuffers root table offset is out of bounds.");
        }

        return new FlatBufferTableReader(buffer, (int)rootOffset);
    }

    internal bool TryGetFieldPos(int slot, out int fieldPos)
    {
        var vtableFieldOffset = 4 + (slot * 2);
        if (vtableFieldOffset + 2 > _vtableSize)
        {
            fieldPos = 0;
            return false;
        }

        var relativeOffset = BinaryPrimitives.ReadUInt16LittleEndian(_buffer[(_vtablePos + vtableFieldOffset)..]);
        if (relativeOffset == 0)
        {
            fieldPos = 0;
            return false;
        }

        fieldPos = checked(_tablePos + relativeOffset);
        return fieldPos >= 0 && fieldPos < _buffer.Length;
    }

    internal byte ReadByte(int slot, byte defaultValue = 0)
        => TryGetFieldPos(slot, out var pos) ? _buffer[pos] : defaultValue;

    internal bool ReadBoolOrFalse(int slot)
        => TryGetFieldPos(slot, out var pos) && _buffer[pos] != 0;

    internal bool ReadBoolOrTrue(int slot)
        => !TryGetFieldPos(slot, out var pos) || _buffer[pos] != 0;

    internal ushort ReadUInt16(int slot, ushort defaultValue = 0)
        => TryGetFieldPos(slot, out var pos) && pos + 2 <= _buffer.Length
            ? BinaryPrimitives.ReadUInt16LittleEndian(_buffer[pos..])
            : defaultValue;

    internal int ReadInt32(int slot, int defaultValue = 0)
        => TryGetFieldPos(slot, out var pos) && pos + 4 <= _buffer.Length
            ? BinaryPrimitives.ReadInt32LittleEndian(_buffer[pos..])
            : defaultValue;

    internal ulong ReadUInt64(int slot, ulong defaultValue = 0)
        => TryGetFieldPos(slot, out var pos) && pos + 8 <= _buffer.Length
            ? BinaryPrimitives.ReadUInt64LittleEndian(_buffer[pos..])
            : defaultValue;

    internal string? ReadString(int slot)
    {
        if (!TryGetVectorHeader(slot, out var dataPos, out var length))
        {
            return null;
        }

        if (checked(dataPos + length) > _buffer.Length)
        {
            throw new InvalidDataException("FlatBuffers string extends past message bounds.");
        }

        return Encoding.UTF8.GetString(_buffer.Slice(dataPos, length));
    }

    internal ReadOnlySpan<byte> ReadByteVector(int slot)
    {
        if (!TryGetVectorHeader(slot, out var dataPos, out var length))
        {
            return ReadOnlySpan<byte>.Empty;
        }

        if (checked(dataPos + length) > _buffer.Length)
        {
            throw new InvalidDataException("FlatBuffers byte vector extends past message bounds.");
        }

        return _buffer.Slice(dataPos, length);
    }

    internal uint[] ReadUInt32Vector(int slot)
    {
        if (!TryGetVectorHeader(slot, out var dataPos, out var count))
        {
            return [];
        }

        if (count > _buffer.Length / 4 || dataPos > _buffer.Length - (count * 4))
        {
            throw new InvalidDataException("FlatBuffers uint32 vector extends past message bounds.");
        }

        var result = new uint[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = BinaryPrimitives.ReadUInt32LittleEndian(_buffer[(dataPos + (i * 4))..]);
        }

        return result;
    }

    internal double[] ReadDoubleVector(int slot)
    {
        if (!TryGetVectorHeader(slot, out var dataPos, out var count))
        {
            return [];
        }

        if (count > _buffer.Length / 8 || dataPos > _buffer.Length - (count * 8))
        {
            throw new InvalidDataException("FlatBuffers double vector extends past message bounds.");
        }

        var result = new double[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = BinaryPrimitives.ReadDoubleLittleEndian(_buffer[(dataPos + (i * 8))..]);
        }

        return result;
    }

    internal bool TryReadTable(int slot, out FlatBufferTableReader nested)
    {
        if (!TryGetFieldPos(slot, out var pos) || pos + 4 > _buffer.Length)
        {
            nested = default;
            return false;
        }

        var offset = BinaryPrimitives.ReadUInt32LittleEndian(_buffer[pos..]);
        var target = ResolveForwardOffset(pos, offset);
        nested = new FlatBufferTableReader(_buffer, target);
        return true;
    }

    internal bool TryGetTableVector(int slot, out int dataPos, out int count)
        => TryGetVectorHeader(slot, out dataPos, out count);

    internal FlatBufferTableReader ReadTableVectorElement(int dataPos, int index)
    {
        var elementOffsetPos = checked(dataPos + (index * 4));
        if (elementOffsetPos + 4 > _buffer.Length)
        {
            throw new InvalidDataException("FlatBuffers table vector element is out of bounds.");
        }

        var relative = BinaryPrimitives.ReadUInt32LittleEndian(_buffer[elementOffsetPos..]);
        var target = ResolveForwardOffset(elementOffsetPos, relative);
        return new FlatBufferTableReader(_buffer, target);
    }

    private bool TryGetVectorHeader(int slot, out int dataPos, out int count)
    {
        if (!TryGetFieldPos(slot, out var pos) || pos + 4 > _buffer.Length)
        {
            dataPos = 0;
            count = 0;
            return false;
        }

        var relative = BinaryPrimitives.ReadUInt32LittleEndian(_buffer[pos..]);
        var vectorPos = ResolveForwardOffset(pos, relative);
        if (vectorPos + 4 > _buffer.Length)
        {
            throw new InvalidDataException("FlatBuffers vector header is out of bounds.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(_buffer[vectorPos..]);
        if (length > int.MaxValue)
        {
            throw new InvalidDataException("FlatBuffers vector length exceeds supported bounds.");
        }

        dataPos = vectorPos + 4;
        count = (int)length;
        return true;
    }

    private int ResolveForwardOffset(int pos, uint relative)
    {
        if (relative > (uint)(_buffer.Length - pos))
        {
            throw new InvalidDataException("FlatBuffers offset is out of bounds.");
        }

        return pos + (int)relative;
    }
}
