#!/usr/bin/env python3
"""Packs Runtime/ into Top-<version>.unitypackage, which imports to Assets/Top.

A .unitypackage is a gzipped tar with one folder per asset, named by its GUID.
The GUIDs come from the .meta files, so an import updates an older one in place.
"""
import gzip
import io
import json
import pathlib
import re
import tarfile

root = pathlib.Path(__file__).resolve().parent.parent
version = json.loads((root / "package.json").read_text("utf-8"))["version"]


def add(tar, name, data):
    info = tarfile.TarInfo(name)
    info.size, info.mode = len(data), 0o644
    tar.addfile(info, io.BytesIO(data))


raw = io.BytesIO()
with tarfile.open(fileobj=raw, mode="w", format=tarfile.USTAR_FORMAT) as tar:
    metas = [(root / "Runtime.meta", "Assets/Top")]
    metas += [(m, "Assets/Top/" + m.name[:-5]) for m in sorted((root / "Runtime").glob("*.meta"))]
    for meta, pathname in metas:
        guid = re.search(r"^guid: ([0-9a-f]{32})$", meta.read_text("utf-8"), re.M).group(1)
        asset = meta.with_suffix("")
        if asset.is_file():
            add(tar, f"{guid}/asset", asset.read_bytes())
        add(tar, f"{guid}/asset.meta", meta.read_bytes())
        add(tar, f"{guid}/pathname", pathname.encode())

out = root / f"Top-{version}.unitypackage"
out.write_bytes(gzip.compress(raw.getvalue(), mtime=0))
print(out.name, out.stat().st_size, "bytes")
