// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

/// <summary>
/// Client interface for OGC API Features JSON Merge Patch operations.
/// </summary>
public interface IHonuaOgcFeaturesPatchClient
{
    /// <summary>
    /// Applies an RFC 7396 JSON Merge Patch payload to a feature in a collection.
    /// </summary>
    Task<OgcFeature> PatchItemAsync(string collectionId, string featureId, JsonElement patch, CancellationToken cancellationToken = default);
}
