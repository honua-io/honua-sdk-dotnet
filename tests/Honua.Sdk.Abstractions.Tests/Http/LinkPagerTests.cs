// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions.Tests.Http;

public sealed class LinkPagerTests
{
    [Fact]
    public async Task ReadPagesAsync_FollowsEveryPageWithoutACap()
        => Assert.Equal(1000, (await ReadAsync(page => new(page, 1, page < 999 ? $"{page + 1}" : null))).Count);

    [Fact]
    public async Task ReadPagesAsync_EmptyLastPage_IsReturned()
        => Assert.Equal([0, 1], await ReadAsync(page => page == 0 ? new(page, 1, "1") : new(page, 0, null)));

    [Fact]
    public async Task ReadPagesAsync_EmptyPageWithNext_Throws()
        => await AssertInvalidResponseAsync(page => new(page, page == 0 ? 1 : 0, $"{page + 1}"));

    [Fact]
    public async Task ReadPagesAsync_EmptyPageThatMayBeEmpty_Continues()
        => Assert.Equal([0, 1, 2], await ReadAsync(page => new(page, page == 1 ? 0 : 1, page < 2 ? $"{page + 1}" : null) { MayBeEmpty = true }));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ReadPagesAsync_ServerThatAlwaysNamesANewPage_Throws(int rows)
    {
        const int moreThanAnyLimit = 1_100_000;

        await AssertInvalidResponseAsync(page => new(page, rows, page < moreThanAnyLimit ? $"{page + 1}" : null) { MayBeEmpty = true });
    }

    [Fact]
    public async Task ReadPagesAsync_MorePagesThanTheBoundWhileExpectedRowsRemain_ReadsEveryRow()
    {
        const int rows = LinkPager.MostPages + 2;

        var pages = await ReadAsync(page => new(page, 1, page < rows - 1 ? $"{page + 1}" : null) { ExpectedRows = rows });

        Assert.Equal(rows, pages.Count);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    public async Task ReadPagesAsync_RepeatedNext_Throws(string repeated)
        => await AssertInvalidResponseAsync(page => new(page, 1, page == 0 ? "1" : repeated));

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public async Task ReadPagesAsync_LeftoverNextAfterEveryExpectedRow_Completes(int lastPageRows)
        => Assert.Equal([0, 1], await ReadAsync(page => page == 0
            ? new(page, 2 - lastPageRows, "1") { ExpectedRows = 2 }
            : new(page, lastPageRows, "1") { ExpectedRows = 2 }));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 3)]
    public async Task ReadPagesAsync_MaxPages_StopsWithoutAnotherRequest(int maxPages, int expectedPages)
    {
        var requests = 0;

        var pages = await ReadAsync(
            page =>
            {
                requests++;
                return new(page, 1, page < 2 ? $"{page + 1}" : null);
            },
            maxPages);

        Assert.Equal(expectedPages, pages.Count);
        Assert.Equal(expectedPages, requests);
    }

    [Fact]
    public async Task ReadPagesAsync_CanceledBetweenPages_Stops()
    {
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            var pages = LinkPager.ReadPagesAsync<int, string>(
                "0", (_, _) => Task.FromResult(ToLinkedPage(new TestPage(0, 1, "1"))), maxPages: null, cancellation.Token);
            await foreach (var _ in pages)
            {
                await cancellation.CancelAsync();
            }
        });
    }

    private static async Task AssertInvalidResponseAsync(Func<int, TestPage> read)
    {
        var error = await Assert.ThrowsAsync<HonuaHttpException>(() => ReadAsync(read));
        Assert.Equal(HonuaFailureKind.InvalidResponse, error.FailureKind);
    }

    private static async Task<List<int>> ReadAsync(Func<int, TestPage> read, int? maxPages = null)
    {
        var pages = new List<int>();
        await foreach (var page in LinkPager.ReadPagesAsync<int, string>(
            "0",
            (request, _) => Task.FromResult(ToLinkedPage(read(int.Parse(request, System.Globalization.CultureInfo.InvariantCulture)))),
            maxPages))
        {
            pages.Add(page);
        }

        return pages;
    }

    private static LinkedPage<int, string> ToLinkedPage(TestPage page)
        => new(page.Number, page.RowCount, page.Next is null ? null : () => page.Next) { ExpectedRows = page.ExpectedRows, MayBeEmpty = page.MayBeEmpty };

    private sealed record TestPage(int Number, int RowCount, string? Next)
    {
        public long? ExpectedRows { get; init; }

        public bool MayBeEmpty { get; init; }
    }
}
