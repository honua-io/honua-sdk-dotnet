// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;

namespace Honua.Sdk.Spec;

// Splits UTF-8 text into lines as StreamReader.ReadLine does, but stops at a length limit instead of buffering a line of any size.
// A comment of an event stream carries no data, so only its mark is kept.
// StreamReader.ReadAsync can wait for more data while it holds text, so this class decodes each read itself.
internal sealed class BoundedLineReader(Stream stream, Func<Exception> lineTooLong)
{
    private const int BufferBytes = 4096;
    private const char CommentMark = ':';
    private readonly byte[] _bytes = new byte[BufferBytes];
    private readonly char[] _text = new char[Encoding.UTF8.GetMaxCharCount(BufferBytes)];
    private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    private bool _started;
    private ReadOnlyMemory<char> _unread;
    private bool _lastLineEndedWithCarriageReturn;

    public async ValueTask<string?> ReadLineAsync(long maxLength, CancellationToken cancellationToken)
    {
        var line = new StringBuilder();
        var isComment = false;
        while (await HasMoreAsync(cancellationToken).ConfigureAwait(false))
        {
            var end = _unread.Span.IndexOfAny('\r', '\n');
            var part = end < 0 ? _unread : _unread[..end];
            isComment = line.Length == 0 ? part.Span.StartsWith(CommentMark) : isComment;
            if (!isComment && (long)line.Length + part.Length > maxLength)
            {
                throw lineTooLong();
            }

            if (!isComment)
            {
                line.Append(part);
            }
            else if (line.Length == 0)
            {
                line.Append(CommentMark);
            }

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
            if (_unread.IsEmpty && !await FillAsync(cancellationToken).ConfigureAwait(false))
            {
                return false;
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

    private async ValueTask<bool> FillAsync(CancellationToken cancellationToken)
    {
        while (_unread.IsEmpty)
        {
            var read = await stream.ReadAsync(_bytes, cancellationToken).ConfigureAwait(false);
            _unread = _text.AsMemory(0, _decoder.GetChars(_bytes, 0, read, _text, 0, flush: read == 0));
            if (_unread.IsEmpty && read == 0)
            {
                return false;
            }

            SkipByteOrderMark();
        }

        return true;
    }

    private void SkipByteOrderMark()
    {
        if (_started || _unread.IsEmpty)
        {
            return;
        }

        _started = true;
        _unread = _unread.Span[0] == '\uFEFF' ? _unread[1..] : _unread;
    }
}
