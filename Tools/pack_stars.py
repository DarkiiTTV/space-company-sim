"""
Packs the Yale Bright Star Catalogue (5th revised edition, Hoffleit & Warren 1991) into the small
binary file the game loads from Assets/SpaceCompany/Resources/SpaceCompanyData/stars.bytes.

Usage:
    python3 Tools/pack_stars.py <bsc5-short.json>

Input: bsc5-short.json from github.com/brettonw/YaleBrightStarCatalog (MIT licensed conversion of
the catalogue, which is freely distributed by the CDS and NASA's HEASARC). About 9,100 stars down
to magnitude 6.5: every star you can see with the naked eye.

Format (little-endian): magic "STAR", int32 count, then per star: int32 right ascension and
int32 declination (degrees x 100,000), int16 visual magnitude x 100, uint16 colour temperature
in kelvin, and the proper name (uint16 byte length + UTF-8, empty for most stars).
The reader is in Assets/SpaceCompany/Core/Sky/StarCatalog.cs.
"""
import json
import os
import re
import struct
import sys

SCALE = 100_000
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "SpaceCompany", "Resources", "SpaceCompanyData", "stars.bytes")


def ra_degrees(text):
    h, m, s = re.match(r"(\d+)h\s*(\d+)m\s*([\d.]+)s", text).groups()
    return (int(h) + int(m) / 60 + float(s) / 3600) * 15


def dec_degrees(text):
    sign, d, m, s = re.match(r"([+-])(\d+)\D+(\d+)\D+([\d.]+)", text).groups()
    value = int(d) + int(m) / 60 + float(s) / 3600
    return -value if sign == "-" else value


def name_bytes(text):
    data = (text or "").encode("utf-8")
    return struct.pack("<H", len(data)) + data


def main(path):
    with open(path, encoding="utf-8") as f:
        stars = json.load(f)
    records = []
    for star in stars:
        if "RA" not in star or "Dec" not in star or "V" not in star:
            continue
        kelvin = int(float(star.get("K", "5800")))
        records.append(struct.pack("<iihH",
                                   round(ra_degrees(star["RA"]) * SCALE),
                                   round(dec_degrees(star["Dec"]) * SCALE),
                                   round(float(star["V"]) * 100),
                                   max(1000, min(60000, kelvin)))
                       + name_bytes(star.get("N", "")))
    with open(OUT, "wb") as f:
        f.write(b"STAR")
        f.write(struct.pack("<i", len(records)))
        for record in records:
            f.write(record)
    print(f"{len(records)} stars -> {os.path.normpath(OUT)} ({os.path.getsize(OUT):,} bytes)")


if __name__ == "__main__":
    main(sys.argv[1])
