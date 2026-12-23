// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Xunit;

namespace Honua.Sdk.Spec.Tests;

public sealed class BoundedLineReaderTests
{
    [Theory]
    [InlineData("")]
    [InlineData("one")]
    [InlineData("one\n")]
    [InlineData("one\ntwo\r\nthree\rfour")]
    [InlineData("\r\n\r\n\n\r\r\n")]
    [InlineData("one\r")]
    [InlineData("\none\r\n\n")]
    [InlineData("\uFEFFone\ntwo")]
    [InlineData("\uFEFF")]
    [InlineData("é€😀\n😀")]
    public async Task ReadLineAsync_SplitsLinesAsStreamReaderDoes(string text)
    {
        foreach (var chunk in new[] { 1, 2, 4096 })
        {
            using var expected = new StreamReader(new ChunkedStream(text, chunk));
            var actual = new BoundedLineReader(new ChunkedStream(text, chunk), () => new InvalidOperationException());

            string? line;
            do
            {
                line = await expected.ReadLineAsync();
                Assert.Equal(line, await actual.ReadLineAsync(10, CancellationToken.None));
            }
            while (line is not null);
        }
    }

    [Fact]
    public async Task ReadLineAsync_TextCutInsideACharacter_EndsAsStreamReaderDoes()
    {
        byte[] cut = [.. "one\ntw"u8, 0xE2, 0x82];
        using var expected = new StreamReader(new MemoryStream(cut));
        var actual = new BoundedLineReader(new MemoryStream(cut), () => new InvalidOperationException());

        for (var line = 0; line < 3; line++)
        {
            Assert.Equal(await expected.ReadLineAsync(), await actual.ReadLineAsync(10, CancellationToken.None));
        }
    }

    [Fact]
    public async Task ReadLineAsync_LineOverTheLimit_Throws()
    {
        var atLimit = new BoundedLineReader(new ChunkedStream("12345\n", 2), () => new InvalidOperationException());
        var overLimit = new BoundedLineReader(new ChunkedStream("123456", 2), () => new InvalidOperationException());

        Assert.Equal("12345", await atLimit.ReadLineAsync(5, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => overLimit.ReadLineAsync(5, CancellationToken.None).AsTask());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(4096)]
    public async Task ReadLineAsync_Comment_IsReducedToItsMark(int chunk)
    {
        var reader = new BoundedLineReader(new ChunkedStream(": 123456data: 7\ndata:\n", chunk), () => new InvalidOperationException());

        Assert.Equal(":", await reader.ReadLineAsync(5, CancellationToken.None));
        Assert.Equal("data:", await reader.ReadLineAsync(5, CancellationToken.None));
        Assert.Null(await reader.ReadLineAsync(5, CancellationToken.None));
    }

    [Fact]
    public async Task ReadLineAsync_LongLineInSmallPieces_IsReadInTimeProportionalToItsLength()
    {
        const int length = 48 * 1024 * 1024;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var reader = new BoundedLineReader(new RepeatingStream(length, pieceBytes: 64), () => new InvalidOperationException());

        var line = await reader.ReadLineAsync(length, deadline.Token);

        Assert.Equal(length, line?.Length);
    }

    private sealed class RepeatingStream(int length, int pieceBytes) : MemoryStream
    {
        private int _left = length;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(Math.Min(pieceBytes, buffer.Length), _left);
            buffer.Span[..count].Fill((byte)'x');
            _left -= count;
            return ValueTask.FromResult(count);
        }
    }

    private sealed class ChunkedStream(string text, int chunk) : MemoryStream(Encoding.UTF8.GetBytes(text))
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => base.ReadAsync(buffer[..Math.Min(chunk, buffer.Length)], cancellationToken);
    }
}
