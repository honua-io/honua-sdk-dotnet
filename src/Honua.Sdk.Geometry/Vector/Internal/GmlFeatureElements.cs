// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Xml.Linq;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class GmlFeatureElements
{
    private static readonly XNamespace Xml = "http://www.w3.org/XML/1998/namespace";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";

    public static IEnumerable<XElement> Find(XElement root)
    {
        if (GmlGeometryElements.IsGeometry(root))
        {
            return [root];
        }

        if (IsMember(root))
        {
            return FindInMember(root);
        }

        if (IsCollection(root))
        {
            return FindInCollection(root);
        }

        if (ReadId(root) is not null)
        {
            return [root];
        }

        var wrapped = OutermostContainers(root).ToList();
        return wrapped.Count > 0
            ? wrapped.SelectMany(Find)
            : throw new FormatException($"GML root element '{root.Name.LocalName}' is not a feature, a geometry or a feature collection.");
    }

    public static string? ReadId(XElement feature)
        => (feature.Attribute(GmlNamespaces.Gml32 + "id") ??
            feature.Attribute(GmlNamespaces.Gml + "id") ??
            feature.Attribute("id") ??
            feature.Attribute(Xml + "id") ??
            feature.Attribute("fid"))?.Value;

    public static XElement? FindGeometry(XElement feature)
        => feature.Elements()
            .Where(IsApplicationProperty)
            .SelectMany(property => property.DescendantsAndSelf())
            .FirstOrDefault(GmlGeometryElements.IsGeometry);

    public static Dictionary<string, JsonElement> ReadAttributes(XElement feature, XElement? geometryElement)
    {
        var properties = feature.Elements()
            .Where(property => IsApplicationProperty(property) && !HoldsGmlObject(property, geometryElement))
            .ToList();
        var attributes = XmlPropertyValues.ReadAll(properties);
        foreach (var standard in feature.Elements().Where(IsStandardText))
        {
            attributes.TryAdd(standard.Name.LocalName, XmlPropertyValues.Read(standard));
        }

        return attributes;
    }

    private static bool IsApplicationProperty(XElement element)
        => GmlGeometryElements.IsGeometry(element) || !IsFramework(element);

    private static bool HoldsGmlObject(XElement property, XElement? geometryElement)
        => (geometryElement is not null && property.DescendantsAndSelf().Contains(geometryElement)) ||
           property.DescendantsAndSelf().Any(GmlNamespaces.IsGml);

    private static bool IsStandardText(XElement element)
        => GmlNamespaces.IsGml(element) && !element.HasElements && element.Name.LocalName is "name" or "description";

    private static IEnumerable<XElement> FindInCollection(XElement collection)
        => collection.Elements().SelectMany(child =>
            IsMember(child) ? FindInMember(child)
            : IsCollection(child) ? FindInCollection(child)
            : IsCollectionMetadata(child) ? []
            : throw new FormatException(
                $"GML collection '{collection.Name.LocalName}' holds the unknown member '{child.Name.LocalName}'."));

    private static IEnumerable<XElement> FindInMember(XElement member)
    {
        if (member.Attribute(XLink + "href") is { } reference && !member.HasElements)
        {
            throw new FormatException(
                $"GML member '{member.Name.LocalName}' refers to '{reference.Value}' instead of holding the feature.");
        }

        return member.Elements()
            .Where(child => child.Name.LocalName != "boundedBy")
            .SelectMany(child => IsCollection(child) ? FindInCollection(child) : [child]);
    }

    private static bool IsCollection(XElement element)
        => element.Name.LocalName.EndsWith("FeatureCollection", StringComparison.Ordinal) ||
           (GmlNamespaces.IsWfs(element) && element.Name.LocalName == "Tuple") ||
           (ReadId(element) is null && element.Elements().Any(IsMember)) ||
           element.Elements().Any(child => IsMember(child) && IsFramework(child));

    private static IEnumerable<XElement> OutermostContainers(XElement element)
        => element.Elements().SelectMany(child =>
            IsMember(child) || IsCollection(child) || GmlGeometryElements.IsGeometry(child)
                ? [child]
                : OutermostContainers(child));

    private static bool IsMember(XElement element)
        => element.Name.LocalName is "member" or "featureMember" or "featureMembers";

    private static bool IsCollectionMetadata(XElement element)
        => (IsFramework(element) && !GmlGeometryElements.IsGeometry(element)) || element.Name.Namespace == Atom;

    private static bool IsFramework(XElement element)
        => GmlNamespaces.IsWfs(element) || GmlNamespaces.IsGml(element) || element.Name.LocalName == "boundedBy";
}
