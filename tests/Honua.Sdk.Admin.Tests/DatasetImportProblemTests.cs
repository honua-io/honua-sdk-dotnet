// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;

namespace Honua.Sdk.Admin.Tests;

public sealed class DatasetImportProblemTests
{
    private const string RowProblem = """
        {"type":"https://honua.io/problems/admin","title":"Unprocessable Entity","status":422,
         "detail":"Every row failed validation.","code":"import.all_rows_failed","errors":[
         {"code":"import.geometry_missing","severity":"error","path":"/features/3","message":"Feature has no geometry.","fieldId":"geometry"},
         {"code":"import.warning","severity":"warning","message":"2 records were skipped."}]}
        """;

    [Fact]
    public async Task ImportDatasetAsync_RefusedImport_ExposesCodeRowsAndWarnings()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(Problem(HttpStatusCode.UnprocessableEntity, RowProblem)));

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
        var error = await Assert.ThrowsAsync<HonuaAdminApiException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "parcels",
            Content = stream,
            FileName = "parcels.geojson",
        }));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.StatusCode);
        Assert.Equal("Every row failed validation.", error.ProblemDetails!.Detail);
        var receipt = error.FailureReceipt!;
        Assert.Equal("import.all_rows_failed", receipt.Code);
        var row = Assert.Single(receipt.FieldErrors, failure => failure.Code != "import.warning");
        Assert.Equal(("import.geometry_missing", "/features/3", "geometry", "Feature has no geometry."), (row.Code, row.Path, row.FieldId, row.Message));
        var warning = Assert.Single(receipt.FieldErrors, failure => failure.Code == "import.warning");
        Assert.Equal("2 records were skipped.", warning.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task ImportDatasetAsync_RefusedImport_KeepsTheStatusAndCode(HttpStatusCode status)
    {
        var problem = $$"""{"title":"Refused","status":{{(int)status}},"detail":"The import did not complete.","code":"import.refused"}""";
        var client = TestHelpers.CreateClient(_ => Task.FromResult(Problem(status, problem)));

        var error = await Assert.ThrowsAsync<HonuaAdminApiException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "parcels",
            SourceUrl = new Uri("https://data.example.test/parcels.geojson"),
        }));

        Assert.Equal(status, error.StatusCode);
        Assert.Equal("import.refused", error.FailureReceipt!.Code);
        Assert.Equal("The import did not complete.", error.Message);
    }

    [Fact]
    public async Task ImportRasterAsync_RefusedImport_ThrowsWithTheServerReason()
    {
        const string problem = """{"title":"Unprocessable Entity","status":422,"detail":"The raster has no georeference."}""";
        var client = TestHelpers.CreateClient(_ => Task.FromResult(Problem(HttpStatusCode.UnprocessableEntity, problem)));

        await using var stream = new MemoryStream([1, 2, 3]);
        var error = await Assert.ThrowsAsync<HonuaAdminApiException>(() => client.ImportRasterAsync(new RasterImportRequest
        {
            Content = stream,
            FileName = "elevation.tif",
            LayerId = 1,
            Name = "Elevation",
        }));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, error.StatusCode);
        Assert.Equal("The raster has no georeference.", error.Message);
    }

    private static HttpResponseMessage Problem(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/problem+json"),
    };
}
