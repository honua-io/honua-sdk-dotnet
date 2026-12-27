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
    private const int MaxNestingDepth = 64;

    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    private enum ValueKind
    {
        Text,
        Number,
        Boolean,
    }

    public static Dictionary<string, JsonElement> ReadAll(IEnumerable<XElement> properties, IReadOnlySet<string> textNames)
        => properties
            .GroupBy(ReadName, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => ToJsonElement(ToNode(group, group.Key, textNames)),
                StringComparer.Ordinal);

    // XML does not state a type, so a property that holds "12A" in one record and "123" in another is text in both.
    public static IReadOnlySet<string> FindTextNames(IEnumerable<XElement> propertiesOfEveryRecord)
        => propertiesOfEveryRecord
            .SelectMany(static property => ReadKinds(property, ReadName(property)))
            .Distinct()
            .GroupBy(static column => column.Name, StringComparer.Ordinal)
            .Where(static kinds => kinds.Count() > 1)
            .Select(static kinds => kinds.Key)
            .ToHashSet(StringComparer.Ordinal);

    // OGC API Features responses name generic properties in an attribute: <property name="zip">.
    private static string ReadName(XElement property)
        => property.Name.LocalName == "property" && property.Attribute("name")?.Value is { Length: > 0 } name
            ? name
            : property.Name.LocalName;

    // A nested property is named by its path, such as address/unit.
    private static IEnumerable<(string Name, ValueKind Kind)> ReadKinds(XElement property, string name, int depth = 0)
    {
        if (depth >= MaxNestingDepth)
        {
            throw new InvalidDataException($"XML property nesting exceeds maximum depth of {MaxNestingDepth}.");
        }

        return property.HasElements
            ? property.Elements().SelectMany(child => ReadKinds(child, $"{name}/{ReadName(child)}", depth + 1))
            : string.IsNullOrWhiteSpace(property.Value) ? []
            : [(name, KindOf(property.Value))];
    }

    private static JsonNode? ToNode(IEnumerable<XElement> sameName, string name, IReadOnlySet<string> textNames, int depth = 0)
    {
        var values = sameName.Select(property => ToNode(property, name, textNames, depth)).ToArray();
        return values.Length == 1 ? values[0] : new JsonArray(values);
    }

    private static JsonNode? ToNode(XElement property, string name, IReadOnlySet<string> textNames, int depth)
    {
        if (depth >= MaxNestingDepth)
        {
            throw new InvalidDataException($"XML property nesting exceeds maximum depth of {MaxNestingDepth}.");
        }

        if (property.Attribute(Xsi + "nil")?.Value.Trim() is "true" or "1")
        {
            return null;
        }

        return property.HasElements
            ? new JsonObject(property.Elements()
                .GroupBy(ReadName, StringComparer.Ordinal)
                .Select(group => KeyValuePair.Create(group.Key, ToNode(group, $"{name}/{group.Key}", textNames, depth + 1))))
            : textNames.Contains(name) ? ToText(property.Value)
            : ToTypedValue(property.Value);
    }

    private static JsonValue? ToText(string text) => JsonValue.Create(text);

    private static JsonNode? ToTypedValue(string text) => KindOf(text) switch
    {
        ValueKind.Boolean => JsonValue.Create(bool.Parse(text)),
        ValueKind.Number => JsonNode.Parse(text),
        _ => ToText(text),
    };

    // Codes such as 01234 are not JSON numbers and stay text.
    private static ValueKind KindOf(string text)
        => bool.TryParse(text, out _) ? ValueKind.Boolean
            : JsonNumberPattern().IsMatch(text) ? ValueKind.Number
            : ValueKind.Text;

    private static JsonElement ToJsonElement(JsonNode? node)
    {
        using var document = JsonDocument.Parse(node?.ToJsonString() ?? "null");
        return document.RootElement.Clone();
    }

    [GeneratedRegex(@"\A-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex JsonNumberPattern();
}
