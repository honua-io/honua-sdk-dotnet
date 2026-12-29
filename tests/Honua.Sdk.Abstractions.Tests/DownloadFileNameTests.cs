// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Headers;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class DownloadFileNameTests
{
    [Theory]
    [InlineData("\"city parcels.csv\"", "city parcels.csv")]
    [InlineData("\"../../home/user/.profile\"", ".profile")]
    [InlineData("\"C:\\\\temp\\\\parcels.csv\"", "parcels.csv")]
    [InlineData("\"/etc/\"", null)]
    [InlineData("\"..\"", null)]
    [InlineData("\"C:parcels.csv\"", "C_parcels.csv")]
    [InlineData("\"Site photo 10:42.jpg\"", "Site photo 10_42.jpg")]
    [InlineData("\" \"", null)]
    public void Name_HasNoPath(string sent, string? expected)
    {
        using var response = new HttpResponseMessage { Content = new ByteArrayContent([]) };
        response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = sent };

        Assert.Equal(expected, DownloadFileName.Read(response));
    }

    [Fact]
    public void NameWithControlCharacters_IsLeftOut()
    {
        using var response = new HttpResponseMessage { Content = new ByteArrayContent([]) };
        response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = "a\0b.csv" };

        Assert.Null(DownloadFileName.Read(response));
    }
}
