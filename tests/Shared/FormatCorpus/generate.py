"""Writes the format corpus and the values GDAL reads back from every file.

Coordinates in expected.json are always easting or longitude first. Regenerate from the repository root with:

    docker build -t format-corpus tests/Shared/FormatCorpus
    docker run --rm -u "$(id -u):$(id -g)" -v "$PWD/tests/Shared/FormatCorpus/files:/files" format-corpus
"""

import gzip
import json
import struct
import sys
from datetime import date, datetime, timedelta, timezone
from decimal import Decimal
from pathlib import Path

import numpy
import pyarrow
import pyarrow.parquet
from osgeo import gdal, ogr, osr

gdal.UseExceptions()

ALBERS = "custom-albers"
CREATED = "2026/01/01 00:00:00+00"
FIELDS = [("name", ogr.OFTString), ("count", ogr.OFTInteger), ("height", ogr.OFTReal)]


def spatial_reference(definition):
    if definition is None:
        return None
    reference = osr.SpatialReference()
    if definition == ALBERS:
        reference.SetProjCS("Corpus Albers")
        reference.SetWellKnownGeogCS("NAD83")
        reference.SetACEA(22, 47, 37, -101, 0, 0)
    else:
        reference.SetFromUserInput(definition)
    reference.SetAxisMappingStrategy(osr.OAMS_TRADITIONAL_GIS_ORDER)
    return reference


def crs_name(reference):
    if reference is None:
        return None
    authority, code = reference.GetAuthorityName(None), reference.GetAuthorityCode(None)
    return f"{authority}:{code}" if code else "custom"


def without_surface_types(geometry):
    """WKT readers without surface types get a multi polygon with the same rings."""
    if geometry.GetGeometryType() in (ogr.wkbPolyhedralSurface, ogr.wkbPolyhedralSurfaceZ, ogr.wkbTIN, ogr.wkbTINZ):
        return ogr.ForceToMultiPolygon(geometry.Clone())
    if geometry.GetGeometryType() in (ogr.wkbTriangle, ogr.wkbTriangleZ):
        return ogr.ForceToPolygon(geometry.Clone())
    return geometry


def field_value(feature, index):
    value = feature.GetField(index)
    if feature.GetFieldDefnRef(index).GetType() == ogr.OFTDateTime and value:
        seconds, _, fraction = feature.GetFieldAsISO8601DateTime(index).removesuffix("Z").partition(".")
        return f"{seconds}.{fraction}".rstrip("0").rstrip(".") + "Z" if fraction else f"{seconds}Z"
    is_date = feature.GetFieldDefnRef(index).GetType() == ogr.OFTDate
    return value.replace("/", "-") if is_date and value else value


class Corpus:
    def __init__(self, directory):
        self.directory = directory
        self.expected = {}

    def path(self, name):
        return str(self.directory / name)

    def record(self, name, **values):
        self.expected[name] = values

    def vector(self, name, driver, wkts, crs="EPSG:32604", layer_type=ogr.wkbUnknown, options=(), attributes=None,
               application_members=False):
        """Writes one feature per WKT; attributes default to a name, a count and a height."""
        path = self.path(name)
        dataset_options, layer_options = (options, ()) if driver == "GML" else ((), options)
        dataset = ogr.GetDriverByName(driver).CreateDataSource(path, list(dataset_options))
        layer = dataset.CreateLayer("places", spatial_reference(crs), layer_type, list(layer_options))
        for field, kind in FIELDS:
            layer.CreateField(ogr.FieldDefn(field, kind))
        for index, wkt in enumerate(wkts):
            feature = ogr.Feature(layer.GetLayerDefn())
            values = attributes[index] if attributes else (f"place-{index + 1}", index + 1, 10.25 + index)
            for (field, _), value in zip(FIELDS, values):
                feature.SetFieldNull(field) if value is None else feature.SetField(field, value)
            feature.SetGeometry(ogr.CreateGeometryFromWkt(wkt))
            layer.CreateFeature(feature)
        layer = dataset = None
        if driver == "GML" and not application_members:
            self.use_standard_members(name)
        self.record_vector(name)

    def use_standard_members(self, name):
        """GDAL names the member element in its own namespace; GML 3.2 also allows gml:featureMember."""
        path = self.directory / name
        path.write_text(path.read_text(encoding="utf-8").replace("ogr:featureMember", "gml:featureMember"), encoding="utf-8")

    def gml(self, name, geometries, srid=32604):
        """Writes geometry elements that the GML driver does not choose itself, and records what GDAL reads from them."""
        members = "".join(
            f'<gml:featureMember><app:place gml:id="place.{index}"><app:shape>{geometry}</app:shape></app:place></gml:featureMember>'
            for index, geometry in enumerate(geometries))
        (self.directory / name).write_text(
            '<gml:FeatureCollection xmlns:gml="http://www.opengis.net/gml/3.2" xmlns:app="http://example.com/app" '
            f'gml:id="places"><gml:boundedBy><gml:Envelope srsName="urn:ogc:def:crs:EPSG::{srid}">'
            "<gml:lowerCorner>600000 2400000</gml:lowerCorner><gml:upperCorner>600200 2400100</gml:upperCorner>"
            f"</gml:Envelope></gml:boundedBy>{members}</gml:FeatureCollection>\n", encoding="utf-8")
        self.record_vector(name)

    def record_vector(self, name):
        dataset = ogr.Open(self.path(name))
        layer = dataset.GetLayer(0)
        definition = layer.GetLayerDefn()
        features = []
        for feature in layer:
            geometry = feature.GetGeometryRef()
            features.append({
                "wkt": without_surface_types(geometry).ExportToIsoWkt() if geometry else None,
                "attributes": {
                    definition.GetFieldDefn(i).GetName(): field_value(feature, i) for i in range(definition.GetFieldCount())
                },
            })
        self.record(name, crs=crs_name(layer.GetSpatialRef()), features=features)

    def cog(self, name, crs="EPSG:32604", bands=1, nodata=None, mask=False, options=(), pixel_is_point=False, holes=False):
        size = 256
        rows, columns = numpy.mgrid[0:size, 0:size]
        source = gdal.GetDriverByName("MEM").Create("", size, size, bands, gdal.GDT_Int16)
        source.SetGeoTransform((600000, 10, 0, 2400000, 0, -10))
        source.SetProjection(spatial_reference(crs).ExportToWkt())
        if pixel_is_point:
            source.SetMetadataItem("AREA_OR_POINT", "Point")
        for index in range(bands):
            values = (rows * 2 + columns + index * 1000).astype(numpy.int16)
            if holes:
                values[:, : size // 2] = nodata
            band = source.GetRasterBand(index + 1)
            if nodata is not None:
                band.SetNoDataValue(nodata)
            band.WriteArray(values)
        if mask:
            source.CreateMaskBand(gdal.GMF_PER_DATASET)
            source.GetRasterBand(1).GetMaskBand().WriteArray(numpy.where(columns < 128, 0, 255).astype(numpy.uint8))
        gdal.GetDriverByName("COG").CreateCopy(self.path(name), source, options=["BLOCKSIZE=128", *options])
        self.record_raster(name)

    def record_raster(self, name):
        """Records a native-resolution window that straddles the masked, empty and valid halves."""
        dataset = gdal.Open(self.path(name))
        left, width, _, top, _, height = dataset.GetGeoTransform()
        column, row, size = 124, 100, 8
        band = dataset.GetRasterBand(1)
        self.record(
            name,
            crs=crs_name(dataset.GetSpatialRef()),
            bounds=[left, top + height * dataset.RasterYSize, left + width * dataset.RasterXSize, top],
            nodata=band.GetNoDataValue(),
            overviews=band.GetOverviewCount(),
            window={
                "bounds": [
                    left + width * column, top + height * (row + size), left + width * (column + size), top + height * row],
                "size": size,
                "bands": [
                    dataset.GetRasterBand(index + 1).ReadAsArray(column, row, size, size).flatten().tolist()
                    for index in range(dataset.RasterCount)],
                "valid": [value > 0 for value in band.GetMaskBand().ReadAsArray(column, row, size, size).flatten().tolist()],
            })

    def record_warped_window(self, name, key, crs, bounds, size, resampling):
        warped = gdal.Warp(
            "", self.path(name), format="MEM", dstSRS=crs, outputBounds=bounds, width=size, height=size, resampleAlg=resampling)
        self.expected[name][key] = {
            "bounds": bounds,
            "size": size,
            "values": warped.ReadAsArray().flatten().tolist(),
            "valid": [value > 0 for value in warped.GetRasterBand(1).GetMaskBand().ReadAsArray().flatten().tolist()],
        }

    def record_overview_window(self, name):
        """Records native pixels of the first overview, which lie over twice as many pixels of the full image."""
        dataset = gdal.Open(self.path(name))
        left, width, _, top, _, height = dataset.GetGeoTransform()
        column, row, size = 60, 50, 8
        overview = dataset.GetRasterBand(1).GetOverview(0)
        self.expected[name]["overviewWindow"] = {
            "bounds": [
                left + 2 * width * column, top + 2 * height * (row + size),
                left + 2 * width * (column + size), top + 2 * height * row],
            "size": size,
            "values": overview.ReadAsArray(column, row, size, size).flatten().tolist(),
            "valid": [value > 0 for value in overview.GetMaskBand().ReadAsArray(column, row, size, size).flatten().tolist()],
        }


SURFACE = (
    '<gml:Surface gml:id="s.0"><gml:patches><gml:PolygonPatch interpolation="planar"><gml:exterior><gml:LinearRing>'
    '<gml:posList srsDimension="3">600000 2400000 1 600100 2400000 2 600100 2400100 3 600000 2400100 4 600000 2400000 1</gml:posList>'
    "</gml:LinearRing></gml:exterior><gml:interior><gml:LinearRing>"
    '<gml:posList srsDimension="3">600010 2400010 1 600010 2400020 1 600020 2400020 1 600010 2400010 1</gml:posList>'
    "</gml:LinearRing></gml:interior></gml:PolygonPatch></gml:patches></gml:Surface>")
SURFACE_OF_TWO_PATCHES = (
    '<gml:Surface gml:id="s.1"><gml:patches><gml:PolygonPatch><gml:exterior><gml:LinearRing>'
    "<gml:posList>600000 2400000 600100 2400000 600100 2400100 600000 2400000</gml:posList>"
    "</gml:LinearRing></gml:exterior></gml:PolygonPatch><gml:PolygonPatch><gml:exterior><gml:LinearRing>"
    "<gml:posList>600100 2400000 600200 2400000 600200 2400100 600100 2400000</gml:posList>"
    "</gml:LinearRing></gml:exterior></gml:PolygonPatch></gml:patches></gml:Surface>")


def write_gml(corpus):
    honolulu, hilo = "POINT (-157.819 21.267)", "POINT (-155.081 19.725)"
    corpus.vector("gml2-short.gml", "GML", [honolulu, hilo], "EPSG:4326", ogr.wkbPoint, ["FORMAT=GML2"])
    for spelling in ("SHORT", "OGC_URN", "OGC_URL"):
        corpus.vector(
            f"gml3-{spelling.lower().replace('_', '-')}.gml", "GML", [honolulu, hilo], "EPSG:4326", ogr.wkbPoint,
            ["FORMAT=GML3.2", f"SRSNAME_FORMAT={spelling}"])
    corpus.vector(
        "gml3-application-members.gml", "GML", [honolulu, hilo], "EPSG:4326", ogr.wkbPoint,
        ["FORMAT=GML3.2", "SRSNAME_FORMAT=OGC_URN"], application_members=True)
    corpus.vector(
        "gml3-heights.gml", "GML",
        ["LINESTRING Z (600000 2400000 5,600100 2400100 6.5)"], "EPSG:32604", ogr.wkbLineString25D, ["FORMAT=GML3.2"])
    corpus.vector(
        "gml3-curve.gml", "GML",
        ["CIRCULARSTRING (600000 2400000,600100 2400100,600200 2400000)"], "EPSG:32604", ogr.wkbCircularString,
        ["FORMAT=GML3.2"])
    corpus.vector(
        "gml3-curved-surface.gml", "GML",
        ["CURVEPOLYGON (CIRCULARSTRING (600000 2400000,600100 2400100,600200 2400000,600100 2399900,600000 2400000))"],
        "EPSG:32604", ogr.wkbCurvePolygon, ["FORMAT=GML3.2"])
    corpus.vector(
        "gml3-nil.gml", "GML", [honolulu], "EPSG:4326", ogr.wkbPoint,
        ["FORMAT=GML3.2", "SRSNAME_FORMAT=OGC_URN"], [(None, None, None)])
    collections = [
        "GEOMETRYCOLLECTION (POINT (600001 2400002),LINESTRING (600003 2400004,600005 2400006),"
        "POLYGON ((600000 2400000,600010 2400000,600010 2400010,600000 2400000)),MULTIPOINT ((600007 2400008),(600009 2400010)))",
        "GEOMETRYCOLLECTION (POINT (600001 2400002),POINT (600003 2400004),"
        "GEOMETRYCOLLECTION (POINT (600005 2400006),LINESTRING (600007 2400008,600009 2400010)))"]
    corpus.vector("gml3-collections.gml", "GML", collections, "EPSG:32604", ogr.wkbGeometryCollection, ["FORMAT=GML3.2"])
    corpus.vector("gml2-collections.gml", "GML", collections, "EPSG:32604", ogr.wkbGeometryCollection, ["FORMAT=GML2"])
    arc = "CIRCULARSTRING (600000 2400000,600100 2400100,600200 2400000)"
    circle = "CIRCULARSTRING (600000 2400000,600100 2400100,600200 2400000,600100 2399900,600000 2400000)"
    corpus.vector(
        "gml3-compound-curve.gml", "GML", [f"COMPOUNDCURVE ((600000 2399900,600000 2400000),{arc})"], "EPSG:32604",
        ogr.wkbCompoundCurve, ["FORMAT=GML3.2"])
    corpus.vector(
        "gml3-multi-curve.gml", "GML", [f"MULTICURVE ({arc},(600300 2400000,600400 2400000))"], "EPSG:32604",
        ogr.wkbMultiCurve, ["FORMAT=GML3.2"])
    corpus.vector(
        "gml3-multi-surface.gml", "GML", [f"MULTISURFACE (CURVEPOLYGON ({circle}))"], "EPSG:32604",
        ogr.wkbMultiSurface, ["FORMAT=GML3.2"])
    for name, line in (
            ("gml3-line-as-curve.gml", "LINESTRING (600000 2400000,600100 2400100,600200 2400000)"),
            ("gml3-line-as-curve-heights.gml", "LINESTRING Z (600000 2400000 5,600100 2400100 6.5)")):
        corpus.gml(name, [ogr.CreateGeometryFromWkt(line).ExportToGML(
            ["FORMAT=GML32", "GMLID=line.0", "GML3_LINESTRING_ELEMENT=curve"])])
    corpus.gml("gml3-polyhedral-surface.gml", [
        ogr.CreateGeometryFromWkt(
            "POLYHEDRALSURFACE Z (((600000 2400000 0,600010 2400000 0,600010 2400010 5,600000 2400000 0)),"
            "((600010 2400000 0,600020 2400000 0,600010 2400010 5,600010 2400000 0)))")
        .ExportToGML(["FORMAT=GML32", "GMLID=surface.0"])])
    corpus.gml("gml3-surface.gml", [SURFACE, SURFACE_OF_TWO_PATCHES])
    for path in corpus.directory.glob("*.xsd"):
        path.unlink()


def write_flatgeobuf(corpus):
    ring = "(0 0,100 0,100 100,0 100,0 0)"
    corpus.vector("points.fgb", "FlatGeobuf", ["POINT (600000 2400000)", "POINT (600100.5 2400100.25)"],
                  layer_type=ogr.wkbPoint)
    corpus.vector("polygons.fgb", "FlatGeobuf", [f"POLYGON ({ring},(10 10,10 20,20 20,20 10,10 10))"],
                  layer_type=ogr.wkbPolygon)
    corpus.vector("multipolygons.fgb", "FlatGeobuf", [f"MULTIPOLYGON (({ring}),((200 0,300 0,300 100,200 0)))"],
                  layer_type=ogr.wkbMultiPolygon)
    corpus.vector("heights.fgb", "FlatGeobuf", ["LINESTRING Z (600000 2400000 5,600100 2400100 6.5)"],
                  layer_type=ogr.wkbLineString25D)
    corpus.vector("nulls.fgb", "FlatGeobuf", ["POINT (600000 2400000)"], layer_type=ogr.wkbPoint,
                  attributes=[(None, None, None)])
    corpus.vector("custom-crs.fgb", "FlatGeobuf", ["POINT (1000 2000)"], ALBERS, ogr.wkbPoint)
    corpus.vector("curves.fgb", "FlatGeobuf", ["CIRCULARSTRING (600000 2400000,600100 2400100,600200 2400000)"],
                  layer_type=ogr.wkbCircularString)
    arc = "CIRCULARSTRING (600000 2400000,600100 2400100,600200 2400000)"
    circle = "CIRCULARSTRING (600000 2400000,600100 2400100,600200 2400000,600100 2399900,600000 2400000)"
    corpus.vector("curved-geometries.fgb", "FlatGeobuf", [
        f"COMPOUNDCURVE ((600000 2399900,600000 2400000),{arc})", f"CURVEPOLYGON ({circle})",
        f"MULTICURVE ({arc},(600300 2400000,600400 2400000))", f"MULTISURFACE (CURVEPOLYGON ({circle}))",
        f"GEOMETRYCOLLECTION ({arc},POINT (600100 2400000))"])
    corpus.vector("surfaces.fgb", "FlatGeobuf", [
        "POLYHEDRALSURFACE Z (((0 0 0,1 0 0,1 1 5,0 0 0)),((1 0 0,2 0 0,1 1 5,1 0 0)))",
        "TIN Z (((0 0 0,1 0 0,1 1 5,0 0 0)),((1 0 0,2 0 0,1 1 5,1 0 0)))", "TRIANGLE Z ((0 0 0,1 0 0,1 1 5,0 0 0))",
        "TIN Z (((0 0 0,1 0 0,1 1 5,0 0 0)))"])


def write_geoparquet(corpus):
    points = ["POINT (600000 2400000)", "POINT (600100.5 2400100.25)"]
    for compression in ("GZIP", "SNAPPY", "ZSTD", "NONE"):
        corpus.vector(f"{compression.lower()}.parquet", "Parquet", points, layer_type=ogr.wkbPoint,
                      options=[f"COMPRESSION={compression}"])
    options = ["COMPRESSION=GZIP"]
    corpus.vector("heights.parquet", "Parquet", ["LINESTRING Z (600000 2400000 5,600100 2400100 6.5)"],
                  layer_type=ogr.wkbLineString25D, options=options)
    corpus.vector("nulls.parquet", "Parquet", points[:1], layer_type=ogr.wkbPoint, options=options,
                  attributes=[(None, None, None)])
    corpus.vector("custom-crs.parquet", "Parquet", ["POINT (1000 2000)"], ALBERS, ogr.wkbPoint, options)
    corpus.vector("undefined-crs.parquet", "Parquet", ["POINT (1000 2000)"], None, ogr.wkbPoint, options)
    corpus.vector("second-authority-crs.parquet", "Parquet", ["POINT (1000 2000)"], "ESRI:102008", ogr.wkbPoint, options)
    write_unidentified_crs(corpus)
    write_decimals(corpus)
    days = [date(2024, 2, 29), date(1969, 12, 31), None, date(1, 1, 1), date(9999, 12, 31)]
    write_arrow_geoparquet(corpus, "dates.parquet", {"inspected": pyarrow.array(days, pyarrow.date32())})
    write_page_encodings(corpus)
    write_visits(corpus)


def write_unidentified_crs(corpus):
    """Writes a registered CRS whose definition carries no identifier, as other tools do for a CRS read from WKT."""
    definition = json.loads(spatial_reference("EPSG:26904").ExportToPROJJSON())
    del definition["id"]
    write_arrow_geoparquet(
        corpus, "unidentified-crs.parquet", {"count": pyarrow.array([1])}, geometry_metadata={"crs": definition})


def write_decimals(corpus):
    """Writes one decimal column per width, in every physical form and page encoding the Parquet writer has for it."""
    prices = {"price": pyarrow.array([Decimal("123.45")], pyarrow.decimal128(9, 2))}
    widths = {
        "whole": (["7", "-7", None, "999999999"], pyarrow.decimal128(9, 0)),
        "small": (["123.45", "-0.05", None, "9999999.99"], pyarrow.decimal128(9, 2)),
        "medium": (["123456789012345.678", "-0.001", None, "1.500"], pyarrow.decimal128(18, 3)),
        "large": (["123456789012345678901234.5678", "-0.0001", None, "0.0000"], pyarrow.decimal128(28, 4)),
        "wide": (["1234567890123456789012345678.0123456789", "-0.0000000001", None, "1"], pyarrow.decimal128(38, 10)),
        "widest": (["1" * 55 + "." + "2" * 21, "-0." + "0" * 20 + "1", None, "-12.5"], pyarrow.decimal256(76, 21)),
    }
    columns = {
        name: pyarrow.array([value and Decimal(value) for value in values], kind) for name, (values, kind) in widths.items()
    }
    split = {name: "BYTE_STREAM_SPLIT" for name in columns}
    for name, values, options in (
            ("decimal-integer", prices, {"use_dictionary": False, "store_decimal_as_integer": True}),
            ("decimal-fixed", prices, {"use_dictionary": False, "store_decimal_as_integer": False}),
            ("decimal-widths-integer", columns, {"use_dictionary": False, "store_decimal_as_integer": True}),
            ("decimal-widths-fixed", columns, {"use_dictionary": False, "store_decimal_as_integer": False}),
            ("decimal-widths-dictionary", columns, {"use_dictionary": True, "store_decimal_as_integer": True}),
            ("decimal-widths-split", columns, {
                "use_dictionary": False, "store_decimal_as_integer": True, "column_encoding": split})):
        write_arrow_geoparquet(corpus, f"{name}.parquet", values, **options)
        record_decimals(corpus, f"{name}.parquet", values)


def record_decimals(corpus, name, columns):
    """GDAL reads decimals as floating point, so their exact text comes from pyarrow."""
    table = pyarrow.parquet.read_table(corpus.path(name), columns=list(columns))
    for feature, row in zip(corpus.expected[name]["features"], table.to_pylist()):
        feature["attributes"] = {
            column: None if value is None else {"decimal": format(value, "f")} for column, value in row.items()}


def write_visits(corpus):
    """Writes times whose text does not sort like the times, and columns inside groups, in both page versions."""
    midnight = datetime(2026, 1, 1, tzinfo=timezone.utc)
    seconds = [0.5, 0, 0.25, 0.2, 5 * 3600]
    whole_group = pyarrow.struct([pyarrow.field("floor", pyarrow.int32(), nullable=False)])
    columns = {
        "visit": pyarrow.array(range(1, 6), pyarrow.int32()),
        "seen": pyarrow.array([midnight + timedelta(seconds=value) for value in seconds], pyarrow.timestamp("ms", tz="UTC")),
        "extent": pyarrow.array([{"xmin": -157.0}, None, {"xmin": -159.0}, {"xmin": None}, {"xmin": -161.0}]),
        "place": pyarrow.array([{"floor": 5}, {"floor": 4}, None, {"floor": 2}, {"floor": 1}], whole_group),
        "entry": pyarrow.array([{"floor": row} for row in range(5)], whole_group),
    }
    for page_version in ("1.0", "2.0"):
        write_arrow_geoparquet(
            corpus, f"visits-pages-{page_version[0]}.parquet", columns, data_page_version=page_version)


def write_page_encodings(corpus):
    """Writes every page encoding besides the plain and dictionary ones, with more rows than one block holds."""
    rows = range(135)
    large = [2**63 - 1 - row if row % 2 else row - 2**63 for row in rows]
    small = [2**31 - 1 - row if row % 2 else row * row - 2**31 for row in rows]
    texts = [None if row % 7 == 3 else f"grupo-{row // 10}-\u00e9{row}" for row in rows]
    columns = {
        "delta_large": (pyarrow.array(large, pyarrow.int64()), "DELTA_BINARY_PACKED"),
        "delta_small": (pyarrow.array(small, pyarrow.int32()), "DELTA_BINARY_PACKED"),
        "delta_steps": (pyarrow.array([row * 5 for row in rows], pyarrow.int64()), "DELTA_BINARY_PACKED"),
        "length_text": (pyarrow.array(texts), "DELTA_LENGTH_BYTE_ARRAY"),
        "prefix_text": (pyarrow.array(texts), "DELTA_BYTE_ARRAY"),
        "split_double": (pyarrow.array([row * 1.25 - 7 for row in rows], pyarrow.float64()), "BYTE_STREAM_SPLIT"),
        "split_float": (pyarrow.array([row * 0.5 for row in rows], pyarrow.float32()), "BYTE_STREAM_SPLIT"),
        "split_large": (pyarrow.array(large, pyarrow.int64()), "BYTE_STREAM_SPLIT"),
        "run_flag": (pyarrow.array([None if row % 7 == 3 else row // 20 % 2 == 0 or row % 5 == 0 for row in rows]), "RLE"),
    }
    write_arrow_geoparquet(
        corpus, "page-encodings.parquet", {name: values for name, (values, _) in columns.items()},
        use_dictionary=False, column_encoding={name: encoding for name, (_, encoding) in columns.items()})


def write_arrow_geoparquet(corpus, name, columns, geometry_metadata=None, **options):
    """Writes column types and geometry metadata GDAL cannot create, one point per row."""
    rows = len(next(iter(columns.values())))
    wkb = struct.pack("<BIdd", 1, 1, -157.819, 21.267)
    table = pyarrow.table({**columns, "geometry": pyarrow.array([wkb] * rows, pyarrow.binary())})
    geo = {"version": "1.1.0", "primary_column": "geometry",
           "columns": {"geometry": {"encoding": "WKB", "geometry_types": ["Point"], **(geometry_metadata or {})}}}
    pyarrow.parquet.write_table(
        table.replace_schema_metadata({"geo": json.dumps(geo)}), corpus.path(name), compression="gzip", **options)
    corpus.record_vector(name)


def write_cogs(corpus):
    corpus.cog("deflate.tif", options=["COMPRESS=DEFLATE"])
    corpus.record_warped_window("deflate.tif", "windowInDegrees", "EPSG:4326", [-158.03, 21.69, -158.02, 21.7], 8, "near")
    corpus.cog("default-compression.tif")
    corpus.cog("zstd.tif", options=["COMPRESS=ZSTD"])
    deflate = ["COMPRESS=DEFLATE", "OVERVIEWS=NONE"]
    corpus.cog("bands.tif", bands=3, options=deflate)
    corpus.cog("custom-crs.tif", crs=ALBERS, options=deflate)
    corpus.cog("mask.tif", mask=True, options=deflate)
    corpus.cog("pixel-is-point.tif", pixel_is_point=True, options=deflate)
    corpus.cog("sparse-nodata.tif", nodata=-9999, holes=True, options=[*deflate, "SPARSE_OK=TRUE"])
    corpus.record_warped_window(
        "sparse-nodata.tif", "bilinearWindow", "EPSG:32604", [601240, 2398920, 601320, 2399000], 16, "bilinear")
    corpus.cog("web-mercator.tif", crs="EPSG:3857", options=deflate)
    corpus.record_warped_window(
        "web-mercator.tif", "windowInDegrees", "EPSG:4326", [5.395, 21.055, 5.405, 21.065], 8, "near")
    corpus.cog("mask-overview.tif", mask=True, options=["COMPRESS=DEFLATE", "OVERVIEW_RESAMPLING=NEAREST"])
    corpus.record_overview_window("mask-overview.tif")


def write_pmtiles(corpus):
    for name, place in (("original.pmtiles", "before"), ("replaced.pmtiles", "after the archive was replaced")):
        dataset = ogr.GetDriverByName("PMTiles").CreateDataSource(
            corpus.path(name), options=["MINZOOM=0", "MAXZOOM=1", "NAME=places"])
        layer = dataset.CreateLayer("places", spatial_reference("EPSG:4326"), ogr.wkbPoint)
        layer.CreateField(ogr.FieldDefn("name", ogr.OFTString))
        for longitude in (-157.819, 100.5):
            feature = ogr.Feature(layer.GetLayerDefn())
            feature.SetField("name", place)
            feature.SetGeometry(ogr.CreateGeometryFromWkt(f"POINT ({longitude} 21.267)"))
            layer.CreateFeature(feature)
        layer = dataset = None
        root = f"/vsipmtiles/{corpus.path(name)}"
        tiles = {
            path.removesuffix(".mvt"): gzip.decompress(read_bytes(f"{root}/{path}")).hex()
            for path in gdal.ReadDirRecursive(root) if path.endswith(".mvt")
        }
        corpus.record(name, tiles=tiles)


def read_bytes(path):
    size = gdal.VSIStatL(path).size
    handle = gdal.VSIFOpenL(path, "rb")
    try:
        return bytes(gdal.VSIFReadL(1, size, handle))
    finally:
        gdal.VSIFCloseL(handle)


def write_zarr(corpus):
    values = numpy.arange(64, dtype=numpy.int32).reshape(8, 8) * 3
    for name, options in (
            ("v3-gzip.zarr", ["FORMAT=ZARR_V3", "COMPRESS=GZIP"]),
            ("v3-zstd.zarr", ["FORMAT=ZARR_V3", "COMPRESS=ZSTD"]),
            ("v2-blosc.zarr", ["FORMAT=ZARR_V2", "COMPRESS=BLOSC"]),
            ("v2-zlib.zarr", ["FORMAT=ZARR_V2", "COMPRESS=ZLIB"])):
        dataset = gdal.GetDriverByName("Zarr").CreateMultiDimensional(corpus.path(name), [], options[:1])
        group = dataset.GetRootGroup()
        dimensions = [group.CreateDimension(axis, None, None, 8) for axis in ("y", "x")]
        array = group.CreateMDArray(
            "height", dimensions, gdal.ExtendedDataType.Create(gdal.GDT_Int32), [*options[1:], "BLOCKSIZE=4,4"])
        array.SetNoDataValueDouble(0)
        array.Write(values)
        array = group = dataset = None
        reopened = gdal.OpenEx(corpus.path(name), gdal.OF_MULTIDIM_RASTER).GetRootGroup().OpenMDArray("height")
        corpus.record(
            name, array="height", chunk=[0, 1],
            values=reopened.ReadAsArray(array_start_idx=[0, 4], count=[4, 4]).flatten().tolist())


def main():
    directory = Path(sys.argv[1])
    corpus = Corpus(directory)
    gdal.SetConfigOption("OGR_CURRENT_DATE", CREATED)
    for write in (write_gml, write_flatgeobuf, write_geoparquet, write_cogs, write_pmtiles, write_zarr):
        write(corpus)
    (directory / "expected.json").write_text(json.dumps(corpus.expected, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
