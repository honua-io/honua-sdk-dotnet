FROM python:3.12-slim-bookworm@sha256:632b142d1919e68b62ff253ce73cec78dc0ea7ae7809f096f50e36311ac3d0b2 AS zarr
COPY zarr-requirements.txt /zarr-requirements.txt
RUN pip install --no-cache-dir --only-binary :all: --require-hashes --target /zarr -r /zarr-requirements.txt

FROM ghcr.io/osgeo/gdal:ubuntu-full-3.12.0@sha256:f1377176e822d694434e6329a29eface9de367b9604949534fdafecc6962c0db
ADD --checksum=sha256:4250e28a22302ce8692d3a0e8ec9d9dde54ec00d237cff4dfa9c1fbf79e472a8 \
    https://files.pythonhosted.org/packages/bb/1b/2168d6050e52ff1e6cefc61d600723870bf569cbf41d13db939c8cf97a16/pyarrow-20.0.0-cp312-cp312-manylinux_2_28_x86_64.whl /corpus/pyarrow.whl
RUN python3 -m zipfile -e /corpus/pyarrow.whl /usr/local/lib/python3.12/dist-packages && rm /corpus/pyarrow.whl
COPY --from=zarr /zarr /corpus/zarr-packages
COPY generate.py generate_zarr.py /corpus/
ENTRYPOINT ["sh", "-c", "python3 /corpus/generate.py /files && PYTHONPATH=/corpus/zarr-packages python3 /corpus/generate_zarr.py /files"]
