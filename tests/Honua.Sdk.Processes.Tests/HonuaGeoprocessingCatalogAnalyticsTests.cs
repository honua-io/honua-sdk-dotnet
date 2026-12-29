// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class HonuaGeoprocessingCatalogAnalyticsTests
{
    private const string SampleGeoJson = """{"type":"FeatureCollection","features":[]}""";
    private static readonly string SampleWkbBase64 = Convert.ToBase64String([1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

    private const string CatalogClusterDescription = """
        {
          "id": "analytics.cluster",
          "jobControlOptions": ["async-execute"],
          "outputTransmission": ["value"],
          "outputs": {"outputFeatureLayer":{"schema":{"contentMediaType":"application/geo+json","type":"object"}}},
          "inputs": {
            "layerId": {"minOccurs":1,"schema":{"type":"string"}},
            "algorithm": {"minOccurs":0,"schema":{"type":"string"}},
            "eps": {"minOccurs":0,"schema":{"type":"number"}},
            "minPoints": {"minOccurs":0,"schema":{"type":"integer"}},
            "k": {"minOccurs":0,"schema":{"type":"integer"}},
            "returnHullPerCluster": {"minOccurs":0,"schema":{"type":"boolean"}},
            "outStatistics": {"minOccurs":0,"schema":{"type":"string"}},
            "where": {"minOccurs":0,"schema":{"type":"string"}}
          }
        }
        """;

    private const string CatalogDensityDescription = """
        {
          "id": "analytics.density",
          "jobControlOptions": ["async-execute"],
          "outputTransmission": ["value"],
          "outputs": {"outputFeatureLayer":{"schema":{"contentMediaType":"application/geo+json","type":"object"}}},
          "inputs": {
            "layerId": {"minOccurs":1,"schema":{"type":"string"}},
            "mode": {"minOccurs":0,"schema":{"type":"string"}},
            "cellSize": {"minOccurs":1,"schema":{"type":"number"}},
            "weightField": {"minOccurs":0,"schema":{"type":"string"}},
            "where": {"minOccurs":0,"schema":{"type":"string"}}
          }
        }
        """;

    [Fact]
    public async Task CatalogClusterAndDensity_EmitExactIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = new HonuaProcessesClient(new HttpClient(CreateChainHandler(calls, CatalogClusterDescription, CatalogDensityDescription))
        {
            BaseAddress = new Uri("https://example.test"),
        });
        var catalog = HonuaLayerReference.FromCatalogLayer(7, selection: new HonuaLayerSelection { Where = "status = 'active'" });

        _ = await client.ClusterCatalogAsync(
            catalog,
            new HonuaCatalogClusterOptions { Algorithm = "dbscan", Eps = 120.5, MinPoints = 3, ReturnHullPerCluster = true, OutStatistics = "[]" });
        _ = await client.ClusterCatalogAsync(
            catalog,
            new HonuaCatalogClusterOptions { Algorithm = "k-means", K = 4 });
        _ = await client.DensityCatalogAsync(
            catalog,
            new HonuaCatalogDensityOptions { CellSize = 250, Mode = "Hex", WeightField = "pop" });

        Assert.Equal(3, calls.Count);
        Assert.Equal("analytics.cluster", calls[0].ProcessId);
        Assert.Equal("7", calls[0].Inputs.GetProperty("layerId").GetString());
        Assert.Equal("dbscan", calls[0].Inputs.GetProperty("algorithm").GetString());
        Assert.Equal("true", calls[0].Inputs.GetProperty("returnHullPerCluster").GetString());
        Assert.Equal("[]", calls[0].Inputs.GetProperty("outStatistics").GetString());
        Assert.Equal("kmeans", calls[1].Inputs.GetProperty("algorithm").GetString());
        Assert.Equal("4", calls[1].Inputs.GetProperty("k").GetString());
        Assert.Equal("analytics.density", calls[2].ProcessId);
        Assert.Equal("hex", calls[2].Inputs.GetProperty("mode").GetString());
        Assert.Equal("250", calls[2].Inputs.GetProperty("cellSize").GetString());
        Assert.Equal("pop", calls[2].Inputs.GetProperty("weightField").GetString());
    }

    [Fact]
    public async Task EnrichmentAndConversion_EmitExactIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var catalog = HonuaLayerReference.FromCatalogLayer(7, selection: new HonuaLayerSelection { Where = "status = 'active'" });
        var inline = HonuaLayerReference.FromGeoJson(SampleGeoJson);

        _ = await client.EnrichFeaturesAsync(
            catalog,
            new HonuaEnrichProcessOptions
            {
                DatasetId = "demographics",
                Method = "Within-Distance",
                Distance = 500,
                OutputFields = ["population", "income"],
                Aggregates = ["population:sum", "income:mean"],
                Bbox = [-158, 21, -157, 22],
                MaxInputFeatures = 5000,
                MaxCarriedMatchValues = 100000,
            });
        _ = await client.EnrichFeaturesAsync(
            inline,
            new HonuaEnrichProcessOptions { DatasetId = "demographics", Predicate = "Intersects" });
        _ = await client.ConvertGeometryFormatAsync(
            new HonuaGeometryFormatOptions { GeometryWkbBase64 = SampleWkbBase64, Target = "GeoJSON" });
        _ = await client.ProjectFeatureLayerAsync(
            catalog,
            new HonuaFeatureProjectOptions { TargetSrid = 3857 });

        Assert.Equal(4, calls.Count);
        Assert.Equal("enrichment.enrich", calls[0].ProcessId);
        Assert.Equal("demographics", calls[0].Inputs.GetProperty("datasetId").GetString());
        Assert.Equal("within-distance", calls[0].Inputs.GetProperty("method").GetString());
        Assert.Equal("population,income", calls[0].Inputs.GetProperty("outputFields").GetString());
        Assert.Equal("population:sum;income:mean", calls[0].Inputs.GetProperty("aggregates").GetString());
        Assert.Equal("-158,21,-157,22", calls[0].Inputs.GetProperty("bbox").GetString());
        Assert.Equal("5000", calls[0].Inputs.GetProperty("maxInputFeatures").GetString());
        Assert.StartsWith("data:application/geo+json;base64,", calls[1].Inputs.GetProperty("input").GetString());
        Assert.Equal("intersects", calls[1].Inputs.GetProperty("predicate").GetString());
        Assert.Equal("conversion.geometry-format", calls[2].ProcessId);
        Assert.Equal("geojson", calls[2].Inputs.GetProperty("target").GetString());
        Assert.Equal(SampleWkbBase64, calls[2].Inputs.GetProperty("geometry").GetString());
        Assert.Equal("conversion.feature-project", calls[3].ProcessId);
        Assert.Equal("3857", calls[3].Inputs.GetProperty("targetSrid").GetString());
    }

    [Fact]
    public async Task CatalogAnalyticsAndConversion_ValidateInputs()
    {
        var client = CreateRecordingClient([]);
        var catalog = HonuaLayerReference.FromCatalogLayer(7);
        var inline = HonuaLayerReference.FromGeoJson(SampleGeoJson);

        await Assert.ThrowsAsync<ArgumentException>(() => client.ClusterCatalogAsync(inline, new HonuaCatalogClusterOptions { Eps = 10, MinPoints = 2 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ClusterCatalogAsync(catalog, new HonuaCatalogClusterOptions { Eps = 10, MinPoints = 2, OutStatistics = "[]" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.DensityCatalogAsync(inline, new HonuaCatalogDensityOptions { CellSize = 100 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.DensityCatalogAsync(catalog, new HonuaCatalogDensityOptions { CellSize = 100, Mode = "triangle" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.EnrichFeaturesAsync(inline, new HonuaEnrichProcessOptions { DatasetId = "d", Bbox = [0, 0, 1, 1] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.EnrichFeaturesAsync(catalog, new HonuaEnrichProcessOptions { DatasetId = "d", Bbox = [0, 0, 1] }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.EnrichFeaturesAsync(catalog, new HonuaEnrichProcessOptions { DatasetId = "d", MaxInputFeatures = 0 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ConvertGeometryFormatAsync(new HonuaGeometryFormatOptions { GeometryWkbBase64 = "not-base64!", Target = "wkt" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ConvertGeometryFormatAsync(new HonuaGeometryFormatOptions { GeometryWkbBase64 = SampleWkbBase64, Target = "gml" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ProjectFeatureLayerAsync(inline, new HonuaFeatureProjectOptions { TargetSrid = 3857 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ProjectFeatureLayerAsync(catalog, new HonuaFeatureProjectOptions { TargetSrid = 0 }));
    }
}
