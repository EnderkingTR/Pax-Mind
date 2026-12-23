"""Fetches the Windows export template of Godot into tools/package/templates/ (37 MB of the 1.2 GB package).

Usage (from the project root):  tools/mapgen/.venv/Scripts/python.exe tools/package/template.py
Only the one file the package needs is read out of the official zip; its checksum there is verified.
"""
import io
import urllib.request
import zipfile
from pathlib import Path

VERSION = "4.8-stable"
URL = f"https://github.com/godotengine/godot/releases/download/{VERSION}/Godot_v{VERSION}_mono_export_templates.tpz"
FILE = "windows_release_x86_64.exe"
OUT = Path(__file__).resolve().parent / "templates" / FILE


class Remote(io.RawIOBase):
    """A file on a server that answers range requests."""

    def __init__(self, url: str):
        with urllib.request.urlopen(urllib.request.Request(url, method="HEAD")) as r:
            self.url, self.size = r.url, int(r.headers["Content-Length"])
        self.at = 0

    def seekable(self):
        return True

    def readable(self):
        return True

    def tell(self):
        return self.at

    def seek(self, offset, whence=0):
        self.at = (0, self.at, self.size)[whence] + offset
        return self.at

    def readinto(self, buffer):
        n = min(len(buffer), self.size - self.at)
        if n <= 0:
            return 0
        with urllib.request.urlopen(urllib.request.Request(self.url, headers={"Range": f"bytes={self.at}-{self.at + n - 1}"})) as r:
            if r.status != 206:
                raise OSError(f"no range answer: {r.status}")
            data = r.read()
        buffer[: len(data)] = data
        self.at += len(data)
        return len(data)


if __name__ == "__main__":
    if OUT.exists():
        raise SystemExit(f"already there: {OUT}")
    with zipfile.ZipFile(io.BufferedReader(Remote(URL), 8 << 20)) as z:
        data = z.read(f"templates/{FILE}")  # zipfile checks the CRC
    OUT.parent.mkdir(exist_ok=True)
    OUT.write_bytes(data)
    print(f"wrote {OUT} ({len(data) / 1e6:.0f} MB)")
