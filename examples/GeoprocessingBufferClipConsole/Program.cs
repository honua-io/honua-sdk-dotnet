// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Exceptions;
using Honua.Sdk.Processes.Extensions;
using Honua.Sdk.Processes.Models;
using Microsoft.Extensions.DependencyInjection;

if (!Uri.TryCreate(Environment.GetEnvironmentVariable("HONUA_BASE_URL"), UriKind.Absolute, out var baseAddress))
{
    await Console.Error.WriteLineAsync("Set HONUA_BASE_URL to a live Honua Server URL. See this sample's README.");
    return 2;
}

var services = new ServiceCollection();
services.AddHonuaProcesses(options =>
{
    options.BaseAddress = baseAddress;
    options.ApiKey = Environment.GetEnvironmentVariable("HONUA_API_KEY");
    options.BearerToken = Environment.GetEnvironmentVariable("HONUA_BEARER_TOKEN");
    options.Timeout = TimeSpan.FromMinutes(2);
});
await using var provider = services.BuildServiceProvider();
var processes = provider.GetRequiredService<IHonuaProcessesClient>();
using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancelHandler = (_, args) =>
{
    args.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancelHandler;

try
{
    var wgs84 = HonuaCrsReference.FromEpsg(4326);
    var seedPoints = HonuaLayerReference.FromGeoJson("""
        {"type":"FeatureCollection","features":[
          {"type":"Feature","properties":{"name":"Honolulu seed point"},"geometry":
            {"type":"Point","coordinates":[-157.86,21.31]}}
        ]}
        """, wgs84);

    var clipBoundary = HonuaLayerReference.FromGeoJson("""
        {"type":"FeatureCollection","features":[
          {"type":"Feature","properties":{"name":"Honolulu study area"},"geometry":
            {"type":"Polygon","coordinates":[[[-157.88,21.29],[-157.84,21.29],[-157.84,21.33],[-157.88,21.33],[-157.88,21.29]]]}}
        ]}
        """, wgs84);

    var chainOptions = new HonuaGeoprocessingChainOptions
    {
        Crs = wgs84,
        IdempotencyPrefix = $"buffer-clip-{Guid.NewGuid():N}",
        Execution = new HonuaGeoprocessingExecutionOptions { Timeout = TimeSpan.FromMinutes(2) }
    };

    var run = await processes
        .Chain(seedPoints, chainOptions)
        .Buffer(1000, new HonuaBufferOptions { Unit = "meters" })
        .Clip(clipBoundary)
        .RunAsync(cancellation.Token);

    var outputDirectory = Path.Combine(Environment.CurrentDirectory, $"buffer-clip-{Guid.NewGuid():N}");
    Directory.CreateDirectory(outputDirectory);
    await SaveStepOutputAsync("buffer", run.Steps[0], outputDirectory, cancellation.Token);
    await SaveStepOutputAsync("clip", run.Steps[1], outputDirectory, cancellation.Token);
    return 0;
}
catch (HonuaProcessesException ex)
{
    await Console.Error.WriteLineAsync($"Process request failed ({(int)ex.StatusCode}), job {ex.JobId ?? "not observed"}: {ex.Message}");
    return 1;
}
catch (OperationCanceledException)
{
    await Console.Error.WriteLineAsync("Waiting cancelled. Any admitted server job may still be running.");
    return 1;
}
finally
{
    Console.CancelKeyPress -= cancelHandler;
}

static async Task SaveStepOutputAsync(
    string name,
    HonuaGeoprocessingChainStepResult step,
    string directory,
    CancellationToken cancellationToken)
{
    var path = Path.Combine(directory, name + ".json");
    var json = JsonSerializer.Serialize(step.Results, SampleJsonContext.Default.HonuaProcessResults);
    await File.WriteAllTextAsync(path, json, cancellationToken);
    await Console.Out.WriteLineAsync(
        $"{name} ({step.ProcessId}): {new Uri(path).AbsoluteUri}; job: {step.Job.JobId}; key: {step.IdempotencyKey ?? "none"}".AsMemory(),
        cancellationToken);
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(HonuaProcessResults))]
internal sealed partial class SampleJsonContext : JsonSerializerContext
{
}
