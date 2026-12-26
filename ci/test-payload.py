"""Exercise comparison only. This fixture is never sent to SignPath."""
import runpy
import struct
from pathlib import Path

verify = runpy.run_path("ci/check-payload.py")["verify"]
original = Path("portable/PanPocket.exe").read_bytes()
fixture = bytearray(original)
pe = struct.unpack_from("<I", original, 60)[0]
struct.pack_into("<II", fixture, pe + 24 + 112 + 32, len(fixture), 8)
fixture.extend(bytes(8))
verify(original, fixture)
modified = fixture.copy()
modified[1024] ^= 1
for bad in [original, modified, fixture[:-1], fixture + bytes(1)]:
    try:
        verify(original, bad)
    except ValueError:
        continue
    raise ValueError("Unexpected payload accepted")
print("PE comparison tests passed")
