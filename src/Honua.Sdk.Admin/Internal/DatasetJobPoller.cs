// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Internal;

internal readonly record struct DatasetJobPollSpec<TProgress>(
    Func<CancellationToken, Task<TProgress>> FetchAsync,
    Func<TProgress, bool> IsTerminal,
    string JobDescription);

internal static class DatasetJobPoller
{
    public static async Task<TProgress> PollUntilTerminalAsync<TProgress>(
        DatasetJobPollSpec<TProgress> spec,
        DatasetJobPollOptions? pollOptions,
        CancellationToken cancellationToken)
    {
        var options = pollOptions ?? DatasetJobPollOptions.Default;
        options.Validate();

        using var timeoutCts = new CancellationTokenSource(options.Timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            while (true)
            {
                var progress = await spec.FetchAsync(linkedCts.Token).ConfigureAwait(false);
                if (spec.IsTerminal(progress))
                {
                    return progress;
                }

                await Task.Delay(options.PollInterval, linkedCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException ex) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw HonuaAdminOperationException.WaitExpired($"{spec.JobDescription} did not reach a terminal status within {options.Timeout}.", ex);
        }
    }
}
