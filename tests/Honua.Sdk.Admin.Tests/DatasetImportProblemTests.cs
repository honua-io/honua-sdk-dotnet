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

        Assert.IsType<HonuaAdminApiException>(error);
        Assert.Equal(status, error.StatusCode);
        Assert.Equal("import.refused", error.FailureReceipt!.Code);
        Assert.Equal("The import did not complete.", error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Accepted)]
    public async Task ImportDatasetAsync_UnreadableAnswer_MayHaveCommitted(HttpStatusCode status)
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent("{\"jobId\":", Encoding.UTF8, "application/json"),
        }));

        var error = await Assert.ThrowsAsync<HonuaAdminApiException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "parcels",
            SourceUrl = new Uri("https://data.example.test/parcels.geojson"),
        }));

        Assert.True(error.WriteMayHaveCommitted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImportDatasetAsync_TargetExists409_ThrowsTypedException(bool useUrl)
    {
        const string problem = """{"type":"https://honua.io/problems/admin","title":"Conflict","status":409,"detail":"Table 'parcels' already exists.","code":"import.target_exists"}""";
        var client = TestHelpers.CreateClient(_ => Task.FromResult(Problem(HttpStatusCode.Conflict, problem)));

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
        var request = useUrl
            ? new DatasetImportRequest { TableName = "parcels", SourceUrl = new Uri("https://data.example.test/parcels.geojson") }
            : new DatasetImportRequest { TableName = "parcels", Content = stream, FileName = "parcels.geojson" };

        var error = await Assert.ThrowsAsync<DatasetImportTargetExistsException>(() => client.ImportDatasetAsync(request));

        Assert.IsAssignableFrom<HonuaAdminApiException>(error);
        Assert.Equal(HttpStatusCode.Conflict, error.StatusCode);
        Assert.Equal("parcels", error.TableName);
        Assert.Equal("import.target_exists", error.FailureReceipt!.Code);
        Assert.Equal("Table 'parcels' already exists.", error.Message);
        Assert.Equal("Table 'parcels' already exists.", error.ProblemDetails!.Detail);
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
