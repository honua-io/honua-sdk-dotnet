// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Testing;

/// <summary>What the pinned server declares about its processes, without titles, descriptions and links.</summary>
internal static class PinnedServerProcesses
{
    private const string ResourceName = "pinned-server-processes.json";

    public static IReadOnlyDictionary<string, JsonElement> All { get; } = Load();

    private static Dictionary<string, JsonElement> Load()
    {
        using var stream = typeof(PinnedServerProcesses).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} is not embedded in the test assembly.");
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.Clone().EnumerateObject()
            .ToDictionary(process => process.Name, process => process.Value, StringComparer.Ordinal);
    }
}
