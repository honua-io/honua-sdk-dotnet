// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Honua.Sdk.Geometry.Vector.Internal;

// Feature properties in XML as JSON values: text, nil, nested elements and repeated elements.
internal static partial class XmlPropertyValues
{
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    public static Dictionary<string, JsonElement> ReadAll(IEnumerable<XElement> properties)
        => properties
            .GroupBy(ReadName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => ToJsonElement(ToNode(group)), StringComparer.Ordinal);

    public static JsonElement Read(XElement property) => ToJsonElement(ToNode(property));

    // OGC API Features responses name generic properties in an attribute: <property name="zip">.
    private static string ReadName(XElement property)
        => property.Name.LocalName == "property" && property.Attribute("name")?.Value is { Length: > 0 } name
            ? name
            : property.Name.LocalName;

    private static JsonNode? ToNode(IEnumerable<XElement> sameName)
    {
        var values = sameName.Select(ToNode).ToArray();
        return values.Length == 1 ? values[0] : new JsonArray(values);
    }

    private static JsonNode? ToNode(XElement property)
    {
        if (property.Attribute(Xsi + "nil")?.Value.Trim() is "true" or "1")
        {
            return null;
        }

        return property.HasElements
            ? new JsonObject(property.Elements()
                .GroupBy(ReadName, StringComparer.Ordinal)
                .Select(group => KeyValuePair.Create(group.Key, ToNode(group))))
            : ToTextNode(property.Value);
    }

    // Codes such as 01234 are not JSON numbers and stay text.
    private static JsonNode? ToTextNode(string text)
    {
        if (bool.TryParse(text, out var boolean))
        {
            return JsonValue.Create(boolean);
        }

        return JsonNumberPattern().IsMatch(text) ? JsonNode.Parse(text) : JsonValue.Create(text);
    }

    private static JsonElement ToJsonElement(JsonNode? node)
    {
        using var document = JsonDocument.Parse(node?.ToJsonString() ?? "null");
        return document.RootElement.Clone();
    }

    [GeneratedRegex(@"\A-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex JsonNumberPattern();
}
