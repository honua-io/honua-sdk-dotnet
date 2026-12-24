// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Polly;
using Polly.Timeout;

namespace Honua.Sdk.OgcFeatures.Internal;

// Sends edits one at a time and, once one gets no answer or the caller cancels, reports the rest as not sent.
internal sealed class EditSequence(CancellationToken cancellationToken)
{
    private int _answered;
    private string? _stopReason;

    internal bool WasCanceled { get; private set; }

    internal async Task<List<FeatureEditResult>> SendAsync(IEnumerable<PendingEdit> edits)
    {
        var results = new List<FeatureEditResult>();
        foreach (var edit in edits)
        {
            results.Add(await SendAsync(edit).ConfigureAwait(false));
        }

        return results;
    }

    private async Task<FeatureEditResult> SendAsync(PendingEdit edit)
    {
        if (_stopReason is null && cancellationToken.IsCancellationRequested)
        {
            StopForCancellation();
        }

        if (_stopReason is { } reason)
        {
            return NotSent(edit, reason);
        }

        try
        {
            var result = await edit.SendAsync(cancellationToken).ConfigureAwait(false);
            _answered++;
            return result;
        }
        catch (Exception ex) when (CanReport(ex) || IsCancellation(ex))
        {
            if (IsCancellation(ex))
            {
                StopForCancellation();
            }
            else
            {
                _stopReason = "An earlier edit got no answer.";
            }

            return NeverSent(ex) ? NotSent(edit, ex.Message) : OutcomeUnknown(edit, ex.Message);
        }
    }

    private void StopForCancellation()
    {
        WasCanceled = true;
        _stopReason = "The caller canceled the edits.";
    }

    private bool IsCancellation(Exception exception)
        => cancellationToken.IsCancellationRequested && LostAfterSending(exception);

    // Results already collected are never lost. With none, the original exception says more than a result would.
    private bool CanReport(Exception exception)
        => _answered > 0 || (LostAfterSending(exception) && !NeverSent(exception));

    internal static bool LostAfterSending(Exception exception)
        => exception is HttpRequestException or IOException or TimeoutException or TimeoutRejectedException or OperationCanceledException
            or HonuaHttpException { FailureKind: HonuaFailureKind.Transport or HonuaFailureKind.Timeout };

    private static bool NeverSent(Exception exception)
        => exception switch
        {
            ExecutionRejectedException and not TimeoutRejectedException => true,
            HttpRequestException request => request.HttpRequestError is HttpRequestError.NameResolutionError
                or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError
                or HttpRequestError.ProxyTunnelError,
            HonuaHttpException failed => !failed.WriteMayHaveCommitted,
            _ => false,
        };

    private static FeatureEditResult NotSent(PendingEdit edit, string reason)
        => Failed(edit, new FeatureEditError { NotSent = true, Message = $"The edit was not sent. {reason}" });

    private static FeatureEditResult OutcomeUnknown(PendingEdit edit, string reason)
        => Failed(edit, new FeatureEditError
        {
            CommitUnknown = true,
            Unanswered = true,
            Message = $"No answer shows whether the edit was applied. {reason}",
        });

    private static FeatureEditResult Failed(PendingEdit edit, FeatureEditError error)
        => new() { Id = edit.Id, ObjectId = edit.ObjectId, Error = error };
}

internal sealed record PendingEdit(string? Id, long? ObjectId, Func<CancellationToken, Task<FeatureEditResult>> SendAsync);
