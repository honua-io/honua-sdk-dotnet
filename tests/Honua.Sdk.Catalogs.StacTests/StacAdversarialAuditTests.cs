// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Catalogs.Stac;

namespace Honua.Sdk.Catalogs.StacTests;

public sealed class StacAdversarialAuditTests
{
    [Fact]
    public void StacPageRequest_GetNextLink_RetainsNonRestrictedHeadersAndStripsAuth()
    {
        var headers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Search-After"] = "cursor-2",
            ["Authorization"] = "Bearer secret",
        };
        var pageRequest = new StacPageRequest(new Uri("https://example.test/stac/search"), body: null, headers);

        using var message = pageRequest.CreateMessage();

        Assert.Equal(HttpMethod.Get, message.Method);
        Assert.True(message.Headers.TryGetValues("Search-After", out var values));
        Assert.Equal("cursor-2", Assert.Single(values));
        Assert.False(message.Headers.Contains("Authorization"));
    }
}
