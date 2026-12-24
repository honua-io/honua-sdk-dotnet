// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using Honua.Sdk.Processes;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class LayersWithTheirOwnFeaturesTests
{
    public static TheoryData<HonuaLayerReference> LayersThatHoldTheirOwnFeatures() => new(
        HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[{"type":"Feature","geometry":null,"properties":{}}]}"""),
        HonuaLayerReference.FromArtifact("https://honua.test/artifacts/parks.geojson"));

    [Theory]
    [MemberData(nameof(LayersThatHoldTheirOwnFeatures))]
    public async Task EmptyObjectIdList_OnInlineOrArtifactFeatures_RunsOnNoRows(HonuaLayerReference layer)
    {
        var inputs = await SentInputsAsync(layer with { Selection = new HonuaLayerSelection { ObjectIds = [] } });

        AssertNoFeatures(inputs.GetProperty("input").GetString()!);
        AssertNoFeatures(inputs.GetProperty("overlay").GetString()!);
        Assert.False(inputs.TryGetProperty("where", out _));
    }

    [Theory]
    [MemberData(nameof(LayersThatHoldTheirOwnFeatures))]
    public async Task OtherSelection_OnInlineOrArtifactFeatures_IsRefused(HonuaLayerReference layer)
    {
        HonuaLayerReference[] selections =
        [
            layer with { Where = "status = 'open'" },
            layer with { Selection = new HonuaLayerSelection { Where = "status = 'open'" } },
            layer with { Selection = new HonuaLayerSelection { ObjectIds = [1] } },
            layer with { Selection = new HonuaLayerSelection { Bbox = [1, 2, 3, 4] } },
            layer with { Selection = new HonuaLayerSelection { OutFields = ["status"] } },
        ];

        foreach (var selection in selections)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => SentInputsAsync(selection));
        }
    }

    [Fact]
    public async Task EmptyObjectIdList_OnInlineZones_RunsOnNoZones()
    {
        var inputs = await SentZoneInputsAsync(new HonuaLayerSelection { ObjectIds = [] });

        AssertNoFeatures(Encoding.UTF8.GetString(Convert.FromBase64String(inputs.GetProperty("zones").GetString()!)));
    }

    [Fact]
    public async Task OtherSelection_OnInlineZones_IsRefused()
        => await Assert.ThrowsAsync<ArgumentException>(() => SentZoneInputsAsync(new HonuaLayerSelection { Where = "status = 'open'" }));

    [Theory]
    [MemberData(nameof(LayersThatHoldTheirOwnFeatures))]
    public void LayerReference_EmptyObjectIdList_ProjectsNoFeatures(HonuaLayerReference layer)
    {
        var inputs = (layer with { Selection = new HonuaLayerSelection { ObjectIds = [] } }).ToInputs();

        AssertNoFeatures(Assert.Single(inputs).Value.GetString()!);
    }

    private static void AssertNoFeatures(string layer)
    {
        const string prefix = "data:application/geo+json;base64,";
        var json = layer.StartsWith(prefix, StringComparison.Ordinal)
            ? Encoding.UTF8.GetString(Convert.FromBase64String(layer[prefix.Length..]))
            : layer;
        Assert.Equal("""{"type":"FeatureCollection","features":[]}""", json);
    }

    private static async Task<JsonElement> SentZoneInputsAsync(HonuaLayerSelection selection)
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var zones = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[{"type":"Feature","geometry":null,"properties":{}}]}""") with { Selection = selection };
        _ = await CreateRecordingClient(calls).ZonalStatisticsAsync(
            HonuaRasterReference.FromCatalogLayer(1), new HonuaZonalStatisticsRequest { Zones = zones });
        return Assert.Single(calls).Inputs;
    }

    private static async Task<JsonElement> SentInputsAsync(HonuaLayerReference layer)
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        _ = await CreateRecordingClient(calls).IntersectAsync(layer, layer);
        return Assert.Single(calls).Inputs;
    }
}
