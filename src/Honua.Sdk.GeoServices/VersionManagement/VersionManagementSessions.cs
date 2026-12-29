// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.GeoServices.VersionManagement;

internal readonly record struct VersionSessionContext(
    IHonuaVersionManagementClient Client,
    string ServiceId,
    string VersionGuid,
    long Moment);

internal sealed class VersionSessionLifecycle
{
    private const int StateOpen = 0;
    private const int StateStopping = 1;
    private const int StateClosed = 2;

    private int _state;

    public bool IsClosed => Volatile.Read(ref _state) == StateClosed;

    public async Task<VersionMomentResponse?> StopAsync(
        Func<CancellationToken, Task<VersionMomentResponse>> stopAction,
        CancellationToken cancellationToken)
    {
        var previous = Interlocked.CompareExchange(ref _state, StateStopping, StateOpen);
        if (previous == StateClosed)
        {
            return null;
        }

        if (previous == StateStopping)
        {
            throw new InvalidOperationException("A stop request for this version session is already in progress.");
        }

        try
        {
            var result = await stopAction(cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _state, StateClosed);
            return result;
        }
        catch
        {
            Volatile.Write(ref _state, StateOpen);
            throw;
        }
    }
}

/// <summary>Scoped branch-version read session that ends reading automatically when disposed.</summary>
public sealed class VersionReadSession : IAsyncDisposable
{
    private readonly IHonuaVersionManagementClient _client;
    private readonly VersionSessionLifecycle _lifecycle = new();

    internal VersionReadSession(VersionSessionContext context)
    {
        _client = context.Client;
        ServiceId = context.ServiceId;
        VersionGuid = context.VersionGuid;
        Moment = context.Moment;
    }

    /// <summary>Service identifier for the versioned service.</summary>
    public string ServiceId { get; }

    /// <summary>Branch version GUID opened for reading.</summary>
    public string VersionGuid { get; }

    /// <summary>Branch generation moment captured when reading started.</summary>
    public long Moment { get; }

    /// <summary>Whether this read session has been stopped or disposed.</summary>
    public bool IsClosed => _lifecycle.IsClosed;

    /// <summary>Explicitly ends the read session and returns the server moment response.</summary>
    public Task<VersionMomentResponse?> StopAsync(CancellationToken cancellationToken = default)
        => _lifecycle.StopAsync(ct => _client.StopReadingAsync(ServiceId, VersionGuid, ct), cancellationToken);

    /// <summary>Ends the read session if it has not already been closed.</summary>
    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
    }
}

/// <summary>Scoped branch-version edit session that ends editing automatically when disposed.</summary>
public sealed class VersionEditSession : IAsyncDisposable
{
    private readonly IHonuaVersionManagementClient _client;
    private readonly VersionSessionLifecycle _lifecycle = new();

    internal VersionEditSession(VersionSessionContext context)
    {
        _client = context.Client;
        ServiceId = context.ServiceId;
        VersionGuid = context.VersionGuid;
        Moment = context.Moment;
    }

    /// <summary>Service identifier for the versioned service.</summary>
    public string ServiceId { get; }

    /// <summary>Branch version GUID opened for editing.</summary>
    public string VersionGuid { get; }

    /// <summary>Branch generation moment captured when editing started.</summary>
    public long Moment { get; }

    /// <summary>The session to set as <see cref="FeatureEditRequest.Session"/>, so that edits go to this branch version.</summary>
    public FeatureEditSession FeatureEdits => new() { SessionId = VersionGuid, VersionName = VersionGuid };

    /// <summary>Whether this edit session has been stopped or disposed.</summary>
    public bool IsClosed => _lifecycle.IsClosed;

    /// <summary>Reconciles this session's branch version against DEFAULT.</summary>
    public Task<ReconcileVersionResponse> ReconcileAsync(
        ReconcileVersionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        EnsureOpen();
        return _client.ReconcileAsync(new VersionTarget(ServiceId, VersionGuid), request, cancellationToken);
    }

    /// <summary>Inspects pending conflicts on this session's branch version.</summary>
    public Task<InspectConflictsResponse> InspectConflictsAsync(CancellationToken cancellationToken = default)
    {
        EnsureOpen();
        return _client.InspectConflictsAsync(ServiceId, VersionGuid, cancellationToken);
    }

    /// <summary>Submits manual conflict resolutions for this session's branch version.</summary>
    public Task<ResolveConflictsResponse> ResolveConflictsAsync(
        IReadOnlyList<VersionConflictResolution> resolutions,
        CancellationToken cancellationToken = default)
    {
        EnsureOpen();
        return _client.ResolveConflictsAsync(new VersionTarget(ServiceId, VersionGuid), resolutions, cancellationToken);
    }

    /// <summary>Posts reconciled edits from this session's branch version onto DEFAULT.</summary>
    public Task<PostVersionResponse> PostAsync(CancellationToken cancellationToken = default)
    {
        EnsureOpen();
        return _client.PostAsync(ServiceId, VersionGuid, cancellationToken);
    }

    /// <summary>Explicitly ends the edit session and returns the server moment response.</summary>
    public Task<VersionMomentResponse?> StopAsync(CancellationToken cancellationToken = default)
        => _lifecycle.StopAsync(ct => _client.StopEditingAsync(ServiceId, VersionGuid, ct), cancellationToken);

    /// <summary>Ends the edit session if it has not already been closed.</summary>
    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private void EnsureOpen()
        => ObjectDisposedException.ThrowIf(IsClosed, this);
}
