---
type: guide
title: "Analyse geometry locally"
description: "Honua.Sdk.Geometry runs in-process, so these operations need no server round trip. What it computes and where its limits are."
resource: "honua://capability/serve.geoservices-geometry-service"
tags: [geometry, local, analysis]
---
# Geometry analysis

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

`Honua.Sdk.Geometry` is the local, in-process geometry layer of the SDK.
It wraps NetTopologySuite (NTS) for planar predicates, measurements, and
constructive operations, and ProjNET for coordinate transforms. Reach for
this package when you need to compute distances, areas, buffers,
intersections, or containment without round-tripping to the server, or
when you need to convert between GeoJSON, WKT, WKB, and NTS
`Geometry` instances. Honua-specific code stays limited to adapters,
projection policy, and diagnostics: there is no custom geometry kernel.

## Types you'll touch

All types live in `Honua.Sdk.Geometry`. See the
[package README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/src/Honua.Sdk.Geometry/README.md) for install notes.

| Type | Role |
|---|---|
| `HonuaSpatialReference` | Immutable record naming an SR by WKID, authority/code, or WKT. Constants: `HonuaSpatialReference.Wgs84` (EPSG:4326) and `HonuaSpatialReference.WebMercator` (EPSG:3857). Factory: `FromWkid(int, int? latestWkid = null)`. |
| `HonuaCoordinateTransformer` | ProjNET-backed transformer. `Transform(Coordinate, source, target)` and `Transform(Geometry, source, target)`. Copies the geometry and updates `SRID` when the target has a WKID. |
| `HonuaPlanarGeometryAnalyzer` | Static planar predicates and measurements over NTS geometries. |
| `PlanarGeometryAnalysisOptions` | `SourceSpatialReference`, `AnalysisSpatialReference`, `CoordinateTransformer`, `AllowGeographicMeasurements`. |
| `NearestGeometryPointPair` | `FirstPoint`, `SecondPoint`, `Distance` returned by `FindNearestPoints`. |
| `NearestGeometryVertex` | `Vertex`, `CoordinateIndex`, `Distance` returned by `FindNearestVertex`. |
| `GeometryText` | Static WKT/WKB conversion: `ReadWkt`, `WriteWkt`, `ReadWkb`, `WriteWkb`. |
| `GeoJsonGeometryConverter` | Static GeoJSON conversion: `ReadGeometry(JsonElement)`, `ReadGeometry(string)`, `WriteGeometry`, `WriteGeometryString`. |
| `GeoServicesGeometryConverter` | GeoServices JSON geometry conversion (mirrors the GeoJSON converter). |
| `GrpcGeometryConverter` | Deprecated in `Honua.Sdk.Geometry` (scheduled for removal in 6.0.0); use `Honua.Sdk.Grpc.GrpcGeometryConverter` for NTS / gRPC `Geometry` conversion. |
| `GeographicBoundingBox` | Validated `(west, south, east, north)` envelope for catalog payloads. |

## CRS names and axis order

Every client reads CRS names through `HonuaSpatialReference.Parse`, which accepts
`4326`, `EPSG:4326`, `urn:ogc:def:crs:EPSG::4326`,
`http://www.opengis.net/def/crs/EPSG/0/4326`, `CRS84`, and WKT. A compound URN
or URI, such as `urn:ogc:def:crs,crs:EPSG::4326,crs:EPSG::5773`, is read as its
horizontal CRS and its vertical code. The second part must be a vertical CRS. Web Mercator aliases such as `102100` mean
EPSG:3857. A name it cannot read throws an exception that repeats the name, and no
request is sent.

The form of the name decides the axis order:

- A URN or `/def/crs/` URI follows the authority. For EPSG:4326 and most other
  geographic CRSs, latitude comes first. For some projected CRSs, such as
  EPSG:3006 and EPSG:3035, northing comes first.
- A short code, `CRS84`, or WKT puts longitude or easting first. WMS 1.3.0 is the exception:
  `EPSG:4326` there means latitude first, and `CRS:84` means longitude first.

In GML, positions are read by the nearest `srsName` around them. A geometry whose
parts name different CRSs or axis orders throws `FormatException`.

The extent of a feature set that crosses the antimeridian continues past 180 degrees, for example from 177 to 182.
`VectorPayloadQuery.Bounds` accepts such bounds when the file states a geographic CRS, and for GeoJSON.

GML does not state the type of a property. A property that holds text in one feature is text in every feature,
also when it is nested in another property.

The GML and FlatGeobuf readers return straight geometries. A curve becomes a line string, and a circular arc in it
becomes straight lines of at most two degrees of the circle. A surface becomes a polygon, or a multi polygon when it
has several patches. Solids, other kinds of curve segments and patches, and GML members that are only a reference
throw `NotSupportedException` with the name of the element.

Geometries that the SDK returns always hold longitude or easting in X and latitude or
northing in Y. Shared queries (`FeatureQueryRequest`) and raster windows also take
longitude or easting first, so EPSG:4326 is sent as CRS84 to OGC services. Raster
windows and WFS bounding boxes are sent in the order of the CRS. State the `Crs` of a WFS box: without
one, the server reads the numbers in the order of the layer's own CRS. An OGC API Features or
WFS query may ask for any other `OutputCrs` that puts latitude or northing first, and
returns longitude or easting first. The native `GetFeaturesRequest.SrsName` takes such a CRS only as a URN or URI,
because a GML response keeps its order. An OGC API Features bounding box and a WFS edit in
such a CRS throw `NotSupportedException`.

## Planar analysis

`HonuaPlanarGeometryAnalyzer` is the entry point for every planar
operation. Each method accepts an optional `PlanarGeometryAnalysisOptions`
that controls the source SR (when the geometry has no `SRID`), the
analysis SR to project into before computing, and the transformer to use.

Measurements (`MeasureDistance`, `MeasureLength`, `MeasureArea`, `Buffer`,
`Simplify`, `FindNearestPoints`, `FindNearestVertex`) require a planar
coordinate space. If the geometry is in a geographic CRS such as EPSG:4326,
EPSG:4269, or CRS84 (`HonuaSpatialReference.IsGeographic`) and neither
`AnalysisSpatialReference` nor `AllowGeographicMeasurements` is supplied,
the analyzer throws `InvalidOperationException`:
`"Planar distances on EPSG:4326 coordinates would be in degrees. Set AnalysisSpatialReference to a projected CRS in metres, such as the UTM zone of the data (for example EPSG:26904), or set AllowGeographicMeasurements to measure in degrees."`

Predicates (`Contains`, `Covers`, `Intersects`, `Overlaps`) and
non-measurement operations (`GetCentroid`, `GetEnvelope`,
`GetEnvelopeGeometry`, `Intersect`) do not require a planar SR, but two
geometries with conflicting known SRIDs and no `AnalysisSpatialReference`
will throw:
`"Geometry SRIDs differ ({first} and {second}); supply an analysis spatial reference."`

The SRID of a geometry always applies. `SourceSpatialReference` is only for
geometries without one. An operation on two geometries throws when one has an
SRID, the other has none and `SourceSpatialReference` is not set. Two geometries
without an SRID are taken to be in the same planar coordinates.

Constructive operations that receive an `AnalysisSpatialReference` return
geometries in that analysis coordinate space. Transform them back with
`HonuaCoordinateTransformer` when the caller needs source coordinates.

## Worked example: measure, contain, intersect

```csharp
using Honua.Sdk.Geometry;
using NetTopologySuite;
using NetTopologySuite.Geometries;

// Build a polygon in WGS84, then project to Web Mercator for measurement.
var wgs84Factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
var ring = wgs84Factory.CreatePolygon(new[]
{
    new Coordinate(-122.42, 37.77),
    new Coordinate(-122.41, 37.77),
    new Coordinate(-122.41, 37.78),
    new Coordinate(-122.42, 37.78),
    new Coordinate(-122.42, 37.77),
});

var options = new PlanarGeometryAnalysisOptions
{
    AnalysisSpatialReference = HonuaSpatialReference.WebMercator,
};

double areaSquareMeters = HonuaPlanarGeometryAnalyzer.MeasureArea(ring, options);
double perimeterMeters  = HonuaPlanarGeometryAnalyzer.MeasureLength(ring, options);

// Containment and intersection do not require an analysis SR by themselves,
// but supplying one keeps both operands in the same coordinate space.
var probe = wgs84Factory.CreatePoint(new Coordinate(-122.415, 37.775));
bool inside       = HonuaPlanarGeometryAnalyzer.Contains(ring, probe, options);
bool overlapsRing = HonuaPlanarGeometryAnalyzer.Intersects(ring, probe, options);

// Distance from a point outside the polygon to the boundary, in metres.
var elsewhere = wgs84Factory.CreatePoint(new Coordinate(-122.40, 37.79));
double distanceMeters = HonuaPlanarGeometryAnalyzer.MeasureDistance(ring, elsewhere, options);

Console.WriteLine($"area={areaSquareMeters:F1} m², perim={perimeterMeters:F1} m, " +
                  $"inside={inside}, intersects={overlapsRing}, dist={distanceMeters:F1} m");
```

## Worked example: convert GeoJSON, WKT, and WKB

```csharp
using Honua.Sdk.Geometry;
using NetTopologySuite;
using NetTopologySuite.Geometries;

// GeoJSON in, NTS Geometry out.
const string geoJson = """
    { "type": "Point", "coordinates": [-122.42, 37.77] }
    """;
Geometry point = GeoJsonGeometryConverter.ReadGeometry(geoJson);

// NTS Geometry to WKT and back.
string wkt = GeometryText.WriteWkt(point);          // "POINT (-122.42 37.77)"
Geometry roundTripped = GeometryText.ReadWkt(wkt);

// NTS Geometry to WKB (little-endian, no SRID prefix) and back.
byte[] wkb = GeometryText.WriteWkb(point);
Geometry fromWkb = GeometryText.ReadWkb(wkb);

// And GeoJSON out.
string outGeoJson = GeoJsonGeometryConverter.WriteGeometryString(roundTripped);
```

## Worked example: explicit coordinate transform

```csharp
using Honua.Sdk.Geometry;
using NetTopologySuite;
using NetTopologySuite.Geometries;

var transformer = new HonuaCoordinateTransformer();
var wgs84Factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
var sourcePoint = wgs84Factory.CreatePoint(new Coordinate(-122.42, 37.77));

Geometry projected = transformer.Transform(
    sourcePoint,
    HonuaSpatialReference.Wgs84,
    HonuaSpatialReference.WebMercator);

// projected.SRID is now 3857; the returned instance is a copy.
```

## How it composes

- `HonuaGeofenceEvaluator` (see [geofencing.md](geofencing.md)) is built on
  top of `HonuaPlanarGeometryAnalyzer` and shares
  `PlanarGeometryAnalysisOptions`.
- The Grpc, GeoServices, OgcFeatures, and Stac clients all return
  geometries that you can hand directly to the analyzer; use the matching
  converter (`Honua.Sdk.Grpc.GrpcGeometryConverter`, `GeoServicesGeometryConverter`,
  `GeoJsonGeometryConverter`) to get an NTS `Geometry`.
- For server-side analysis (true geodesic math, large datasets, or
  pre-indexed catalogs), prefer the relevant client in
  `Honua.Sdk.GeoServices` or `Honua.Sdk.Grpc` rather than projecting and
  measuring locally.

## Pitfalls

- The SDK does not pretend that NTS planar math is geodesic math. True
  geodesic operations should come from a dedicated geodesy implementation
  or a server-side analysis endpoint. Use the planar analyzer only when
  the coordinate space is appropriate for the operation.
- Calling `MeasureDistance`/`MeasureLength`/`MeasureArea`/`Buffer` on a
  geometry whose SRID resolves to a geographic CRS without supplying
  `AnalysisSpatialReference` throws by design. The error string is quoted
  above; the fix is either to project (a UTM zone or another local
  projection for accurate distances; `HonuaSpatialReference.WebMercator`
  stretches them away from the equator) or to set `AllowGeographicMeasurements = true`
  when you actually want degree-based math.
- `FindNearestPoints` and `FindNearestVertex` throw `ArgumentException`
  (`"Geometry must not be empty."`) on an empty `Geometry`. Filter empties
  before calling.
- `Buffer`/`Simplify`/`MeasureDistance` reject non-finite (`NaN`,
  infinity) distance arguments with `ArgumentOutOfRangeException`
  (`"Value must be finite."`). Validate user input before passing it in.
- `HonuaCoordinateTransformer.Transform(Geometry, ...)` returns a new
  geometry; it does not mutate the input. The output's `SRID` is set to
  the target's WKID when one is available, but if you supplied a
  WKT-only target the SRID is left unchanged.

## See also

- [src/Honua.Sdk.Geometry/README.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/src/Honua.Sdk.Geometry/README.md)
  — package overview and install snippet.
- [geofencing.md](geofencing.md) — the geofence evaluator built on this
  package.
- [authentication.md](authentication.md) — auth flow for the server-side
  geometry endpoints you might call instead of computing locally.
- [troubleshooting.md](troubleshooting.md) — error-string lookup for the
  measurement-policy and SRID-mismatch exceptions above.
- [architecture.md](architecture.md) — where Geometry sits in the SDK
  layering.
