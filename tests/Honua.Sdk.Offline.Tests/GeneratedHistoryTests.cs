// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Globalization;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.Offline.Tests.Histories;

namespace Honua.Sdk.Offline.Tests;

public sealed class GeneratedHistoryTests
{
    private const int DefaultCount = 10_000;

    [Fact]
    public async Task GeneratedHistories_KeepEveryRuleOfOfflineSync()
    {
        var count = ReadNumber("HONUA_OFFLINE_HISTORIES", DefaultCount);
        var firstSeed = ReadNumber("HONUA_OFFLINE_HISTORY_SEED", 1);
        var broken = new ConcurrentQueue<int>();

        await Parallel.ForEachAsync(Enumerable.Range(0, count), async (index, _) =>
        {
            var seed = unchecked(firstSeed + index);
            if (await FindBrokenRuleAsync(History.Generate(seed)) is not null)
            {
                broken.Enqueue(seed);
            }
        });

        if (!broken.IsEmpty)
        {
            Assert.Fail($"{broken.Count} of {count} histories broke a rule. {await HistoryRun.DescribeSmallestAsync(History.Generate(broken.Min()), FindBrokenRuleAsync)}");
        }
    }

    [Fact]
    public void SameSeed_GivesTheSameHistory()
        => Assert.Equal(History.Generate(42).ToString(), History.Generate(42).ToString());

    [Fact]
    public async Task Shrink_KeepsOnlyTheStepsThatBreakTheRule()
    {
        HistoryStep[] cause = [new(HistoryStepKind.LocalAdd, 900), new(HistoryStepKind.Sync, 901)];
        var generated = History.Generate(7).Steps;
        var history = new History(7, OfflineConflictStrategy.ManualReview, [.. generated, cause[0], .. generated, cause[1], .. generated]);

        var smallest = await history.ShrinkAsync(shorter => Task.FromResult(cause.All(shorter.Steps.Contains)));

        Assert.Equal(cause, smallest.Steps);
    }

    private static Task<string?> FindBrokenRuleAsync(History history) => HistoryRun.FindBrokenRuleAsync(history, new InMemoryHistoryServer());

    private static int ReadNumber(string variable, int fallback)
        => Environment.GetEnvironmentVariable(variable) is { Length: > 0 } text ? int.Parse(text, CultureInfo.InvariantCulture) : fallback;
}
