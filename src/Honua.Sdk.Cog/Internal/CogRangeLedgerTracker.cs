// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog.Internal;

internal sealed record CogRangeRequestMeta
{
    public required int Sequence { get; init; }

    public required string Purpose { get; init; }

    public required long Offset { get; init; }

    public required long Length { get; init; }
}

internal sealed partial class CogRangeLedgerTracker
{
    private readonly List<CogRangeRecord> _records = [];
    private int _metadataRequests;
    private long _metadataBytes;
    private int _windowRequests;
    private long _windowBytes;

    internal CogRangeLedgerTracker(HonuaCogTransferLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        Limits = limits;
    }

    internal HonuaCogTransferLimits Limits { get; }

    internal string? Validator { get; private set; }

    internal long? SizeBytes { get; private set; }

    internal CogRangeRequestMeta PrepareRange(string purpose, long offset, long length)
    {
        if (offset < 0 || length <= 0 || offset > long.MaxValue - (length - 1))
        {
            throw new HonuaCogException("invalid-range", $"Invalid byte range ({offset}, {length}).");
        }

        if (length > Limits.MaxRangeBytes)
        {
            throw new HonuaCogException(
                "byte-limit-exceeded",
                $"Requested range ({length} bytes) exceeds MaxRangeBytes ({Limits.MaxRangeBytes}).");
        }

        var isMetadata = string.Equals(purpose, "metadata", StringComparison.Ordinal);
        var isWindow = string.Equals(purpose, "window", StringComparison.Ordinal);
        if (isMetadata && _metadataRequests >= Limits.MaxMetadataRequests)
        {
            throw new HonuaCogException("request-limit-exceeded", "Metadata range request limit exceeded.");
        }

        if (isWindow && _windowRequests >= Limits.MaxWindowRequests)
        {
            throw new HonuaCogException("request-limit-exceeded", "Window range request limit exceeded.");
        }

        var remainingTotal = Limits.MaxTotalBytes - (_metadataBytes + _windowBytes);
        var remainingPurpose = isMetadata
            ? Limits.MaxMetadataBytes - _metadataBytes
            : isWindow
                ? Limits.MaxWindowBytes - _windowBytes
                : remainingTotal;
        var remaining = Math.Min(remainingTotal, remainingPurpose);
        if (remaining <= 0 || (!isMetadata && length > remaining))
        {
            throw new HonuaCogException("byte-limit-exceeded", "COG byte transfer budget exceeded.");
        }

        var effectiveLength = isMetadata ? Math.Min(length, remaining) : length;
        return new CogRangeRequestMeta
        {
            Sequence = _records.Count + 1,
            Purpose = purpose,
            Offset = offset,
            Length = effectiveLength,
        };
    }

    internal async Task ValidateResponseHeadAsync(
        CogRangeRequestMeta meta,
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        if (status is >= 300 and <= 399)
        {
            AppendRejection(meta, response, "redirect-disallowed");
            throw new HonuaCogException("redirect-disallowed", $"COG range request received redirect status {status}.");
        }

        if (response.StatusCode == HttpStatusCode.OK)
        {
            AppendRejection(meta, response, "whole-file-disallowed");
            throw new HonuaCogException("whole-file-disallowed", "Server returned HTTP 200 instead of HTTP 206 Partial Content.");
        }

        if (response.StatusCode != HttpStatusCode.PartialContent)
        {
            AppendRejection(meta, response, "http-error");
            throw await CogErrorParser.CreateHttpExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        ValidateContentRange(meta, response);
        ValidateDeclaredLength(meta, response);
        ValidateValidatorStability(meta, response);
    }

    internal void RejectOverflow(CogRangeRequestMeta meta, HttpResponseMessage response, long received)
    {
        AppendRejection(meta, response, "range-overflow");
        throw new HonuaCogException(
            "range-overflow",
            $"Range response exceeded requested length ({received} > {meta.Length} bytes).");
    }

    internal byte[] RecordResponseBody(CogRangeRequestMeta meta, HttpResponseMessage response, byte[] data)
    {
        if (data.Length > meta.Length)
        {
            RejectOverflow(meta, response, data.Length);
        }

        AccountBudgets(meta, data.Length);
        _records.Add(new CogRangeRecord
        {
            Sequence = meta.Sequence,
            Purpose = meta.Purpose,
            Offset = meta.Offset,
            Length = meta.Length,
            BytesReceived = data.Length,
            Outcome = "success",
            StatusCode = (int)response.StatusCode,
            ContentRange = CogResponseHeaders.ReadHeader(response, "Content-Range"),
            Validator = CogResponseHeaders.ReadValidator(response),
        });
        return data;
    }

    internal CogTransferLedger Snapshot() => new()
    {
        Requests = _records.Count,
        BytesFetched = _metadataBytes + _windowBytes,
        MetadataRequests = _metadataRequests,
        MetadataBytes = _metadataBytes,
        WindowRequests = _windowRequests,
        WindowBytes = _windowBytes,
        Ranges = _records.ToArray(),
    };

    private void ValidateContentRange(CogRangeRequestMeta meta, HttpResponseMessage response)
    {
        var rawRange = CogResponseHeaders.ReadHeader(response, "Content-Range");
        var match = ContentRangeRegex().Match((rawRange ?? string.Empty).Trim());
        if (!match.Success)
        {
            AppendRejection(meta, response, "invalid-range-response");
            throw new HonuaCogException("invalid-range-response", $"Missing or malformed Content-Range header: '{rawRange}'.");
        }

        if (!long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var start)
            || !long.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var end))
        {
            AppendRejection(meta, response, "invalid-range-response");
            throw new HonuaCogException("invalid-range-response", $"Malformed Content-Range bounds: '{rawRange}'.");
        }

        var totalRaw = match.Groups[3].Value;
        if (start != meta.Offset || end < start)
        {
            AppendRejection(meta, response, "invalid-range-response");
            throw new HonuaCogException("invalid-range-response", $"Content-Range '{rawRange}' does not match offset {meta.Offset}.");
        }

        var span = (Int128)end - start + 1;
        if (span > meta.Length)
        {
            RejectOverflow(meta, response, span > long.MaxValue ? long.MaxValue : (long)span);
        }

        if (totalRaw != "*")
        {
            if (!long.TryParse(totalRaw, NumberStyles.None, CultureInfo.InvariantCulture, out var total))
            {
                AppendRejection(meta, response, "invalid-range-response");
                throw new HonuaCogException("invalid-range-response", $"Malformed Content-Range total: '{rawRange}'.");
            }

            SizeBytes = total;
        }
    }

    private void ValidateDeclaredLength(CogRangeRequestMeta meta, HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentLength is not { } declared)
        {
            return;
        }

        if (declared < 0)
        {
            AppendRejection(meta, response, "invalid-range-response");
            throw new HonuaCogException("invalid-range-response", $"Negative Content-Length header: {declared}.");
        }

        if (declared > meta.Length)
        {
            RejectOverflow(meta, response, declared);
        }
    }

    private void ValidateValidatorStability(CogRangeRequestMeta meta, HttpResponseMessage response)
    {
        var validator = CogResponseHeaders.ReadValidator(response);
        if (validator is null)
        {
            if (Validator is not null)
            {
                AppendRejection(meta, response, "asset-changed");
                throw new HonuaCogException("asset-changed", "COG validator disappeared between range requests.");
            }

            return;
        }

        if (Validator is null)
        {
            Validator = validator;
            return;
        }

        if (!string.Equals(Validator, validator, StringComparison.Ordinal))
        {
            AppendRejection(meta, response, "asset-changed");
            throw new HonuaCogException("asset-changed", "COG validator changed between range requests.");
        }
    }

    private void AccountBudgets(CogRangeRequestMeta meta, long received)
    {
        if (string.Equals(meta.Purpose, "metadata", StringComparison.Ordinal))
        {
            _metadataRequests++;
            _metadataBytes += received;
            if (_metadataBytes > Limits.MaxMetadataBytes)
            {
                throw new HonuaCogException("byte-limit-exceeded", "COG metadata byte limit exceeded.");
            }
        }
        else
        {
            _windowRequests++;
            _windowBytes += received;
            if (_windowBytes > Limits.MaxWindowBytes)
            {
                throw new HonuaCogException("byte-limit-exceeded", "COG window byte limit exceeded.");
            }
        }

        if (_metadataBytes + _windowBytes > Limits.MaxTotalBytes)
        {
            throw new HonuaCogException("byte-limit-exceeded", "COG total byte limit exceeded.");
        }
    }

    private void AppendRejection(CogRangeRequestMeta meta, HttpResponseMessage response, string errorCode)
    {
        _records.Add(new CogRangeRecord
        {
            Sequence = meta.Sequence,
            Purpose = meta.Purpose,
            Offset = meta.Offset,
            Length = meta.Length,
            BytesReceived = 0,
            Outcome = "rejected",
            StatusCode = (int)response.StatusCode,
            ContentRange = CogResponseHeaders.ReadHeader(response, "Content-Range"),
            Validator = CogResponseHeaders.ReadValidator(response),
            ErrorCode = errorCode,
        });
    }

    [GeneratedRegex(@"^bytes\s+(\d+)-(\d+)/(\d+|\*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ContentRangeRegex();
}
