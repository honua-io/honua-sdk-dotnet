using System.Net.Http.Headers;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class HonuaDownloadFileNameTests
{
    [Theory]
    [InlineData("parcels.csv", "parcels.csv")]
    [InlineData("../../parcels.csv", "parcels.csv")]
    [InlineData("C:\\data\\parcels.csv", "parcels.csv")]
    [InlineData("/etc/parcels.csv", "parcels.csv")]
    [InlineData("par:cels?.csv", "parcels.csv")]
    [InlineData("..", null)]
    [InlineData("folder/", null)]
    public void NameFromTheServer_NeverCarriesAPath(string sent, string? expected)
        => Assert.Equal(expected, HonuaDownloadFileName.From(new ContentDispositionHeaderValue("attachment") { FileNameStar = sent }));

    [Fact]
    public void MissingName_IsNull() => Assert.Null(HonuaDownloadFileName.From(new ContentDispositionHeaderValue("attachment")));
}
