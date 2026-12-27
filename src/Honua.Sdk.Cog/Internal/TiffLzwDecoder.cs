// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Cog.Exceptions;

namespace Honua.Sdk.Cog.Internal;

internal static class TiffLzwDecoder
{
    private const int ClearCode = 256;
    private const int EndOfInfoCode = 257;
    private const int FirstDynamicCode = 258;
    private const int MaxTableSize = 4096;
    private const int InitialCodeWidth = 9;
    private const int MaxCodeWidth = 12;

    internal static byte[] Decompress(ReadOnlySpan<byte> compressed, int maxBytes)
    {
        if (maxBytes < 0)
        {
            throw new HonuaCogException("invalid-metadata", $"LZW byte limit ({maxBytes}) cannot be negative.");
        }

        var reader = new MsbBitReader(compressed);
        using var state = new DecoderState(maxBytes);
        var prevCode = -1;

        while (reader.TryReadCode(state.CodeWidth, out var code))
        {
            if (code == EndOfInfoCode)
            {
                break;
            }

            if (code == ClearCode)
            {
                state.Reset();
                prevCode = -1;
                continue;
            }

            var entry = state.ResolveEntry(code, prevCode);
            state.Emit(entry);
            if (prevCode >= 0)
            {
                state.AddDynamicEntry(prevCode, entry[0]);
            }

            prevCode = code;
        }

        return state.ToArray();
    }

    private sealed class DecoderState(int maxBytes) : IDisposable
    {
        private readonly List<byte[]> _table = CreateBaseTable();
        private readonly MemoryStream _output = new(Math.Min(maxBytes, 65_536));

        public void Dispose() => _output.Dispose();

        internal int CodeWidth { get; private set; } = InitialCodeWidth;

        internal void Reset()
        {
            _table.RemoveRange(FirstDynamicCode, _table.Count - FirstDynamicCode);
            CodeWidth = InitialCodeWidth;
        }

        internal byte[] ResolveEntry(int code, int prevCode)
        {
            if (code < _table.Count)
            {
                return _table[code];
            }

            if (code == _table.Count && prevCode >= 0 && prevCode < _table.Count)
            {
                var prev = _table[prevCode];
                var extended = new byte[prev.Length + 1];
                prev.CopyTo(extended, 0);
                extended[^1] = prev[0];
                return extended;
            }

            throw new HonuaCogException("decoder-failed", $"Invalid TIFF LZW code {code} (table size {_table.Count}).");
        }

        internal void Emit(byte[] entry)
        {
            if (_output.Length + entry.Length > maxBytes)
            {
                throw new HonuaCogException("byte-limit-exceeded", "Decompressed LZW COG tile exceeded expected byte bound.");
            }

            _output.Write(entry, 0, entry.Length);
        }

        internal void AddDynamicEntry(int prevCode, byte nextByte)
        {
            if (_table.Count >= MaxTableSize)
            {
                return;
            }

            var prev = _table[prevCode];
            var combined = new byte[prev.Length + 1];
            prev.CopyTo(combined, 0);
            combined[^1] = nextByte;
            _table.Add(combined);

            // TIFF 6.0 LZW switches width one code early (at 511, 1023, 2047).
            if (CodeWidth < MaxCodeWidth && _table.Count == (1 << CodeWidth) - 1)
            {
                CodeWidth++;
            }
        }

        internal byte[] ToArray() => _output.ToArray();

        private static List<byte[]> CreateBaseTable()
        {
            var table = new List<byte[]>(MaxTableSize);
            for (var i = 0; i < 256; i++)
            {
                table.Add([(byte)i]);
            }

            table.Add([]);
            table.Add([]);
            return table;
        }
    }

    private ref struct MsbBitReader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _bytePos;
        private int _bitBuffer;
        private int _bitsInBuffer;

        internal bool TryReadCode(int width, out int code)
        {
            while (_bitsInBuffer < width)
            {
                if (_bytePos >= _data.Length)
                {
                    code = 0;
                    return false;
                }

                _bitBuffer = (_bitBuffer << 8) | _data[_bytePos++];
                _bitsInBuffer += 8;
            }

            var shift = _bitsInBuffer - width;
            code = (_bitBuffer >> shift) & ((1 << width) - 1);
            _bitsInBuffer = shift;
            _bitBuffer &= (1 << shift) - 1;
            return true;
        }
    }
}
