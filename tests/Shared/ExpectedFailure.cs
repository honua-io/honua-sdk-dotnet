// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Xunit.Sdk;

namespace Honua.Sdk.Testing;

internal static class ExpectedFailure
{
    public static Task WaitingOnAsync(string issue, string symptom, Action correctBehaviour)
        => WaitingOnAsync(issue, symptom, () =>
        {
            correctBehaviour();
            return Task.CompletedTask;
        });

    public static async Task WaitingOnAsync(string issue, string symptom, Func<Task> correctBehaviour)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(issue);
        ArgumentException.ThrowIfNullOrWhiteSpace(symptom);

        try
        {
            await correctBehaviour();
        }
        catch (Exception failure) when (failure.Message.Contains(symptom, StringComparison.Ordinal))
        {
            return;
        }
        catch (Exception failure)
        {
            throw new XunitException(
                $"Expected the failure tracked by {issue} ('{symptom}'), but the test failed differently: {failure.Message}",
                failure);
        }

        throw new XunitException(
            $"The behaviour tracked by {issue} is now correct. Remove the expected-failure wrapper and keep the assertions.");
    }
}
