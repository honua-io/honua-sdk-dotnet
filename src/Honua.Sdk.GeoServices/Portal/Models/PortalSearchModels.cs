// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.GeoServices.Portal.Models;

/// <summary>Query and paging parameters for <c>GET /sharing/rest/search</c>.</summary>
public sealed record PortalSearchRequest
{
    /// <summary>Optional search query expression (for example <c>type:"Feature Service"</c>).</summary>
    public string? Query { get; init; }

    /// <summary>1-based index of the first result to request; defaults to 1.</summary>
    public int Start { get; init; } = 1;

    /// <summary>Maximum number of results to request per page; defaults to 25.</summary>
    public int Num { get; init; } = 25;

    /// <summary>Optional sort field name (<c>title</c>, <c>created</c>, <c>modified</c>, or <c>owner</c>).</summary>
    public string? SortField { get; init; }

    /// <summary>Optional sort direction (<c>asc</c> or <c>desc</c>).</summary>
    public string? SortOrder { get; init; }

    /// <summary>Optional per-request Portal token overriding the token currently held by the client.</summary>
    public string? Token { get; init; }

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("PortalSearchRequest { ");
        (this with { Token = HonuaAuthenticationSupport.RedactSecret(Token) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}

/// <summary>Sharing entry returned by <c>/sharing/rest/search</c> or <c>/sharing/rest/content/items/{id}</c>.</summary>
public sealed class PortalSharingItem
{
    /// <summary>Stable identifier for this sharing entry.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Owner username.</summary>
    [JsonPropertyName("owner")]
    public string Owner { get; init; } = string.Empty;

    /// <summary>Creation timestamp in Unix milliseconds.</summary>
    [JsonPropertyName("created")]
    public long Created { get; init; }

    /// <summary>Last-modified timestamp in Unix milliseconds.</summary>
    [JsonPropertyName("modified")]
    public long Modified { get; init; }

    /// <summary>Service type string such as <c>Feature Service</c>, <c>Map Service</c>, or <c>Image Service</c>.</summary>
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    /// <summary>Type keywords describing advertised capabilities.</summary>
    [JsonPropertyName("typeKeywords")]
    public IReadOnlyList<string> TypeKeywords { get; init; } = Array.Empty<string>();

    /// <summary>Human-readable title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Short summary snippet.</summary>
    [JsonPropertyName("snippet")]
    public string? Snippet { get; init; }

    /// <summary>Long-form description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Discovery tags.</summary>
    [JsonPropertyName("tags")]
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    /// <summary>Target service URL such as <c>.../rest/services/{name}/FeatureServer</c>.</summary>
    [JsonPropertyName("url")]
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Mirrors the /sharing/rest JSON wire contract, which carries URLs verbatim as strings.")]
    public string? Url { get; init; }

    /// <summary>Projected RBAC access level (<c>public</c>, <c>org</c>, or <c>private</c>).</summary>
    [JsonPropertyName("access")]
    public string Access { get; init; } = string.Empty;

    /// <summary>Bounding extent as <c>[[xmin, ymin], [xmax, ymax]]</c>, or empty when unavailable.</summary>
    [JsonPropertyName("extent")]
    public IReadOnlyList<IReadOnlyList<double>> Extent { get; init; } = Array.Empty<IReadOnlyList<double>>();

    /// <summary>Spatial reference WKID or WKT reported for the extent.</summary>
    [JsonPropertyName("spatialReference")]
    [JsonConverter(typeof(PortalSpatialReferenceConverter))]
    public string? SpatialReference { get; init; }

    /// <summary>Culture or language tag.</summary>
    [JsonPropertyName("culture")]
    public string? Culture { get; init; }

    /// <summary>Reported comment count.</summary>
    [JsonPropertyName("numComments")]
    public int NumComments { get; init; }

    /// <summary>Reported view count.</summary>
    [JsonPropertyName("numViews")]
    public int NumViews { get; init; }

    /// <summary>Optional group category assignments.</summary>
    [JsonPropertyName("groupCategories")]
    public IReadOnlyList<string>? GroupCategories { get; init; }

    /// <summary>Unmodeled JSON properties preserved from the server response.</summary>
    [JsonExtensionData]
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "System.Text.Json source generation requires a setter for JsonExtensionData.")]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}

/// <summary>Paged search response returned by <c>GET /sharing/rest/search</c>.</summary>
public sealed class PortalSearchResponse
{
    /// <summary>Search query echoed by the server.</summary>
    [JsonPropertyName("query")]
    public string Query { get; init; } = string.Empty;

    /// <summary>Total number of matching entries visible to the caller.</summary>
    [JsonPropertyName("total")]
    public int Total { get; init; }

    /// <summary>1-based index of the first returned result, or 0 when empty.</summary>
    [JsonPropertyName("start")]
    public int Start { get; init; }

    /// <summary>Number of results returned in this page.</summary>
    [JsonPropertyName("num")]
    public int Num { get; init; }

    /// <summary>1-based index of the next page, or <c>-1</c> when this is the final page.</summary>
    [JsonPropertyName("nextStart")]
    public int NextStart { get; init; } = -1;

    /// <summary>Entries returned in this page.</summary>
    [JsonPropertyName("results")]
    public IReadOnlyList<PortalSharingItem> Results { get; init; } = Array.Empty<PortalSharingItem>();

    /// <summary>Whether the server advertised a subsequent page (<see cref="NextStart"/> greater than zero).</summary>
    [JsonIgnore]
    public bool HasMore => NextStart > 0;

    /// <summary>Unmodeled JSON properties preserved from the server response.</summary>
    [JsonExtensionData]
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "System.Text.Json source generation requires a setter for JsonExtensionData.")]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}

internal sealed class PortalSpatialReferenceConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Null => null,
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => reader.TryGetInt64(out var wkid)
                ? wkid.ToString(CultureInfo.InvariantCulture)
                : reader.GetDouble().ToString(CultureInfo.InvariantCulture),
            JsonTokenType.StartObject => ReadObjectSpatialReference(ref reader),
            _ => throw new JsonException($"Unexpected token '{reader.TokenType}' for spatialReference."),
        };
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value);
        }
    }

    private static string ReadObjectSpatialReference(ref Utf8JsonReader reader)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        if (doc.RootElement.TryGetProperty("latestWkid", out var latestWkid) && latestWkid.ValueKind == JsonValueKind.Number)
        {
            return latestWkid.GetRawText();
        }

        if (doc.RootElement.TryGetProperty("wkid", out var wkidProp) && wkidProp.ValueKind == JsonValueKind.Number)
        {
            return wkidProp.GetRawText();
        }

        if (doc.RootElement.TryGetProperty("wkt", out var wktProp) && wktProp.ValueKind == JsonValueKind.String)
        {
            return wktProp.GetString()!;
        }

        return doc.RootElement.GetRawText();
    }
}
