// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Offline.Tests.Histories;

/// <summary>Passes edits to the server and injects one fault at the edit that the history chose.</summary>
internal sealed class FaultyEditClient(IHonuaIdempotentFeatureEditClient server) : IHonuaIdempotentFeatureEditClient
{
    private readonly Queue<(HistoryStepKind Kind, int EditsBefore)> _faults = [];

    public string ProviderName => server.ProviderName;

    public FeatureEditCapabilities EditCapabilities => server.EditCapabilities;

    public CancellationTokenSource Cancellation { get; set; } = new();

    /// <summary>The number of transient failures that the engine received for each feature value or deleted feature.</summary>
    public Dictionary<string, int> TransientFailures { get; } = [];

    /// <summary>The edits that the server refused for good.</summary>
    public HashSet<string> Rejected { get; } = [];

    /// <summary>The edits that the server confirmed, in order. A lost reply counts, because the server applied the edit.</summary>
    public List<string> Applied { get; } = [];

    /// <summary>The identifiers that the server gave to added features, by the edit that added them.</summary>
    public Dictionary<string, string> AssignedIds { get; } = [];

    /// <summary>Called before an edit reaches the server.</summary>
    public Func<string, Task> Sending { get; set; } = _ => Task.CompletedTask;

    public void Arm(HistoryStepKind fault, int editsBefore) => _faults.Enqueue((fault, editsBefore));

    public void Disarm() => _faults.Clear();

    public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
        => throw new InvalidOperationException("The engine must send every edit with a key.");

    public async Task<FeatureEditResponse> ApplyIdempotentEditsAsync(
        FeatureEditRequest request, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        var edit = NameOf(request);
        switch (NextFault())
        {
            case HistoryStepKind.MakeServerUnavailable:
                CountTransientFailure(edit);
                throw new HttpRequestException("The server is unavailable.", null, HttpStatusCode.ServiceUnavailable);
            // A server that has applied an edit answers its key with the first receipt.
            case HistoryStepKind.RejectEdit when !Applied.Contains(edit):
                Rejected.Add(edit);
                return Rejection(request);
            case HistoryStepKind.LoseReply:
                await SendAsync(request, idempotencyKey, cancellationToken).ConfigureAwait(false);
                CountTransientFailure(edit);
                throw new HonuaTransportException("The reply was lost.", new HttpRequestException("The connection was reset."));
            case HistoryStepKind.CancelSync:
                await SendAsync(request, idempotencyKey, cancellationToken).ConfigureAwait(false);
                await Cancellation.CancelAsync().ConfigureAwait(false);
                throw new OperationCanceledException(Cancellation.Token);
            default:
                return await SendAsync(request, idempotencyKey, cancellationToken).ConfigureAwait(false);
        }
    }

    private static string NameOf(FeatureEditRequest request)
        => HistoryDevice.NameOf(request.Adds.Concat(request.Updates).SingleOrDefault(), request.DeleteIds);

    private async Task<FeatureEditResponse> SendAsync(FeatureEditRequest request, string key, CancellationToken cancellationToken)
    {
        var edit = NameOf(request);
        if (!Applied.Contains(edit))
        {
            await Sending(edit).ConfigureAwait(false);
        }

        var response = await server.ApplyIdempotentEditsAsync(request, key, cancellationToken).ConfigureAwait(false);
        if (response.Succeeded && !Applied.Contains(edit))
        {
            Applied.Add(edit);
            if (response.AddResults is [{ } added])
            {
                AssignedIds[edit] = HistoryDevice.IdOf(added);
            }
        }

        return response;
    }

    private HistoryStepKind? NextFault()
    {
        if (!_faults.TryDequeue(out var next))
        {
            return null;
        }

        if (next.EditsBefore == 0)
        {
            return next.Kind;
        }

        var later = _faults.ToArray();
        _faults.Clear();
        _faults.Enqueue(next with { EditsBefore = next.EditsBefore - 1 });
        foreach (var fault in later)
        {
            _faults.Enqueue(fault);
        }

        return null;
    }

    private void CountTransientFailure(string edit) => TransientFailures[edit] = TransientFailures.GetValueOrDefault(edit) + 1;

    private static FeatureEditResponse Rejection(FeatureEditRequest request)
    {
        FeatureEditResult[] refused = [new() { Error = new FeatureEditError { Code = 400, Message = "The value is not allowed." } }];
        return new FeatureEditResponse
        {
            AddResults = request.Adds.Count > 0 ? refused : [],
            UpdateResults = request.Updates.Count > 0 ? refused : [],
            DeleteResults = request.DeleteIds.Count > 0 ? refused : [],
        };
    }
}
