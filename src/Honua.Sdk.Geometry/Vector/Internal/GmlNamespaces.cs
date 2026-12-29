// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Xml.Linq;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class GmlNamespaces
{
    public static readonly XNamespace Gml32 = "http://www.opengis.net/gml/3.2";
    public static readonly XNamespace Gml = "http://www.opengis.net/gml";

    private static readonly XNamespace Wfs20 = "http://www.opengis.net/wfs/2.0";
    private static readonly XNamespace Wfs11 = "http://www.opengis.net/wfs";

    public static bool IsGml(XElement element) => element.Name.Namespace == Gml32 || element.Name.Namespace == Gml;

    public static bool IsWfs(XElement element) => element.Name.Namespace == Wfs20 || element.Name.Namespace == Wfs11;
}
