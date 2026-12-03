// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text;
using Honua.Sdk.OgcFeatures.Wfs.Exceptions;
using Honua.Sdk.OgcFeatures.Wfs.Parsing;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures.Wfs;

public sealed partial class HonuaWfsClient
{
    private const int ExceptionReportPeekBytes = 1024;

    private static Task EnsureSuccessAsync(HttpResponseMessage response, string body)
    {
        var exceptionReport = WfsExceptionParser.TryParse(body);
        if (exceptionReport is not null)
        {
            throw new HonuaWfsException(
                response.StatusCode,
                exceptionReport.ExceptionText ?? $"WFS exception: {exceptionReport.ExceptionCode}",
                body,
                exceptionReport.ExceptionCode)
                .WithFailureReceipt(Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromOwsResponse(
                    response, body, exceptionReport.ExceptionCode));
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HonuaWfsException(
                response.StatusCode,
                $"WFS request failed with status {(int)response.StatusCode}.",
                body)
                .WithFailureReceipt(Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpResponse(response, body));
        }

        return Task.CompletedTask;
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership of the returned stream transfers to the caller.")]
    private static async Task<Stream> EnsureGetFeatureSuccessAndGetStreamAsync(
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

    private static async Task ThrowForInvalidGetFeatureResponseAsync(
        HttpResponseMessage response,
        string requestedMediaType,
        string contentType,
        CancellationToken cancellationToken)
    {
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        var exceptionReport = WfsExceptionParser.TryParse(body);
        if (exceptionReport is not null)
        {
            throw new HonuaWfsException(
                response.StatusCode,
                exceptionReport.ExceptionText ?? $"WFS exception: {exceptionReport.ExceptionCode}",
                body,
                exceptionReport.ExceptionCode)
                .WithFailureReceipt(Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromOwsResponse(
                    response, body, exceptionReport.ExceptionCode));
        }

        var message = !response.IsSuccessStatusCode
            ? $"WFS request failed with status {(int)response.StatusCode}."
            : $"Expected content type '{requestedMediaType}' but received '{contentType}'.";
        throw new HonuaWfsException(response.StatusCode, message, body)
            .WithFailureReceipt(Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpResponse(response, body));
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

    private static async Task<Stream> BufferAndValidateExceptionReportAsync(
        HttpResponseMessage response,
        Stream stream,
        ReadOnlyMemory<byte> prefix,
        CancellationToken cancellationToken)
    {
        using var fullBuffer = new MemoryStream(prefix.Length * 2);
        await fullBuffer.WriteAsync(prefix, cancellationToken).ConfigureAwait(false);
        await stream.CopyToAsync(fullBuffer, cancellationToken).ConfigureAwait(false);
        await stream.DisposeAsync().ConfigureAwait(false);

        var body = DecodeText(fullBuffer.GetBuffer().AsSpan(0, (int)fullBuffer.Length), response.Content.Headers.ContentType?.CharSet);
        var exceptionReport = WfsExceptionParser.TryParse(body);
        if (exceptionReport is not null)
        {
            throw new HonuaWfsException(
                response.StatusCode,
                exceptionReport.ExceptionText ?? $"WFS exception: {exceptionReport.ExceptionCode}",
                body,
                exceptionReport.ExceptionCode)
                .WithFailureReceipt(Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromOwsResponse(
                    response, body, exceptionReport.ExceptionCode));
        }

        return new MemoryStream(fullBuffer.ToArray(), writable: false);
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
