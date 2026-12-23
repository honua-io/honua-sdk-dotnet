// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

public sealed class PagedClientContractTests
{
    private const int MostRequests = 1000;

    public static TheoryData<string> Clients => [.. PagedClients.All.Keys];

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task HundredAndFiftyPages_ReturnsEveryRow(string client)
    {
        var rows = await ReadRowsAsync(client, page => new ScriptedPage([page], page < 150 ? page + 1 : null, TotalRows: 150));

        Assert.Equal(Enumerable.Range(1, 150), rows);
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public Task TwoIdenticalPages_ReturnsEveryRowOrThrows(string client)
        => AssertCompleteOrThrowsAsync(client, [1, 1, 2], page => new ScriptedPage([page < 3 ? 1 : 2], page < 3 ? page + 1 : null, TotalRows: 3));

    [Theory]
    [MemberData(nameof(Clients))]
    public Task EarlyEmptyPage_ReturnsEveryRowOrThrows(string client)
        => AssertCompleteOrThrowsAsync(client, [1], page => new ScriptedPage(page == 1 ? [] : [1], page == 1 ? 2 : null, TotalRows: 1));

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task RepeatedToken_Throws(string client)
    {
        var failure = await Record.ExceptionAsync(() => ReadRowsAsync(client, page => new ScriptedPage([Math.Min(page, 2)], Next: 2, TotalRows: 10)));

        AssertIncompleteRead(failure);
    }

    private static async Task AssertCompleteOrThrowsAsync(string client, int[] expected, Func<int, ScriptedPage> server)
    {
        IReadOnlyList<int> rows = [];
        var failure = await Record.ExceptionAsync(async () => rows = await ReadRowsAsync(client, server));

        if (failure is null)
        {
            Assert.Equal(expected, rows);
            return;
        }

        AssertIncompleteRead(failure);
    }

    private static void AssertIncompleteRead(Exception? failure)
        => Assert.True(failure is InvalidOperationException or HonuaException, $"Expected an incomplete read to throw, but got: {failure}");

    private static async Task<IReadOnlyList<int>> ReadRowsAsync(string clientName, Func<int, ScriptedPage> server)
    {
        var client = PagedClients.All[clientName];
        var requests = 0;
        using var host = new RestClientHost(async (request, cancellationToken) =>
        {
            Assert.True(++requests <= MostRequests, $"{clientName} did not stop after {MostRequests} requests.");
            return await client.AnswerAsync(request, server, cancellationToken);
        });

        return await client.ReadRowsAsync(host);
    }
}
