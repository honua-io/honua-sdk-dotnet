// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using ProjNet.CoordinateSystems;

namespace Honua.Sdk.Geometry;

// Systems that are fully described by their EPSG code, for codes that the ProjNET catalog does not hold.
internal static class KnownCoordinateSystems
{
    private static readonly CoordinateSystemFactory Factory = new();
    private static readonly GeographicCoordinateSystem Etrs89 = CreateGeographic("ETRS89", 4258);
    private static readonly GeographicCoordinateSystem Nad83 = CreateGeographic("NAD83", 4269);

    public static CoordinateSystem? Find(int code) => code switch
    {
        4326 => GeographicCoordinateSystem.WGS84,
        4258 => Etrs89,
        4269 => Nad83,
        3857 => ProjectedCoordinateSystem.WebMercator,
        >= 32601 and <= 32660 => ProjectedCoordinateSystem.WGS84_UTM(code - 32600, true),
        >= 32701 and <= 32760 => ProjectedCoordinateSystem.WGS84_UTM(code - 32700, false),
        >= 25828 and <= 25838 => CreateNorthernUtm(Etrs89, code - 25800, code),
        >= 26901 and <= 26923 => CreateNorthernUtm(Nad83, code - 26900, code),
        _ => null,
    };

    // Both datums use the GRS 1980 ellipsoid and are treated as equal to WGS 84, which is accurate to about a metre.
    private static GeographicCoordinateSystem CreateGeographic(string name, int code)
    {
        var datum = Factory.CreateHorizontalDatum(name, DatumType.HD_Geocentric, Ellipsoid.GRS80, new Wgs84ConversionInfo());
        var system = Factory.CreateGeographicCoordinateSystem(
            name,
            AngularUnit.Degrees,
            datum,
            PrimeMeridian.Greenwich,
            new AxisInfo("Lon", AxisOrientationEnum.East),
            new AxisInfo("Lat", AxisOrientationEnum.North));
        system.Authority = "EPSG";
        system.AuthorityCode = code;
        return system;
    }

    private static ProjectedCoordinateSystem CreateNorthernUtm(GeographicCoordinateSystem geographic, int zone, int code)
    {
        var wgs84Zone = ProjectedCoordinateSystem.WGS84_UTM(zone, true);
        var system = Factory.CreateProjectedCoordinateSystem(
            $"{geographic.Name} / UTM zone {zone}N",
            geographic,
            wgs84Zone.Projection,
            wgs84Zone.LinearUnit,
            wgs84Zone.GetAxis(0),
            wgs84Zone.GetAxis(1));
        system.Authority = "EPSG";
        system.AuthorityCode = code;
        return system;
    }
}
