// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.Portal.Models;

/// <summary>Authentication metadata block returned inside <see cref="PortalInfo"/>.</summary>
public sealed class PortalAuthInfo
{
    /// <summary>Whether the Portal facade uses token-based security.</summary>
    [JsonPropertyName("isTokenBasedSecurity")]
    public bool IsTokenBasedSecurity { get; init; }

    /// <summary>Absolute URL of the <c>/sharing/rest/generateToken</c> endpoint.</summary>
    [JsonPropertyName("tokenServicesUrl")]
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Mirrors the /sharing/rest JSON wire contract, which carries URLs verbatim as strings.")]
    public string? TokenServicesUrl { get; init; }

    /// <summary>Unmodeled JSON properties preserved from the server response.</summary>
    [JsonExtensionData]
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "System.Text.Json source generation requires a setter for JsonExtensionData.")]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}

/// <summary>Discovery response returned by <c>GET /sharing/rest/info</c>.</summary>
public sealed class PortalInfo
{
    /// <summary>Public root URL of the owning Honua server, including any deployment path prefix.</summary>
    [JsonPropertyName("owningSystemUrl")]
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Mirrors the /sharing/rest JSON wire contract, which carries URLs verbatim as strings.")]
    public string? OwningSystemUrl { get; init; }

    /// <summary>Authentication metadata describing token-based security and token issuance.</summary>
    [JsonPropertyName("authInfo")]
    public PortalAuthInfo? AuthInfo { get; init; }

    /// <summary>Unmodeled JSON properties preserved from the server response.</summary>
    [JsonExtensionData]
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "System.Text.Json source generation requires a setter for JsonExtensionData.")]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}

/// <summary>Authenticated user block returned by <c>GET /sharing/rest/portals/self</c>.</summary>
public sealed class PortalUser
{
    /// <summary>Username of the authenticated principal.</summary>
    [JsonPropertyName("username")]
    public string Username { get; init; } = string.Empty;

    /// <summary>Display name of the authenticated principal.</summary>
    [JsonPropertyName("fullName")]
    public string? FullName { get; init; }

    /// <summary>Coarse role name reported by the Portal facade.</summary>
    [JsonPropertyName("role")]
    public string? Role { get; init; }

    /// <summary>Unmodeled JSON properties preserved from the server response.</summary>
    [JsonExtensionData]
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "System.Text.Json source generation requires a setter for JsonExtensionData.")]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}

/// <summary>Canonical URL entry for a Portal helper service.</summary>
public sealed class PortalHelperService
{
    /// <summary>Absolute URL of the helper service endpoint.</summary>
    [JsonPropertyName("url")]
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Mirrors the /sharing/rest JSON wire contract, which carries URLs verbatim as strings.")]
    public string? Url { get; init; }
}

/// <summary>Routing helper service URLs advertised by <c>GET /sharing/rest/portals/self</c>.</summary>
public sealed class PortalHelperServices
{
    /// <summary>Route solver helper service, when enabled.</summary>
    [JsonPropertyName("route")]
    public PortalHelperService? Route { get; init; }

    /// <summary>Service area solver helper service, when enabled.</summary>
    [JsonPropertyName("serviceArea")]
    public PortalHelperService? ServiceArea { get; init; }

    /// <summary>Closest facility solver helper service, when enabled.</summary>
    [JsonPropertyName("closestFacility")]
    public PortalHelperService? ClosestFacility { get; init; }

    /// <summary>Origin-destination cost matrix helper service, when enabled.</summary>
    [JsonPropertyName("odCostMatrix")]
    public PortalHelperService? OdCostMatrix { get; init; }

    /// <summary>Unmodeled JSON properties preserved from the server response.</summary>
    [JsonExtensionData]
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "System.Text.Json source generation requires a setter for JsonExtensionData.")]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}

/// <summary>Portal identity and caller description returned by <c>GET /sharing/rest/portals/self</c>.</summary>
public sealed class PortalSelf
{
    /// <summary>Stable portal identifier.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    /// <summary>Whether the endpoint identifies itself as a Portal facade.</summary>
    [JsonPropertyName("isPortal")]
    public bool IsPortal { get; init; }

    /// <summary>Portal display name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Portal short name.</summary>
    [JsonPropertyName("portalName")]
    public string? PortalName { get; init; }

    /// <summary>Authenticated user block, or <see langword="null"/> for anonymous callers.</summary>
    [JsonPropertyName("user")]
    public PortalUser? User { get; init; }

    /// <summary>Optional helper services advertised by the portal.</summary>
    [JsonPropertyName("helperServices")]
    public PortalHelperServices? HelperServices { get; init; }

    /// <summary>Unmodeled JSON properties preserved from the server response.</summary>
    [JsonExtensionData]
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "System.Text.Json source generation requires a setter for JsonExtensionData.")]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
