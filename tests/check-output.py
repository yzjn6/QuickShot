import io
import pathlib
import struct
import subprocess
import zlib

exe = pathlib.Path(__file__).resolve().parent.parent / "_local_" / "OutputTest.exe"
def run(*args):
    return subprocess.run([str(exe), *args], check=True, capture_output=True, timeout=10).stdout

assert run("cancel") == b""
data = io.BytesIO(run())
assert data.read(8) == b"\x89PNG\r\n\x1a\n"
pixels = bytearray()
while True:
    size, kind = struct.unpack(">I4s", data.read(8))
    body = data.read(size)
    assert zlib.crc32(kind + body) == struct.unpack(">I", data.read(4))[0]
    if kind == b"IHDR":
        assert struct.unpack(">II", body[:8]) == (80, 50)
    if kind == b"IDAT":
        pixels.extend(body)
    if kind == b"IEND":
        break
assert not data.read()
assert zlib.decompress(pixels)[1:4] == bytes([100, 149, 237])
print("stdout: cancel empty, PNG 80x50, CRC and pixel ok")
