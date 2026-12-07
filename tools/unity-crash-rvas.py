#!/usr/bin/env python3
"""Convert crash addresses using the recorded module base and the matching UnityPlayer PE image."""

import argparse
from bisect import bisect_right
from pathlib import Path
import struct


def inspect_pe(path):
    data = path.read_bytes()
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe:pe + 4] != b"PE\0\0":
        raise ValueError("File is not a PE image")
    machine, count, *_ = struct.unpack_from("<HHIIIHH", data, pe + 4)
    optional_size = struct.unpack_from("<H", data, pe + 20)[0]
    optional = pe + 24
    if machine != 0x8664 or struct.unpack_from("<H", data, optional)[0] != 0x20B:
        raise ValueError("Expected an AMD64 PE32+ image")
    image_size = struct.unpack_from("<I", data, optional + 56)[0]
    table_rva, table_size = struct.unpack_from("<II", data, optional + 112 + 8 * 3)
    sections = optional + optional_size
    for i in range(count):
        virtual_size, rva, raw_size, file_offset = struct.unpack_from("<IIII", data, sections + i * 40 + 8)
        if rva <= table_rva < rva + max(virtual_size, raw_size):
            start = file_offset + table_rva - rva
            if table_size % 12 or start + table_size > len(data):
                raise ValueError("Invalid AMD64 exception table")
            functions = sorted((begin, end) for begin, end, _ in
                               struct.iter_unpack("<III", data[start:start + table_size]) if begin < end)
            return image_size, functions
    raise ValueError("PE exception table unavailable")


def hex_address(value):
    return int(value, 16)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("unity_player", type=Path)
    parser.add_argument("--base", required=True, type=hex_address, help="Actual UnityPlayer.dll load base from that crashed process")
    parser.add_argument("addresses", nargs="+", type=hex_address)
    args = parser.parse_args()
    try:
        image_size, functions = inspect_pe(args.unity_player)
    except (OSError, ValueError, struct.error) as error:
        parser.error(str(error))
    starts = [begin for begin, _ in functions]
    print("absolute,rva,unwind_entry")
    for address in args.addresses:
        rva = address - args.base
        if not 0 <= rva < image_size:
            print(f"0x{address:X},outside_image,unavailable")
            continue
        index = bisect_right(starts, rva) - 1
        entry = "unavailable"
        if index >= 0:
            begin, end = functions[index]
            if begin <= rva < end:
                entry = f"0x{begin:X}+0x{rva - begin:X}"
        print(f"0x{address:X},0x{rva:X},{entry}")


if __name__ == "__main__":
    main()
