"""Writes Zarr stores with zarr-python, one per codec, filter and layout, and adds the values it reads back to expected.json.

The Dockerfile runs this script after generate.py.
"""

import json
import shutil
import sys
from pathlib import Path

import numcodecs
import numpy
import zarr
from zarr.codecs import BloscCodec, BytesCodec, Crc32cCodec, GzipCodec, TransposeCodec, ZstdCodec

VALUES = numpy.arange(32, dtype="<i4").reshape(4, 8) * 3 + 1000
CHUNK = (4, 4)
STORES = {
    2: {
        "default": {},
        "none": {"compressors": None},
        "gzip": {"compressors": numcodecs.GZip(1)},
        "zlib": {"compressors": numcodecs.Zlib(1)},
        "zstd-checksum": {"compressors": numcodecs.Zstd(3, checksum=True)},
        "blosc": {"compressors": numcodecs.Blosc("zstd", 5, numcodecs.Blosc.BITSHUFFLE)},
        "lz4": {"compressors": numcodecs.LZ4()},
        "bz2": {"compressors": numcodecs.BZ2(1)},
        "lzma": {"compressors": numcodecs.LZMA()},
        "shuffle-gzip": {"compressors": numcodecs.GZip(1), "filters": [numcodecs.Shuffle(4)]},
        "delta-zlib": {"compressors": numcodecs.Zlib(1), "filters": [numcodecs.Delta("<i4")]},
        "delta": {"compressors": None, "filters": [numcodecs.Delta("<i4")]},
        "scale-offset": {
            "compressors": None, "filters": [numcodecs.FixedScaleOffset(offset=1000, scale=1, dtype="<i4", astype="<i4")]},
        "big-endian": {"compressors": None, "dtype": ">i4"},
        "column-order": {"compressors": numcodecs.GZip(1), "order": "F"},
    },
    3: {
        "default": {},
        "none": {"compressors": None},
        "gzip": {"compressors": GzipCodec(level=1)},
        "zstd-checksum": {"compressors": ZstdCodec(level=3, checksum=True)},
        "blosc": {"compressors": BloscCodec(cname="lz4")},
        "crc32c": {"compressors": Crc32cCodec()},
        "gzip-crc32c": {"compressors": [GzipCodec(level=1), Crc32cCodec()]},
        "crc32c-gzip": {"compressors": [Crc32cCodec(), GzipCodec(level=1)]},
        "gzip-zstd": {"compressors": [GzipCodec(level=1), ZstdCodec(level=1)]},
        "big-endian": {"compressors": None, "serializer": BytesCodec(endian="big")},
        "transpose": {"compressors": GzipCodec(level=1), "filters": TransposeCodec(order=(1, 0))},
        "transpose-identity": {"compressors": None, "filters": TransposeCodec(order=(0, 1))},
        "sharded": {"chunks": (2, 2), "shards": CHUNK},
        "sharded-gzip": {"chunks": (2, 2), "shards": CHUNK, "compressors": GzipCodec(level=1)},
    },
}


def write_store(directory, zarr_format, case, options):
    name = f"python-v{zarr_format}-{case}.zarr"
    path = directory / name
    shutil.rmtree(path, ignore_errors=True)
    array = zarr.create_array(
        str(path / "height"), zarr_format=zarr_format, shape=VALUES.shape, **{"chunks": CHUNK, "dtype": "<i4", **options})
    array[:] = VALUES
    decoded = zarr.open_array(str(path / "height"), mode="r")[0:4, 4:8]
    assert (decoded == VALUES[0:4, 4:8]).all()
    return name, {"array": "height", "chunk": [0, 1], "values": decoded.flatten().tolist()}


def main():
    directory = Path(sys.argv[1])
    manifest = directory / "expected.json"
    expected = json.loads(manifest.read_text(encoding="utf-8"))
    for zarr_format, cases in STORES.items():
        for case, options in cases.items():
            name, recorded = write_store(directory, zarr_format, case, options)
            expected[name] = recorded
    manifest.write_text(json.dumps(expected, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
