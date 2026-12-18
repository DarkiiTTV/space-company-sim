"""
Packs Natural Earth data (public domain, https://www.naturalearthdata.com) into the small
binary files the game loads from Assets/SpaceCompany/Resources/SpaceCompanyData.

Usage:
    python3 Tools/pack_natural_earth.py <folder with the .geojson files>

Inputs (from github.com/nvkelso/natural-earth-vector, folder geojson/):
    ne_50m_admin_0_countries.geojson
    ne_50m_admin_0_boundary_lines_land.geojson
    ne_50m_populated_places_simple.geojson

Format (little-endian): magic (4 ASCII bytes), int32 count, then records. Strings are a uint16
byte length followed by UTF-8. Coordinates are int32 degrees x 100,000, latitude first.
The readers are in Assets/SpaceCompany/Core/World/WorldData.cs.
"""
import json
import os
import struct
import sys

SCALE = 100_000
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "SpaceCompany", "Resources", "SpaceCompanyData")
NAME_OVERRIDES = {"United States of America": "United States"}


def s(text):
    data = (text or "").encode("utf-8")
    return struct.pack("<H", len(data)) + data


def point(lon, lat):
    return struct.pack("<ii", round(lat * SCALE), round(lon * SCALE))


def code(value):
    return "" if value in (None, "-99", -99) else str(value)


def pack_countries(path):
    features = json.load(open(path, encoding="utf-8"))["features"]
    out = bytearray(b"SCC1" + struct.pack("<i", len(features)))
    total = 0
    for f in sorted(features, key=lambda f: f["properties"]["ADMIN"]):
        p = f["properties"]
        name = NAME_OVERRIDES.get(p["ADMIN"], p["ADMIN"])
        iso3 = code(p["ISO_A3_EH"]) or p["ADM0_A3"]
        iso2 = code(p["ISO_A2_EH"])
        sovereign = NAME_OVERRIDES.get(p["SOVEREIGNT"], p["SOVEREIGNT"])
        out += s(name) + s(iso3) + s(iso2) + s(sovereign) + s(p["CONTINENT"]) + s(p["SUBREGION"])
        out += struct.pack("<qq", int(p["POP_EST"] or 0), int(p["GDP_MD"] or 0))
        out += point(p["LABEL_X"], p["LABEL_Y"])
        g = f["geometry"]
        polygons = g["coordinates"] if g["type"] == "MultiPolygon" else [g["coordinates"]]
        rings = [ring for polygon in polygons for ring in polygon]
        out += struct.pack("<i", len(rings))
        for ring in rings:
            out += struct.pack("<i", len(ring))
            for lon, lat in ring:
                out += point(lon, lat)
            total += len(ring)
    print(f"countries: {len(features)}, {total} points, {len(out) / 1024:.0f} KB")
    return out


def pack_borders(path):
    features = json.load(open(path, encoding="utf-8"))["features"]
    lines = []
    for f in features:
        g = f["geometry"]
        lines += g["coordinates"] if g["type"] == "MultiLineString" else [g["coordinates"]]
    out = bytearray(b"SCB1" + struct.pack("<i", len(lines)))
    for line in lines:
        out += struct.pack("<i", len(line))
        for lon, lat in line:
            out += point(lon, lat)
    print(f"border lines: {len(lines)}, {sum(len(l) for l in lines)} points, {len(out) / 1024:.0f} KB")
    return out


def pack_cities(path):
    features = json.load(open(path, encoding="utf-8"))["features"]
    out = bytearray(b"SCT1" + struct.pack("<i", len(features)))
    for f in sorted(features, key=lambda f: -int(f["properties"]["pop_max"] or 0)):
        p = f["properties"]
        country = NAME_OVERRIDES.get(p["adm0name"], p["adm0name"])
        flags = (1 if p["adm0cap"] else 0) | (2 if p["megacity"] else 0)
        out += s(p["name"]) + s(country) + s(code(p["iso_a2"]))
        out += struct.pack("<iB", int(p["pop_max"] or 0), flags) + point(p["longitude"], p["latitude"])
    print(f"cities: {len(features)}, {len(out) / 1024:.0f} KB")
    return out


def main(folder):
    os.makedirs(OUT, exist_ok=True)
    jobs = {
        "countries.bytes": pack_countries(os.path.join(folder, "ne_50m_admin_0_countries.geojson")),
        "borders.bytes": pack_borders(os.path.join(folder, "ne_50m_admin_0_boundary_lines_land.geojson")),
        "cities.bytes": pack_cities(os.path.join(folder, "ne_50m_populated_places_simple.geojson")),
    }
    for name, data in jobs.items():
        with open(os.path.join(OUT, name), "wb") as fh:
            fh.write(data)


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else ".")
