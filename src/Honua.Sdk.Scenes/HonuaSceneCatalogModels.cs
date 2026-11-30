// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Scenes;

namespace Honua.Sdk.Scenes;

/// <summary>Filters for canonical scene catalog listing (<c>GET /api/scenes</c>).</summary>
public sealed record HonuaSceneCatalogListRequest
{
    /// <summary>Optional capability filters requested from the server.</summary>
    public IReadOnlyList<string>? Capabilities { get; init; }

    /// <summary>Optional serving-format filter.</summary>
    public string? ServingFormat { get; init; }

    /// <summary>Optional semantic content-kind filter.</summary>
    public string? ContentKind { get; init; }

    /// <summary>Optional flag requesting inactive scenes when authorized.</summary>
    public bool? IncludeDisabled { get; init; }

    /// <summary>Additional raw query parameters for server-specific extensions.</summary>
    public IReadOnlyDictionary<string, string?>? AdditionalParameters { get; init; }
}

/// <summary>Options for canonical scene endpoint resolution (<c>GET /api/scenes/{sceneId}/resolve</c>).</summary>
public sealed record HonuaSceneCatalogResolveRequest
{
    /// <summary>Optional capabilities the resolved scene must advertise.</summary>
    public IReadOnlyList<string>? RequiredCapabilities { get; init; }

    /// <summary>Additional raw query parameters for server-specific extensions.</summary>
    public IReadOnlyDictionary<string, string?>? AdditionalParameters { get; init; }
}

/// <summary>Shared credential-free discovery properties for Honua scene catalog summaries and metadata.</summary>
public abstract class HonuaSceneCatalogItem
{
    /// <summary>Stable scene identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Human-readable scene display name.</summary>
    public required string Name { get; init; }

    /// <summary>Optional scene description.</summary>
    public string? Description { get; init; }

    /// <summary>Canonical persisted serving format modeled independently of content kind.</summary>
    public string? ServingFormat { get; init; }

    /// <summary>Canonical semantic content kind (including exact <c>unclassified</c>).</summary>
    public string? ContentKind { get; init; }

    /// <summary>Spatial bounds advertised for the scene.</summary>
    public HonuaSceneBounds? Bounds { get; init; }

    /// <summary>Capabilities advertised for the scene.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();

    /// <summary>Attribution lines for rendered scene content.</summary>
    public IReadOnlyList<string> Attribution { get; init; } = Array.Empty<string>();

    /// <summary>Authentication requirements advertised for the scene.</summary>
    public HonuaSceneAuthRequirements Auth { get; init; } = HonuaSceneAuthRequirements.None;

    /// <summary>Server update timestamp when included in discovery metadata.</summary>
    public DateTimeOffset? UpdatedAt { get; init; }
}

/// <summary>Canonical, credential-free scene summary returned by <c>GET /api/scenes</c>.</summary>
public sealed class HonuaSceneCatalogSummary : HonuaSceneCatalogItem
{
}

/// <summary>Canonical, credential-free scene metadata returned by <c>GET /api/scenes/{sceneId}</c>.</summary>
public sealed class HonuaSceneCatalogMetadata : HonuaSceneCatalogItem
{
    /// <summary>Suggested initial camera center advertised by the server.</summary>
    public HonuaSceneCoordinate? Center { get; init; }

    /// <summary>Stable links advertised for the scene.</summary>
    public IReadOnlyList<HonuaSceneLink> Links { get; init; } = Array.Empty<HonuaSceneLink>();

    /// <summary>Finds the first advertised link matching the specified relation type.</summary>
    public HonuaSceneLink? FindLink(string rel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rel);
        return Links.FirstOrDefault(link => string.Equals(link.Rel, rel, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Credential-free HTTP affordance for acquiring a protected scene runtime access session.</summary>
public sealed class HonuaSceneAccessSessionAffordance
{
    /// <summary>Credential-free acquisition URL returned by scene resolution.</summary>
    public required Uri Href { get; init; }

    /// <summary>Explicit HTTP method required for acquisition (canonically <c>POST</c>).</summary>
    public required string Method { get; init; }
}

/// <summary>Canonical, credential-free runtime endpoint returned by scene resolution.</summary>
public sealed class HonuaSceneResolvedEndpoint
{
    /// <summary>Endpoint kind advertised by the server.</summary>
    public required string Kind { get; init; }

    /// <summary>Canonical endpoint format used for runtime provider selection.</summary>
    public required string EndpointFormat { get; init; }

    /// <summary>Credential-free root asset URL returned by the server.</summary>
    public required Uri Url { get; init; }

    /// <summary>Media type returned by the endpoint, when known.</summary>
    public string? MediaType { get; init; }

    /// <summary>Compatibility format identifier echoed by the server, when present.</summary>
    public string? Format { get; init; }

    /// <summary>Indicates whether fetching assets from this endpoint requires a protected runtime session.</summary>
    public bool RequiresAuthentication { get; init; }

    /// <summary>Credential-free access-session acquisition affordance for protected endpoints.</summary>
    public HonuaSceneAccessSessionAffordance? AccessSession { get; init; }
}

/// <summary>Canonical, credential-free runtime resolution returned by <c>GET /api/scenes/{sceneId}/resolve</c>.</summary>
public sealed class HonuaSceneCatalogResolution
{
    /// <summary>Stable scene identifier.</summary>
    public required string SceneId { get; init; }

    /// <summary>Canonical persisted serving format modeled independently of content kind.</summary>
    public string? ServingFormat { get; init; }

    /// <summary>Canonical semantic content kind (including exact <c>unclassified</c>).</summary>
    public string? ContentKind { get; init; }

    /// <summary>Server-authorized runtime endpoints; sole runtime selection authority.</summary>
    public IReadOnlyList<HonuaSceneResolvedEndpoint> Endpoints { get; init; } = Array.Empty<HonuaSceneResolvedEndpoint>();

    /// <summary>Capabilities advertised for this scene resolution.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();

    /// <summary>Authentication requirements advertised for this scene resolution.</summary>
    public HonuaSceneAuthRequirements Auth { get; init; } = HonuaSceneAuthRequirements.None;

    /// <summary>Selects the highest-priority resolved endpoint matching any supported endpoint format.</summary>
    public HonuaSceneResolvedEndpoint? SelectEndpoint(params string[] supportedEndpointFormats)
    {
        ArgumentNullException.ThrowIfNull(supportedEndpointFormats);
        return SelectEndpoint((IReadOnlyList<string>)supportedEndpointFormats);
    }

    /// <summary>Selects the highest-priority resolved endpoint matching any supported endpoint format.</summary>
    public HonuaSceneResolvedEndpoint? SelectEndpoint(IReadOnlyList<string> supportedEndpointFormats)
    {
        ArgumentNullException.ThrowIfNull(supportedEndpointFormats);

        foreach (var format in supportedEndpointFormats)
        {
            var match = FindEndpointByFormat(format);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private HonuaSceneResolvedEndpoint? FindEndpointByFormat(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return null;
        }

        foreach (var endpoint in Endpoints)
        {
            if (string.Equals(endpoint.EndpointFormat, format, StringComparison.OrdinalIgnoreCase))
            {
                return endpoint;
            }
        }

        return null;
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(JsonStringEnumConverter<HonuaSceneAssetSessionStatus>), typeof(JsonStringEnumConverter<HonuaSceneCredentialTransportKind>)])]
[JsonSerializable(typeof(HonuaSceneCatalogSummary))]
[JsonSerializable(typeof(IReadOnlyList<HonuaSceneCatalogSummary>))]
[JsonSerializable(typeof(HonuaSceneCatalogMetadata))]
[JsonSerializable(typeof(HonuaSceneCatalogResolution))]
[JsonSerializable(typeof(HonuaSceneResolvedEndpoint))]
[JsonSerializable(typeof(HonuaSceneAccessSessionAffordance))]
[JsonSerializable(typeof(HonuaSceneAssetScope))]
[JsonSerializable(typeof(HonuaSceneAssetSessionSnapshot))]
internal sealed partial class HonuaSceneCatalogJsonContext : JsonSerializerContext
{
}
