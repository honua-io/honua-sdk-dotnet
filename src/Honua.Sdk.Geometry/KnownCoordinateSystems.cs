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
    private static readonly GeographicCoordinateSystem Nzgd2000 = CreateGeographic("NZGD2000", 4167);
    private static readonly GeographicCoordinateSystem Gda94 = CreateGeographic("GDA94", 4283);
    private static readonly GeographicCoordinateSystem Cgcs2000 = CreateGeographic("CGCS2000", 4490);
    private static readonly GeographicCoordinateSystem Jgd2000 = CreateGeographic("JGD2000", 4612);
    private static readonly GeographicCoordinateSystem Sirgas2000 = CreateGeographic("SIRGAS 2000", 4674);
    private static readonly GeographicCoordinateSystem Jgd2011 = CreateGeographic("JGD2011", 6668);
    private static readonly GeographicCoordinateSystem Gda2020 = CreateGeographic("GDA2020", 7844);

    public static CoordinateSystem? Find(int code) => code switch
    {
        4326 => GeographicCoordinateSystem.WGS84,
        4258 => Etrs89,
        4269 => Nad83,
        4167 => Nzgd2000,
        4283 => Gda94,
        4490 => Cgcs2000,
        4612 => Jgd2000,
        4674 => Sirgas2000,
        6668 => Jgd2011,
        7844 => Gda2020,
        3857 => ProjectedCoordinateSystem.WebMercator,
        >= 32601 and <= 32660 => ProjectedCoordinateSystem.WGS84_UTM(code - 32600, true),
        >= 32701 and <= 32760 => ProjectedCoordinateSystem.WGS84_UTM(code - 32700, false),
        >= 25828 and <= 25838 => CreateUtm(Etrs89, code - 25800, north: true, code),
        >= 26901 and <= 26923 => CreateUtm(Nad83, code - 26900, north: true, code),
        >= 28348 and <= 28356 => CreateUtm(Gda94, code - 28300, north: false, code),
        >= 7848 and <= 7856 => CreateUtm(Gda2020, code - 7800, north: false, code),
        >= 31978 and <= 31985 => CreateUtm(Sirgas2000, code - 31960, north: false, code),
        _ => null,
    };

    // These datums use the GRS 1980 ellipsoid and are treated as equal to WGS 84, which is accurate to about a metre.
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

    private static ProjectedCoordinateSystem CreateUtm(GeographicCoordinateSystem geographic, int zone, bool north, int code)
    {
        var wgs84Zone = ProjectedCoordinateSystem.WGS84_UTM(zone, north);
        var hemisphere = north ? "N" : "S";
        var system = Factory.CreateProjectedCoordinateSystem(
            $"{geographic.Name} / UTM zone {zone}{hemisphere}",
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
