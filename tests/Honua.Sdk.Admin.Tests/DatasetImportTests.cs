// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Admin.Tests;

public sealed class DatasetImportTests
{
    [Fact]
    public async Task GetSupportedImportFormatsAsync_ReturnsExtensionsAndDescriptions()
    {
        var client = TestHelpers.CreateClient(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/v1/admin/import/formats", request.RequestUri!.AbsolutePath);
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
            {
                supportedExtensions = new[] { ".geojson", ".gpkg", ".parquet" },
                formatDescriptions = new Dictionary<string, string>
                {
                    [".geojson"] = "GeoJSON - Web-standard JSON format",
                    [".gpkg"] = "GeoPackage - OGC SQLite-based format",
                },
            }));
        });

        var formats = await client.GetSupportedImportFormatsAsync();
        Assert.Equal([".geojson", ".gpkg", ".parquet"], formats.SupportedExtensions);
        Assert.Equal("GeoJSON - Web-standard JSON format", formats.FormatDescriptions[".geojson"]);
    }

    [Fact]
    public async Task GetImportLimitsAsync_DeserializesLimitsAndIntegerValidityMode()
    {
        var client = TestHelpers.CreateClient(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/v1/admin/import/limits", request.RequestUri!.AbsolutePath);
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(CreateLimitsPayload()));
        });

        var limits = await client.GetImportLimitsAsync();
        Assert.Equal(1000, limits.BatchSize);
        Assert.Equal(104_857_600L, limits.BackgroundJobThresholdBytes);
        Assert.Equal(DatasetImportGeometryValidityMode.Repair, limits.GeometryValidityMode);
        Assert.Equal(2, limits.MaxConcurrentBackgroundJobs);
    }

    [Fact]
    public async Task ImportDatasetAsync_FromStream_SendsMultipartFieldsAndPreservesCallerStream()
    {
        var captured = new Dictionary<string, string>(StringComparer.Ordinal);
        var client = TestHelpers.CreateClient(async request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/api/v1/admin/import/upload", request.RequestUri!.AbsolutePath);
            await CaptureMultipartAsync(Assert.IsType<MultipartFormDataContent>(request.Content), captured);
            return TestHelpers.CreateRawJsonResponse(CreateSyncImportPayload());
        });

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("gpkg-bytes"));
        var outcome = await client.ImportDatasetAsync(CreateRichMultipartRequest(stream));

        Assert.True(stream.CanRead);
        AssertMultipartFields(captured);
        Assert.False(outcome.IsBackgroundJob);
        Assert.True(outcome.Succeeded);
        Assert.Equal(DatasetFileFormat.GeoPackage, outcome.Result!.Format);
        Assert.Equal(42, outcome.Result.FeatureCount);
        Assert.Equal("parcel_id", Assert.Single(outcome.Result.TypedColumns).Name);
        Assert.Equal(DatasetImportValidationSeverity.Warning, Assert.Single(outcome.Result.ValidationErrors).Severity);
    }

    [Fact]
    public async Task ImportDatasetAsync_FromFilePath_InfersFileNameAndStreamsFile()
    {
        var tempFile = Path.Join(Path.GetTempPath(), $"honua-import-{Guid.NewGuid():N}.geojson");
        await File.WriteAllTextAsync(tempFile, "{\"type\":\"FeatureCollection\",\"features\":[]}");
        try
        {
            string? sentFileName = null;
            var client = TestHelpers.CreateClient(request =>
            {
                var multipart = Assert.IsType<MultipartFormDataContent>(request.Content);
                sentFileName = multipart.First().Headers.ContentDisposition!.FileName!.Trim('"');
                return Task.FromResult(TestHelpers.CreateRawJsonResponse(new
                {
                    success = true,
                    featureCount = 0,
                    tableName = "empty_layer",
                    format = "GeoJson",
                }));
            });

            var outcome = await client.ImportDatasetAsync(new DatasetImportRequest
            {
                TableName = "empty_layer",
                FilePath = tempFile,
            });

            Assert.Equal(Path.GetFileName(tempFile), sentFileName);
            Assert.True(outcome.Succeeded);
            Assert.Equal(DatasetFileFormat.GeoJson, outcome.Result!.Format);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task ImportDatasetAsync_FromStream_OmitsLoadModeWhenUnset()
    {
        var captured = new Dictionary<string, string>(StringComparer.Ordinal);
        var client = TestHelpers.CreateClient(async request =>
        {
            await CaptureMultipartAsync(Assert.IsType<MultipartFormDataContent>(request.Content), captured);
            return TestHelpers.CreateRawJsonResponse(CreateSyncImportPayload());
        });

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("gpkg-bytes"));
        await client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "parcels",
            Content = stream,
            FileName = "parcels.gpkg",
        });

        Assert.DoesNotContain("LoadMode", captured.Keys);
        Assert.DoesNotContain("OverwriteExisting", captured.Keys);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(DatasetImportLoadMode.CreateOnly)]
    [InlineData(DatasetImportLoadMode.Append)]
    [InlineData(DatasetImportLoadMode.Replace)]
    public async Task ImportDatasetAsync_FromSourceUrl_SendsOnlyServerDeclaredFields(DatasetImportLoadMode? loadMode)
    {
        string[] allowedFields =
        [
            "sourceUrl",
            "fileName",
            "tableName",
            "targetSchema",
            "sourceSrid",
            "datumTransformationWkid",
            "datumTransformationName",
            "coordinateEpoch",
            "targetSrid",
            "loadMode",
            "forceBackground",
            "trackProgress",
        ];

        string[]? sentFields = null;
        string? sentLoadMode = null;
        var client = TestHelpers.CreateClient(async request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/api/v1/admin/import/upload-url", request.RequestUri!.AbsolutePath);
            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            sentFields = doc.RootElement.EnumerateObject().Select(property => property.Name).ToArray();
            sentLoadMode = doc.RootElement.TryGetProperty("loadMode", out var modeProp) ? modeProp.GetString() : null;
            Assert.Equal("https://data.example/parcels.parquet", doc.RootElement.GetProperty("sourceUrl").GetString());
            Assert.Equal("parcels", doc.RootElement.GetProperty("tableName").GetString());
            Assert.Equal("custom.parquet", doc.RootElement.GetProperty("fileName").GetString());

            return TestHelpers.CreateRawJsonResponse(new
            {
                success = true,
                featureCount = 500,
                tableName = "parcels",
                sourceKind = "url",
                sourceUrl = "https://data.example/parcels.parquet",
                format = "GeoParquet",
            });
        });

        var outcome = await client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "parcels",
            SourceUrl = new Uri("https://data.example/parcels.parquet"),
            FileName = "custom.parquet",
            LoadMode = loadMode,
        });

        Assert.True(outcome.Succeeded);
        Assert.Equal(DatasetFileFormat.GeoParquet, outcome.Result!.Format);
        Assert.Equal(500, outcome.Result.FeatureCount);
        Assert.NotNull(sentFields);
        Assert.All(sentFields, field => Assert.Contains(field, allowedFields));
        Assert.DoesNotContain("overwriteExisting", sentFields);
        Assert.Equal(loadMode?.ToString(), sentLoadMode);
    }

    [Fact]
    public async Task ImportDatasetAsync_ValidatesInvalidRequestsBeforeSending()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("Should not send"));

        await Assert.ThrowsAsync<ArgumentNullException>(() => client.ImportDatasetAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ImportDatasetAsync(new DatasetImportRequest { TableName = "t" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "t",
            Content = new MemoryStream(),
        }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "t",
            SourceUrl = new Uri("ftp://example.com/a.zip"),
        }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "t",
            SourceUrl = new Uri("https://example.com/a.gpkg"),
            SourceLayer = "layer1",
        }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "t",
            SourceUrl = new Uri("https://example.com/a.geojson"),
            CoordinateEpoch = double.NaN,
        }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ImportDatasetAsync(new DatasetImportRequest
        {
            TableName = "t",
            SourceUrl = new Uri("https://example.com/a.geojson"),
            LoadMode = (DatasetImportLoadMode)99,
        }));
    }

    [Fact]
    public void AddHonuaAdmin_RegistersImportAndExportFacets()
    {
        var services = new ServiceCollection();
        services.AddHonuaAdmin(o =>
        {
            o.BaseAddress = new Uri("https://maps.example");
            o.ApiKey = "test-key";
        });

        using var provider = services.BuildServiceProvider();
        Assert.IsType<HonuaAdminClient>(provider.GetRequiredService<IHonuaAdminImportClient>());
        Assert.IsType<HonuaAdminClient>(provider.GetRequiredService<IHonuaAdminExportClient>());
    }

    private static async Task CaptureMultipartAsync(MultipartFormDataContent multipart, Dictionary<string, string> captured)
    {
        foreach (var part in multipart)
        {
            var disp = part.Headers.ContentDisposition!;
            var name = disp.Name!.Trim('"');
            if (!string.IsNullOrEmpty(disp.FileName))
            {
                captured["__fileName"] = disp.FileName.Trim('"');
                captured["__fileContent"] = await part.ReadAsStringAsync();
            }
            else
            {
                captured[name] = await part.ReadAsStringAsync();
            }
        }
    }

    private static DatasetImportRequest CreateRichMultipartRequest(Stream stream) => new()
    {
        TableName = "parcels",
        Content = stream,
        FileName = "parcels.gpkg",
        ContentType = "application/geopackage+sqlite3",
        TargetSchema = "public",
        SourceSrid = 4326,
        SourceLayer = "tax_parcels",
        TargetSrid = 3857,
        DatumTransformationWkid = 108190,
        DatumTransformationName = "WGS_1984_To_NAD_1983",
        CoordinateEpoch = 2020.5,
        UploadId = "up-123",
        LoadMode = DatasetImportLoadMode.Replace,
        TrackProgress = true,
    };

    private static void AssertMultipartFields(Dictionary<string, string> captured)
    {
        Assert.Equal("parcels.gpkg", captured["__fileName"]);
        Assert.Equal("gpkg-bytes", captured["__fileContent"]);
        Assert.Equal("parcels", captured["TableName"]);
        Assert.Equal("public", captured["TargetSchema"]);
        Assert.Equal("4326", captured["SourceSrid"]);
        Assert.Equal("tax_parcels", captured["SourceLayer"]);
        Assert.Equal("3857", captured["TargetSrid"]);
        Assert.Equal("108190", captured["DatumTransformationWkid"]);
        Assert.Equal("WGS_1984_To_NAD_1983", captured["DatumTransformationName"]);
        Assert.Equal("2020.5", captured["CoordinateEpoch"]);
        Assert.Equal("up-123", captured["UploadId"]);
        Assert.Equal("Replace", captured["LoadMode"]);
        Assert.DoesNotContain("OverwriteExisting", captured.Keys);
        Assert.Equal("true", captured["TrackProgress"]);
    }

    private static object CreateSyncImportPayload() => new
    {
        success = true,
        featureCount = 42,
        tableName = "parcels",
        physicalTableName = "imported_parcels",
        schema = "public",
        sourceKind = "file",
        format = "GeoPackage",
        detectedSrid = 4326,
        storedSrid = 3857,
        reprojected = true,
        repairedGeometryCount = 1,
        typedColumns = new[] { new { name = "parcel_id", postgresType = "text" } },
        validationErrors = new[] { new { code = "import.geometry_invalid_repairable", message = "Repaired ring", featureIndex = 3, severity = 1 } },
    };

    private static object CreateLimitsPayload() => new
    {
        batchSize = 1000,
        maxMemoryBytes = 104_857_600L,
        backgroundJobThresholdBytes = 104_857_600L,
        maxObjectStoreImportBytes = 53_687_091_200L,
        maxPreviewSizeBytes = 10_485_760L,
        maxPreviewFeatures = 100,
        maxPreviewCountScan = 100_000,
        streamBufferSize = 65_536,
        useTransactions = true,
        continueOnError = true,
        validateGeometry = true,
        geometryValidityMode = 2,
        maxVertices = 100_000,
        maxRings = 1_000,
        maxWkbSize = 1_048_576L,
        maxSingleFeatureBytes = 67_108_864L,
        maxArchiveEntryBytes = 524_288_000L,
        maxArchiveExtractedBytes = 1_073_741_824L,
        maxArchiveCompressionRatio = 200.0,
        maxArchiveEntries = 10_000,
        maxConcurrentBackgroundJobs = 2,
        maxBackgroundJobQueueDepth = 16,
        skipInvalidGeometry = true,
    };
}
