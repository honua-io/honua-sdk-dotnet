// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Internal.Ogc;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Wfs.Formats;

namespace Honua.Sdk.OgcFeatures.Wfs;

public sealed partial class HonuaWfsClient
{
    private const int ExceptionReportPeekBytes = 1024;

    private static void ThrowIfExceptionReport(HttpResponseMessage response, string body)
    {
        if (OwsExceptionReportParser.TryParse(body) is { } report)
        {
            throw OwsFailures.Reported(
                response, body, new OwsReport(report.ExceptionCode, report.ExceptionText, report.Locator));
        }
    }

    private static void EnsureSuccess(HttpResponseMessage response, string body)
    {
        ThrowIfExceptionReport(response, body);
        OwsFailures.EnsureSuccess(response, body, "WFS");
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership of the returned stream transfers to the caller.")]
    private async Task<Stream> EnsureGetFeatureSuccessAndGetStreamAsync(
        HttpResponseMessage response, string requestedMediaType, CancellationToken cancellationToken)
    {
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "";
        var unexpectedXml = !requestedMediaType.Contains("xml", StringComparison.OrdinalIgnoreCase) &&
            contentType.Contains("xml", StringComparison.OrdinalIgnoreCase);

        if (!response.IsSuccessStatusCode || unexpectedXml)
        {
            await ThrowForInvalidGetFeatureResponseAsync(response, requestedMediaType, contentType, cancellationToken)
                .ConfigureAwait(false);
        }

        // Peek only the leading prefix so large GML responses stay streaming while detecting HTTP 200 ExceptionReports.
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var prefix = new byte[ExceptionReportPeekBytes];
        var bytesRead = await ReadPrefixAsync(stream, prefix, cancellationToken).ConfigureAwait(false);

        if (bytesRead > 0 && LooksLikeExceptionReport(prefix.AsSpan(0, bytesRead)))
        {
            return await BufferAndValidateExceptionReportAsync(
                response, stream, prefix.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
        }

        return bytesRead == 0 ? stream : new PrefixedStream(prefix, bytesRead, stream);
    }

    private async Task ThrowForInvalidGetFeatureResponseAsync(
        HttpResponseMessage response,
        string requestedMediaType,
        string contentType,
        CancellationToken cancellationToken)
    {
        var body = await _rest.ReadStringAsync(response, cancellationToken).ConfigureAwait(false);
        throw OwsFailures.Reader.Invalid($"Expected content type '{requestedMediaType}' but received '{contentType}'.", body);
    }

    private static async Task<int> ReadPrefixAsync(Stream stream, byte[] prefix, CancellationToken cancellationToken)
    {
        var bytesRead = 0;
        while (bytesRead < prefix.Length)
        {
            var read = await stream.ReadAsync(prefix.AsMemory(bytesRead), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            bytesRead += read;
        }

        return bytesRead;
    }

    private async Task<Stream> BufferAndValidateExceptionReportAsync(
        HttpResponseMessage response,
        Stream stream,
        ReadOnlyMemory<byte> prefix,
        CancellationToken cancellationToken)
    {
        var whole = new PrefixedStream(prefix.ToArray(), prefix.Length, stream);
        await using var _ = whole.ConfigureAwait(false);
        using var fullBuffer = await BufferPageAsync(response, whole, cancellationToken).ConfigureAwait(false);
        var body = DecodeText(fullBuffer.GetBuffer().AsSpan(0, (int)fullBuffer.Length), response.Content.Headers.ContentType?.CharSet);
        ThrowIfExceptionReport(response, body);

        return new MemoryStream(fullBuffer.ToArray(), writable: false);
    }

    private async Task<MemoryStream> BufferPageAsync(HttpResponseMessage response, Stream page, CancellationToken cancellationToken)
    {
        var buffer = await BoundedHttpContentReader
            .TryCopyToMemoryAsync(page, _maxResponseBytes, cancellationToken).ConfigureAwait(false)
            ?? throw BoundedHttpContentReader.TooLarge(response, response.Content.Headers.ContentLength, _maxResponseBytes);
        ThrowIfErrorDocument(response, buffer);
        return buffer;
    }

    private static void ThrowIfErrorDocument(HttpResponseMessage response, MemoryStream page)
    {
        if (page.Length > ErrorDocument.MaxLength)
        {
            return;
        }

        var body = DecodeText(page.GetBuffer().AsSpan(0, (int)page.Length), response.Content.Headers.ContentType?.CharSet);
        if (ErrorDocument.Find(response, body) is { } error)
        {
            throw new HonuaOwsException(
                HttpProblemResponse.Explain(response, body, "WFS request failed"), HonuaHttpFailure.FromResponse(response, body, error.Status));
        }
    }

    private static async Task<TResult> ReadPageAsync<TResult>(
        IWfsOutputFormatHandler<TResult> handler, Stream page, CancellationToken cancellationToken)
    {
        try
        {
            return await handler.ReadAsync(page, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (HonuaResponseReader.IsUnreadable(ex))
        {
            var body = page is MemoryStream buffered && buffered.TryGetBuffer(out var bytes)
                ? DecodeText(bytes.AsSpan(0, Math.Min(bytes.Count, (int)ErrorDocument.MaxLength)), charSet: null)
                : null;
            throw OwsFailures.Reader.Invalid($"The WFS features response is not readable: {ex.Message}", body, ex);
        }
    }

    private static bool LooksLikeExceptionReport(ReadOnlySpan<byte> prefix)
    {
        var text = DecodeText(prefix, charSet: null);
        return text.Contains("<ows:ExceptionReport", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("<ExceptionReport", StringComparison.OrdinalIgnoreCase) ||
               text.Contains(":ExceptionReport", StringComparison.OrdinalIgnoreCase);
    }

    private static string DecodeText(ReadOnlySpan<byte> bytes, string? charSet)
    {
        Encoding encoding = Encoding.UTF8;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = Encoding.Unicode;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = Encoding.BigEndianUnicode;
        }
        else if (!string.IsNullOrWhiteSpace(charSet))
        {
            try
            {
                encoding = Encoding.GetEncoding(charSet.Trim('"'));
            }
            catch (ArgumentException)
            {
                // Fall back to UTF-8 for unknown charsets.
            }
        }

        var text = encoding.GetString(bytes);
        return text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
    }

    private sealed class PrefixedStream : Stream
    {
        private readonly byte[] _prefix;
        private readonly int _prefixLength;
        private readonly Stream _inner;
        private int _prefixOffset;

        public PrefixedStream(byte[] prefix, int prefixLength, Stream inner)
        {
            _prefix = prefix;
            _prefixLength = prefixLength;
            _inner = inner;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => _inner.Flush();

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_prefixOffset < _prefixLength)
            {
                var available = Math.Min(count, _prefixLength - _prefixOffset);
                Buffer.BlockCopy(_prefix, _prefixOffset, buffer, offset, available);
                _prefixOffset += available;
                return available;
            }

            return _inner.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            if (_prefixOffset < _prefixLength)
            {
                var available = Math.Min(buffer.Length, _prefixLength - _prefixOffset);
                _prefix.AsSpan(_prefixOffset, available).CopyTo(buffer);
                _prefixOffset += available;
                return available;
            }

            return _inner.Read(buffer);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (_prefixOffset < _prefixLength)
            {
                return Task.FromResult(Read(buffer, offset, count));
            }

            return _inner.ReadAsync(buffer, offset, count, cancellationToken);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_prefixOffset < _prefixLength)
            {
                var available = Math.Min(buffer.Length, _prefixLength - _prefixOffset);
                _prefix.AsSpan(_prefixOffset, available).CopyTo(buffer.Span);
                _prefixOffset += available;
                return ValueTask.FromResult(available);
            }

            return _inner.ReadAsync(buffer, cancellationToken);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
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

        public override async ValueTask DisposeAsync()
        {
            await _inner.DisposeAsync().ConfigureAwait(false);
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}
