// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Testing;

namespace Honua.Sdk.Processes.Tests;

public sealed class CrsSpellingTableTests
{
    private static readonly Dictionary<string, CrsWireForm> Requests = new()
    {
        ["HonuaCrsReference.FromCode"] = CrsWireForm.NumericCode,
    };

    public static TheoryData<string, string> RequestsAndSpellings() => CrsSpellingTable.ForEach(Requests.Keys);

    [Theory]
    [MemberData(nameof(RequestsAndSpellings))]
    public Task EverySpelling_IsSentAsTheSameCrsOrRefused(string request, string spelling)
        => CrsSpellingTable.AssertSentAsync(spelling, Requests[request], crs => SendAsync(request, crs));

    private static Task<string?> SendAsync(string request, string crs) => request switch
    {
        "HonuaCrsReference.FromCode" => Task.FromResult(HonuaCrsReference.FromCode(crs).Srid?.ToString()),
        _ => throw new InvalidOperationException($"No request is defined for {request}."),
    };
}
