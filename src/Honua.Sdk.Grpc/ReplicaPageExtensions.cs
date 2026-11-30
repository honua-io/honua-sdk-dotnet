// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Grpc.Core;
using Honua.Sdk.Grpc.Models;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Grpc;

/// <summary>Bounded polling configuration for waiting on native gRPC process jobs.</summary>
public sealed record HonuaProcessWaitOptions
{
    /// <summary>Maximum elapsed wait duration for a terminal job status.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Delay between <see cref="IHonuaProcessGrpcClient.GetJobAsync"/> polling requests.</summary>
    public TimeSpan PollingInterval { get; init; } = TimeSpan.FromSeconds(1);
}

/// <summary>Streaming replica pagination and bounded process job wait helpers for gRPC clients.</summary>
public static class ReplicaPageExtensions
{
    /// <summary>Default maximum number of pages streamed by <see cref="DownloadReplicaPagesAsync(IFeatureReplicaPageClient, DownloadReplicaPageRequest, CancellationToken)"/>.</summary>
    public const int DefaultMaxPages = 10_000;

    /// <summary>Streams all replica snapshot or delta pages until <see cref="DownloadReplicaPageResponse.NextPageToken"/> is empty, up to <see cref="DefaultMaxPages"/> pages.</summary>
    public static IAsyncEnumerable<DownloadReplicaPageResponse> DownloadReplicaPagesAsync(
        this IFeatureReplicaPageClient client,
        DownloadReplicaPageRequest request,
        CancellationToken cancellationToken = default)
        => DownloadReplicaPagesAsync(client, request, DefaultMaxPages, cancellationToken);

    /// <summary>Streams replica snapshot or delta pages until <see cref="DownloadReplicaPageResponse.NextPageToken"/> is empty, failing if more than <paramref name="maxPages"/> pages are returned.</summary>
    public static IAsyncEnumerable<DownloadReplicaPageResponse> DownloadReplicaPagesAsync(
        this IFeatureReplicaPageClient client,
        DownloadReplicaPageRequest request,
        int maxPages,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxPages, 0);

        return DownloadReplicaPagesCoreAsync(client, request, maxPages, cancellationToken);
    }

    private static async IAsyncEnumerable<DownloadReplicaPageResponse> DownloadReplicaPagesCoreAsync(
        IFeatureReplicaPageClient client,
        DownloadReplicaPageRequest request,
        int maxPages,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seenTokens = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(request.PageToken))
        {
            seenTokens.Add(request.PageToken);
        }

        var current = request;
        var pageCount = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = await client.DownloadReplicaPageAsync(current, cancellationToken).ConfigureAwait(false);
            pageCount++;
            yield return page;

            if (string.IsNullOrEmpty(page.NextPageToken))
            {
                yield break;
            }

            if (seenTokens.Contains(page.NextPageToken))
            {
                throw new InvalidOperationException($"Replica page pagination repeated page token '{page.NextPageToken}'.");
            }

            if (pageCount >= maxPages)
            {
                throw new InvalidOperationException($"Replica page pagination exceeded the maximum page limit of {maxPages}.");
            }

            seenTokens.Add(page.NextPageToken);
            current = CreateNextPageRequest(request, page.NextPageToken);
        }
    }

    private static DownloadReplicaPageRequest CreateNextPageRequest(
        DownloadReplicaPageRequest initial,
        string nextPageToken)
        => new()
        {
            ServiceId = initial.ServiceId,
            LayerId = initial.LayerId,
            Checkpoint = initial.Checkpoint,
            PageToken = nextPageToken,
            PageSize = initial.PageSize
        };

    /// <summary>Waits for a gRPC process job to reach a terminal state within the specified timeout.</summary>
    public static Task<HonuaProcessJobStatus> WaitForTerminalAsync(
        this IHonuaProcessGrpcClient client,
        string jobId,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
        => client.WaitForTerminalAsync(jobId, new HonuaProcessWaitOptions { Timeout = timeout }, cancellationToken);

    /// <summary>Waits for a gRPC process job to reach a terminal state using the supplied wait options.</summary>
    public static async Task<HonuaProcessJobStatus> WaitForTerminalAsync(
        this IHonuaProcessGrpcClient client,
        string jobId,
        HonuaProcessWaitOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        ArgumentNullException.ThrowIfNull(options);
        ValidateDuration(options.Timeout, nameof(options));
        ValidateDuration(options.PollingInterval, nameof(options));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.Timeout);
        try
        {
            return await PollUntilTerminalAsync(client, jobId, options.PollingInterval, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw CreateWaitTimeoutException(jobId, ex);
        }
        catch (HonuaGrpcException ex) when (ex.StatusCode == StatusCode.Cancelled && !cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw CreateWaitTimeoutException(jobId, ex);
        }
    }

    private static HonuaGrpcException CreateWaitTimeoutException(string jobId, Exception innerException)
        => new(
            StatusCode.DeadlineExceeded,
            $"Process job '{jobId}' exceeded the elapsed timeout. The server job may still be running.",
            innerException);

    private static async Task<HonuaProcessJobStatus> PollUntilTerminalAsync(
        IHonuaProcessGrpcClient client,
        string jobId,
        TimeSpan pollingInterval,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var status = await client.GetJobAsync(jobId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(status.JobId, jobId, StringComparison.Ordinal))
            {
                throw new HonuaGrpcException(StatusCode.Internal, $"Job status returned a missing or mismatched jobID for '{jobId}'.");
            }

            if (TryEvaluateTerminal(jobId, status))
            {
                return status;
            }

            await Task.Delay(pollingInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool TryEvaluateTerminal(string jobId, HonuaProcessJobStatus status) => status.Status switch
    {
        "successful" => true,
        "accepted" or "running" => false,
        "failed" or "dismissed" => throw new HonuaGrpcException(
            StatusCode.FailedPrecondition,
            $"Process job '{jobId}' {status.Status}: {status.Message}"),
        _ => throw new HonuaGrpcException(
            StatusCode.Internal,
            $"Process job '{jobId}' returned an unknown status '{status.Status}'.")
    };

    private static void ValidateDuration(TimeSpan value, string paramName)
    {
        if (value <= TimeSpan.Zero || value.TotalMilliseconds > uint.MaxValue - 1)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                value,
                "Duration must be positive and at most 4294967294 milliseconds.");
        }
    }
}
