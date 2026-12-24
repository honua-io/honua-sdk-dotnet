// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using Grpc.Core;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Grpc;

internal static class HonuaGrpcFailures
{
    private const string HttpErrorDetail = "Bad gRPC response. HTTP status code: ";

    private static readonly FrozenSet<string> WriteMethods = new[]
    {
        "ApplyEdits", "ApplyServiceEdits",
        "UploadAttachment", "BeginAttachmentUpload", "UploadAttachmentChunk", "CommitAttachmentUpload",
        "AbortAttachmentUpload", "DeleteAttachment",
        "ExecutePlan", "ExecutePlanStream", "SubmitJob", "CancelJob",
    }.ToFrozenSet(StringComparer.Ordinal);

    public static async Task<Exception> TranslateAsync(
        RpcException exception, HonuaGrpcCall call, Task<Metadata>? responseHeaders, CancellationToken callerToken)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (callerToken.IsCancellationRequested)
        {
            return new OperationCanceledException("The gRPC call was canceled by the caller.", exception, callerToken);
        }

        var headers = await TryGetInitialMetadataAsync(responseHeaders).ConfigureAwait(false);
        var receipt = HonuaFailureReceiptFactory.FromGrpc(
            (int)exception.StatusCode, CopyMetadata(headers), CopyMetadata(exception.Trailers));
        return new HonuaGrpcException(
            exception.StatusCode, Describe(exception, call, HttpExplanation(headers)), exception, Classify(receipt, exception, call.Method));
    }

    public static HonuaGrpcException IncompleteResponse(string message) => new(
        StatusCode.DataLoss,
        message,
        innerException: null,
        AsInvalidResponse(HonuaFailureReceiptFactory.FromGrpc((int)StatusCode.DataLoss, null, null)));

    public static HonuaGrpcException Silence(Exception exception, HonuaGrpcCall call) => new(
        StatusCode.DeadlineExceeded,
        $"{call.Server} sent no data for {RequestLimits.Format(call.Options.Timeout)}. " +
        $"The client option {nameof(call.Options.Timeout)} sets this limit.",
        exception,
        HonuaFailureReceiptFactory.FromGrpc((int)StatusCode.DeadlineExceeded, null, null) with
        {
            WriteMayHaveCommitted = WriteMethods.Contains(call.Method),
        });

    private static string? HttpExplanation(Metadata? headers) =>
        headers?.GetValueBytes(GrpcHttpErrorHandler.ExplanationHeader) is { } explanation ? Encoding.UTF8.GetString(explanation) : null;

    private static string Describe(RpcException exception, HonuaGrpcCall call, string? httpExplanation)
    {
        var detail = $"{httpExplanation} {exception.Status.Detail}".Trim();
        var endedByServer = call.IsStream && call.Options.TotalTimeout is null;
        if (exception.StatusCode != StatusCode.DeadlineExceeded || endedByServer)
        {
            return string.IsNullOrWhiteSpace(detail) ? $"{call.Server} gave no explanation." : $"{detail} (server {call.Server})";
        }

        var (setting, limit) = call.Options.TotalTimeout is { } total && (call.IsStream || total < call.Options.Timeout)
            ? (nameof(call.Options.TotalTimeout), total)
            : (nameof(call.Options.Timeout), call.Options.Timeout);
        return $"{call.Server} did not finish within the client option {setting} ({RequestLimits.Format(limit)}). {detail}".TrimEnd();
    }

    private static HonuaFailureReceipt Classify(HonuaFailureReceipt receipt, RpcException exception, string method)
    {
        if (FindConnectionFailure(exception) is { } connection)
        {
            receipt = receipt with { Kind = HonuaFailureKind.Transport, Code = "transport_failure" };
            if (NeverReachedServer(connection))
            {
                return receipt;
            }
        }

        if (AnswerWasNotGrpc(exception.Status))
        {
            receipt = AsInvalidResponse(receipt);
        }

        if (HttpStatusOf(exception.Status) is { } httpStatus)
        {
            var httpFailure = HonuaFailureReceiptFactory.FromHttpStatus(httpStatus);
            return receipt with
            {
                Kind = httpFailure.Kind,
                Code = httpFailure.Code,
                Retryable = httpFailure.Retryable,
                WriteMayHaveCommitted = WriteMethods.Contains(method) && HttpWriteOutcome.LeavesOutcomeUnknown(httpStatus),
            };
        }

        return receipt with { WriteMayHaveCommitted = WriteMethods.Contains(method) && OutcomeIsUnknown(exception.StatusCode) };
    }

    private static HonuaFailureReceipt AsInvalidResponse(HonuaFailureReceipt receipt)
        => receipt with { Kind = HonuaFailureKind.InvalidResponse, Code = "invalid_response" };

    private static int? HttpStatusOf(Status status) =>
        status.Detail.StartsWith(HttpErrorDetail, StringComparison.Ordinal)
        && int.TryParse(status.Detail.AsSpan(HttpErrorDetail.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var code)
            ? code
            : null;

    // The gRPC library reports a web page sent with a success status as a call it cancelled itself.
    private static bool AnswerWasNotGrpc(Status status) => status.StatusCode == StatusCode.Cancelled
        && status.Detail.StartsWith("Bad gRPC response.", StringComparison.Ordinal);

    // The server aborts an edit when it cannot tell whether the edit, or an earlier attempt with its key, committed.
    private static bool OutcomeIsUnknown(StatusCode status) => status is StatusCode.Aborted or StatusCode.DeadlineExceeded
        or StatusCode.Unavailable or StatusCode.Cancelled or StatusCode.Unknown or StatusCode.Internal;

    private static Exception? FindConnectionFailure(RpcException exception)
    {
        for (var cause = exception.Status.DebugException; cause is not null; cause = cause.InnerException)
        {
            if (cause is HttpRequestException { StatusCode: null } or IOException)
            {
                return cause;
            }
        }

        return null;
    }

    private static bool NeverReachedServer(Exception exception) => exception is HttpRequestException
    {
        HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
            or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError
    };

    private static Dictionary<string, IReadOnlyList<string>> CopyMetadata(Metadata? metadata)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (metadata is null)
        {
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        }

        foreach (Metadata.Entry entry in metadata.Where(static entry => entry.Key != GrpcHttpErrorHandler.ExplanationHeader))
        {
            string value = entry.IsBinary
                ? Convert.ToBase64String(entry.ValueBytes)
                : entry.Value;
            if (!result.TryGetValue(entry.Key, out List<string>? values))
            {
                values = [];
                result[entry.Key] = values;
            }

            values.Add(value);
        }

        return result.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<string>)pair.Value,
            StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<Metadata?> TryGetInitialMetadataAsync(Task<Metadata>? responseHeaders)
    {
        if (responseHeaders is null)
        {
            return null;
        }

        try
        {
            return await responseHeaders.ConfigureAwait(false);
        }
        catch (RpcException)
        {
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}
