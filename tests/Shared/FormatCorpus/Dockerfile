FROM ghcr.io/osgeo/gdal:ubuntu-full-3.12.0@sha256:f1377176e822d694434e6329a29eface9de367b9604949534fdafecc6962c0db
ADD --checksum=sha256:4250e28a22302ce8692d3a0e8ec9d9dde54ec00d237cff4dfa9c1fbf79e472a8 \
    https://files.pythonhosted.org/packages/bb/1b/2168d6050e52ff1e6cefc61d600723870bf569cbf41d13db939c8cf97a16/pyarrow-20.0.0-cp312-cp312-manylinux_2_28_x86_64.whl /corpus/pyarrow.whl
RUN python3 -m zipfile -e /corpus/pyarrow.whl /usr/local/lib/python3.12/dist-packages && rm /corpus/pyarrow.whl
COPY generate.py /corpus/generate.py
ENTRYPOINT ["python3", "/corpus/generate.py", "/files"]
