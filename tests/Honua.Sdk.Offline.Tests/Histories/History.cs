// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests.Histories;

internal enum HistoryStepKind
{
    LocalAdd,
    LocalUpdate,
    LocalDelete,
    ServerUpdate,
    ServerDelete,
    LoseReply,
    MakeServerUnavailable,
    RejectEdit,
    CancelSync,
    StopDevice,
    Sync,
    ResolveConflicts,
}

/// <summary>One event. The number picks the feature, the field or the moment that the event concerns.</summary>
internal readonly record struct HistoryStep(HistoryStepKind Kind, int Number)
{
    public override string ToString() => $"{Kind}({Number})";
}

/// <summary>A sequence of local edits, server edits, faults and syncs that a seed determines.</summary>
internal sealed record History(int Seed, OfflineConflictStrategy Strategy, IReadOnlyList<HistoryStep> Steps)
{
    private const int LongestHistory = 24;

    private static readonly HistoryStepKind[] Weighted =
    [
        HistoryStepKind.LocalAdd, HistoryStepKind.LocalUpdate, HistoryStepKind.LocalUpdate, HistoryStepKind.LocalUpdate,
        HistoryStepKind.LocalDelete, HistoryStepKind.ServerUpdate, HistoryStepKind.ServerUpdate, HistoryStepKind.ServerDelete,
        HistoryStepKind.LoseReply, HistoryStepKind.MakeServerUnavailable, HistoryStepKind.RejectEdit, HistoryStepKind.CancelSync,
        HistoryStepKind.StopDevice, HistoryStepKind.Sync, HistoryStepKind.Sync, HistoryStepKind.Sync, HistoryStepKind.ResolveConflicts,
    ];

    public static History Generate(int seed)
    {
        var numbers = new SeededNumbers(seed);
        var strategy = (OfflineConflictStrategy)numbers.Next(Enum.GetValues<OfflineConflictStrategy>().Length);
        var steps = Enumerable.Range(0, 3 + numbers.Next(LongestHistory - 3))
            .Select(_ => new HistoryStep(Weighted[numbers.Next(Weighted.Length)], numbers.Next(1000)))
            .ToArray();
        return new History(seed, strategy, steps);
    }

    /// <summary>Removes steps for as long as the history still breaks a rule.</summary>
    public async Task<History> ShrinkAsync(Func<History, Task<bool>> breaksARule)
    {
        var smallest = this;
        for (var length = Steps.Count / 2; length > 0;)
        {
            var shorter = await FindShorterAsync(smallest, length, breaksARule).ConfigureAwait(false);
            length = shorter is null ? length / 2 : Math.Min(length, shorter.Steps.Count);
            smallest = shorter ?? smallest;
        }

        return smallest;
    }

    public override string ToString() => $"seed {Seed}, {Strategy}: {string.Join(", ", Steps)}";

    private static async Task<History?> FindShorterAsync(History history, int length, Func<History, Task<bool>> breaksARule)
    {
        for (var start = 0; start + length <= history.Steps.Count; start++)
        {
            var shorter = history with { Steps = [.. history.Steps.Take(start), .. history.Steps.Skip(start + length)] };
            if (await breaksARule(shorter).ConfigureAwait(false))
            {
                return shorter;
            }
        }

        return null;
    }
}

/// <summary>The SplitMix64 sequence, so that a seed gives the same history on every runtime.</summary>
internal sealed class SeededNumbers(int seed)
{
    private ulong _state = (ulong)seed;

    public int Next(int limit)
    {
        _state += 0x9E3779B97F4A7C15;
        var mixed = (_state ^ (_state >> 30)) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EB;
        return (int)((mixed ^ (mixed >> 31)) % (ulong)limit);
    }
}
