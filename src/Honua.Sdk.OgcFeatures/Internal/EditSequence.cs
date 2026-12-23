// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Polly;
using Polly.Timeout;

namespace Honua.Sdk.OgcFeatures.Internal;

// Sends edits one at a time and, once the connection is lost, reports the rest as not sent.
internal sealed class EditSequence(CancellationToken cancellationToken)
{
    private int _answered;
    private bool _connectionLost;

    internal async Task<List<FeatureEditResult>> SendAsync(IEnumerable<PendingEdit> edits)
    {
        var results = new List<FeatureEditResult>();
        foreach (var edit in edits)
        {
            results.Add(_connectionLost ? NotSent(edit, "An earlier edit lost the connection.") : await SendAsync(edit).ConfigureAwait(false));
        }

        return results;
    }

    private async Task<FeatureEditResult> SendAsync(PendingEdit edit)
    {
        try
        {
            var result = await edit.SendAsync(cancellationToken).ConfigureAwait(false);
            _answered++;
            return result;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && CanReport(ex))
        {
            _connectionLost = true;
            return NeverSent(ex) ? NotSent(edit, ex.Message) : OutcomeUnknown(edit, ex.Message);
        }
    }

    // With no edit on record, the original exception says more than a result would.
    private bool CanReport(Exception exception)
        => _answered > 0 || (LostAfterSending(exception) && !NeverSent(exception));

    private static bool LostAfterSending(Exception exception)
        => exception is HttpRequestException or HonuaTransportException or IOException or TimeoutException or TimeoutRejectedException
            or OperationCanceledException;

    private static bool NeverSent(Exception exception)
        => exception switch
        {
            ExecutionRejectedException and not TimeoutRejectedException => true,
            HttpRequestException request => request.HttpRequestError is HttpRequestError.NameResolutionError
                or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError
                or HttpRequestError.ProxyTunnelError,
            HonuaTransportException { InnerException: { } cause } => NeverSent(cause),
            _ => false,
        };

    private static FeatureEditResult NotSent(PendingEdit edit, string reason)
        => Failed(edit, new FeatureEditError { NotSent = true, Message = $"The edit was not sent. {reason}" });

    private static FeatureEditResult OutcomeUnknown(PendingEdit edit, string reason)
        => Failed(edit, new FeatureEditError
        {
            CommitUnknown = true,
            Message = $"The edit was sent, but no answer shows whether it was applied. {reason}",
        });

    private static FeatureEditResult Failed(PendingEdit edit, FeatureEditError error)
        => new() { Id = edit.Id, ObjectId = edit.ObjectId, Error = error };
}

internal sealed record PendingEdit(string? Id, long? ObjectId, Func<CancellationToken, Task<FeatureEditResult>> SendAsync);
