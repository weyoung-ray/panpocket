"""Require byte identity except for the PE checksum, security directory and signature."""
import struct
import sys
from pathlib import Path


def verify(before, after):
    def check(condition):
        if not condition:
            raise ValueError("Unexpected change in signed executable")

    pe = struct.unpack_from("<I", before, 60)[0]
    check(before[:2] == b"MZ" and before[pe:pe + 4] == b"PE\0\0")
    opt = pe + 24
    check(struct.unpack_from("<H", before, opt)[0] == 0x20B)
    checksum = opt + 64
    security = opt + 112 + 8 * 4
    check(before[security:security + 8] == bytes(8))
    offset, size = struct.unpack_from("<II", after, security)
    check(offset == (len(before) + 7) // 8 * 8 and size >= 8 and offset + size == len(after))
    check(after[len(before):offset] == bytes(offset - len(before)))
    restored = bytearray(after[:len(before)])
    for pos, length in ((checksum, 4), (security, 8)):
        restored[pos:pos + length] = before[pos:pos + length]
    check(before == restored)


if __name__ == "__main__":
    verify(*(Path(p).read_bytes() for p in sys.argv[1:]))
