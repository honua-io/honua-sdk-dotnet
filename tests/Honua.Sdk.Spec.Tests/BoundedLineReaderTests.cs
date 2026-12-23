// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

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
    public async Task ReadLineAsync_SplitsLinesAsStringReaderDoes(string text)
    {
        foreach (var chunk in new[] { 1, 2, 4096 })
        {
            var expected = new StringReader(text);
            var actual = new BoundedLineReader(new ChunkedReader(text, chunk), () => new InvalidOperationException());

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
    public async Task ReadLineAsync_LineOverTheLimit_Throws()
    {
        var atLimit = new BoundedLineReader(new ChunkedReader("12345\n", 2), () => new InvalidOperationException());
        var overLimit = new BoundedLineReader(new ChunkedReader("123456", 2), () => new InvalidOperationException());

        Assert.Equal("12345", await atLimit.ReadLineAsync(5, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => overLimit.ReadLineAsync(5, CancellationToken.None).AsTask());
    }

    private sealed class ChunkedReader(string text, int chunk) : StringReader(text)
    {
        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
            => base.ReadAsync(buffer[..Math.Min(chunk, buffer.Length)], cancellationToken);
    }
}
