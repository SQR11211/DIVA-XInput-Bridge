# Copyright (c) 2026 DIVA XInput Bridge copyright holder.
# SPDX-License-Identifier: GPL-3.0-or-later
#
# This file is part of DIVA XInput Bridge.
# You may redistribute and/or modify this program under the GNU General
# Public License as published by the Free Software Foundation, either
# version 3 of the License, or (at your option) any later version.
# This program comes WITHOUT ANY WARRANTY. See LICENSE or
# <https://www.gnu.org/licenses/> for details.

"""Build an allowlisted source ZIP alongside the verified Portable archive."""
import argparse
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from urllib.request import urlopen
from zipfile import ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "out"
BASE = "DIVA-XInput-Bridge-v1.0.0"
REV = "7e471cbfeaef6d06d01b66c33b6811e071e62866"
# Preserve upstream bytes, including the legacy single-byte encoding of Client.h.
NATIVE_HASH = "ad804985fe6471ba6ffe8cc4670e63bab6ac923ac58001fd34170895140a5ede"
NATIVE = """CMakeLists.txt
LICENSE
ViGEmClient.sln
appveyor.yml
include/ViGEm/Client.h
include/ViGEm/Common.h
include/ViGEm/Util.h
include/ViGEm/km/BusShared.h
src/Internal.h
src/ViGEmClient.cpp
src/ViGEmClient.rc
src/ViGEmClient.vcxproj
src/ViGEmClient.vcxproj.filters
src/resource.h""".splitlines()
PROJECT = """.gitattributes
.github/ISSUE_TEMPLATE/bug.yml
.github/ISSUE_TEMPLATE/compatibility.yml
.github/ISSUE_TEMPLATE/feature.yml
.github/ISSUE_TEMPLATE/performance.yml
.github/workflows/build.yml
.gitignore
CHANGELOG.md
LICENSE
README.md
STATUS.md
THIRD_PARTY_NOTICES.txt
build.cmd
build.ps1
package.ps1
restore-client.py
source-package.py
src/Bridge.cs
src/Hid.cs
src/Input.cs
src/MainForm.cs
src/PadView.cs
src/Program.cs
src/SessionReports.cs
src/StockSlider.cs
src/ViGEm.cs
tests/Tests.cs
tests/UiProfile.cs
tests/Verify.cs
tests/profile.ps1
verify.cmd""".splitlines()


def read_native(folder):
    if folder:
        files = {p: (folder / p).read_bytes() for p in NATIVE}
    else:
        url = "https://codeload.github.com/nefarius/ViGEmClient/zip/" + REV
        with urlopen(url, timeout=60) as response, ZipFile(BytesIO(response.read())) as archive:
            files = {p: archive.read("ViGEmClient-" + REV + "/" + p) for p in NATIVE}
    digest = sha256()
    for name, data in files.items():
        files[name] = data.replace(b"\r\n", b"\n")
        digest.update(name.encode() + b"\0" + sha256(files[name]).digest())
    if digest.hexdigest() != NATIVE_HASH:
        raise ValueError("Unexpected ViGEmClient source tree: " + digest.hexdigest())
    return {"third_party/ViGEmClient/" + p: data for p, data in files.items()}


def check_portable(project):
    path = OUT / (BASE + "-win-x64.zip")
    checksum = sha256(path.read_bytes()).hexdigest() + "  " + path.name
    if Path(str(path) + ".sha256").read_text("ascii").strip() != checksum:
        raise ValueError("Portable checksum mismatch")
    entries = {p: project[p].decode("utf-8-sig").encode("utf-8") for p in ("README.md", "LICENSE", "CHANGELOG.md", "THIRD_PARTY_NOTICES.txt")}
    entries["XInputBridge.exe"] = (OUT / "XInputBridge.exe").read_bytes()
    with ZipFile(path) as archive:
        if sorted(archive.namelist()) != sorted([*entries, "ViGEmClient.dll"]):
            raise ValueError("Portable file list mismatch")
        for name, data in entries.items():
            if archive.read(name) != data:
                raise ValueError("Portable mismatch: " + name)
        if sha256(archive.read("ViGEmClient.dll")).hexdigest() != (
                "00303f99e1968d523fbd08a7c691d60d145b7335059ec593947841d124c10875"):
            raise ValueError("Native DLL mismatch")


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--native", type=Path, help="Use a local ViGEmClient source directory")
    args = cli.parse_args()
    files = {}
    for name in PROJECT:
        data = (ROOT / name).read_bytes().replace(b"\r\n", b"\n")
        files[name] = data.replace(b"\n", b"\r\n") if name.endswith(".cmd") else data
    if sha256(files["LICENSE"]).hexdigest() != (
            "3972dc9744f6499f0f9b2dbf76696f2ae7ad8af9b23dde66d6af86c9dfb36986"):
        raise ValueError("GPLv3 text mismatch")
    check_portable(files)
    bundled = ROOT / "third_party" / "ViGEmClient"
    files.update(read_native(args.native or (bundled if bundled.is_dir() else None)))
    path = OUT / (BASE + "-source.zip")
    # Stored entries make the result independent of the compression library.
    with ZipFile(path, "w") as archive:
        for name in sorted(files):
            entry = ZipInfo(BASE + "/" + name, (2000, 1, 1, 0, 0, 0))
            entry.create_system = 0
            entry.external_attr = 0x20
            archive.writestr(entry, files[name])
    with ZipFile(path) as archive:
        if archive.testzip() or len(archive.infolist()) != len(files):
            raise ValueError("Source ZIP integrity check failed")
    digest = sha256(path.read_bytes()).hexdigest()
    Path(str(path) + ".sha256").write_bytes((digest + "  " + path.name + "\r\n").encode("ascii"))
    print(path.name, digest)


if __name__ == "__main__":
    main()
