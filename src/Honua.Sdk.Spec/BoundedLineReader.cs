// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;

namespace Honua.Sdk.Spec;

// Splits lines as TextReader.ReadLine does, but stops at a length limit instead of buffering a line of any size.
internal sealed class BoundedLineReader(TextReader reader, Func<Exception> lineTooLong)
{
    private readonly char[] _buffer = new char[4096];
    private ReadOnlyMemory<char> _unread;
    private bool _lastLineEndedWithCarriageReturn;

    public async ValueTask<string?> ReadLineAsync(long maxLength, CancellationToken cancellationToken)
    {
        var line = new StringBuilder();
        while (await HasMoreAsync(cancellationToken).ConfigureAwait(false))
        {
            var end = _unread.Span.IndexOfAny('\r', '\n');
            var part = end < 0 ? _unread : _unread[..end];
            if ((long)line.Length + part.Length > maxLength)
            {
                throw lineTooLong();
            }

            line.Append(part);
            if (end >= 0)
            {
                _lastLineEndedWithCarriageReturn = _unread.Span[end] == '\r';
                _unread = _unread[(end + 1)..];
                return line.ToString();
            }

            _unread = default;
        }

        return line.Length > 0 ? line.ToString() : null;
    }

    private async ValueTask<bool> HasMoreAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            if (_unread.IsEmpty)
            {
                var read = await reader.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return false;
                }

                _unread = _buffer.AsMemory(0, read);
            }

            var skipLineFeed = _lastLineEndedWithCarriageReturn && _unread.Span[0] == '\n';
            _lastLineEndedWithCarriageReturn = false;
            _unread = skipLineFeed ? _unread[1..] : _unread;
            if (!_unread.IsEmpty)
            {
                return true;
            }
        }
    }
}
