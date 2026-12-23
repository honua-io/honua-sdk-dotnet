// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Testing;

internal sealed class CorpusFile
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "FormatCorpus");

    private static readonly Lazy<JsonDocument> ExpectedValues =
        new(() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root, "expected.json"))));

    private CorpusFile(string name, JsonElement expected)
    {
        Name = name;
        Expected = expected;
    }

    public string Name { get; }

    public JsonElement Expected { get; }

    public string FullPath => Path.Combine(Root, Name);

    public string? Crs => Expected.GetProperty("crs").GetString();

    public static CorpusFile Get(string name) => new(name, ExpectedValues.Value.RootElement.GetProperty(name));

    public static IEnumerable<string> NamesWithExtension(params string[] extensions)
        => ExpectedValues.Value.RootElement.EnumerateObject()
            .Select(file => file.Name)
            .Where(name => extensions.Contains(Path.GetExtension(name)));

    public byte[] ReadBytes() => File.ReadAllBytes(FullPath);
}
