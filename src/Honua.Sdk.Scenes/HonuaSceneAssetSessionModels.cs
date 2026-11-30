// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Scenes;

internal sealed class HonuaSceneAssetSessionJsonConverter : JsonConverter<HonuaSceneAssetSession>
{
    public override HonuaSceneAssetSession Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
        => throw new NotSupportedException("HonuaSceneAssetSession is an opaque host resource and cannot be deserialized.");

    public override void Write(
        Utf8JsonWriter writer,
        HonuaSceneAssetSession value,
        JsonSerializerOptions options)
        => throw new NotSupportedException("HonuaSceneAssetSession is an opaque host resource and cannot be serialized.");
}

internal sealed record SceneAccessEnvelopeRequest(
    string SceneId,
    HonuaSceneAccessSessionAffordance Affordance,
    Uri EndpointUrl,
    DateTimeOffset UtcNow,
    HonuaSceneAssetSessionOptions Options);

internal sealed record SceneCredentialTransportDescriptor(
    HonuaSceneCredentialTransportKind Kind,
    string Name,
    string ValueTemplate,
    bool Preferred);

internal sealed record SceneAccessEnvelopeState(
    string SceneId,
    string Token,
    string ContractVersion,
    DateTimeOffset ExpiresAt,
    DateTimeOffset RefreshAfter,
    IReadOnlyList<string> AllowedMethods,
    IReadOnlyList<HonuaSceneAssetScope> AssetScopes,
    SceneCredentialTransportDescriptor SelectedTransport,
    IReadOnlyList<string> AllTransportHeaderNames,
    IReadOnlyList<string> AllTransportQueryNames,
    int Generation = 0)
{
    public bool MatchesScope(Uri canonicalUri)
        => AssetScopes.Any(scope => scope.MatchesCanonical(canonicalUri));

    public bool IsMethodAllowed(string method)
        => AllowedMethods.Any(allowed => string.Equals(allowed, method, StringComparison.OrdinalIgnoreCase));

    public override string ToString()
        => $"SceneAccessEnvelopeState {{ SceneId = {SceneId}, Token = [redacted], ExpiresAt = {ExpiresAt:O}, ContractVersion = {ContractVersion} }}";
}
