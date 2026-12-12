# Copyright (c) 2026 DIVA XInput Bridge copyright holder.
# SPDX-License-Identifier: GPL-3.0-or-later
#
# This file is part of DIVA XInput Bridge.
# You may redistribute and/or modify this program under the GNU General
# Public License as published by the Free Software Foundation, either
# version 3 of the License, or (at your option) any later version.
# This program comes WITHOUT ANY WARRANTY. See LICENSE or
# <https://www.gnu.org/licenses/> for details.

"""Extract only the reviewed x64 native resource. Never load downloaded assemblies."""
import hashlib
import io
import struct
from pathlib import Path
from urllib.request import urlopen
from zipfile import ZipFile

PACKAGE = ("https://api.nuget.org/v3-flatcontainer/nefarius.vigem.client/"
           "1.21.256/nefarius.vigem.client.1.21.256.nupkg")
EXPECTED = "00303f99e1968d523fbd08a7c691d60d145b7335059ec593947841d124c10875"
DEST = Path(__file__).resolve().parents[1] / "out" / "ViGEmClient.dll"


def extract(package):
    # Embedded .NET resources have a little-endian byte count before their contents.
    # Look for the native PE signature, then compare the *entire* resource by hash.
    with ZipFile(package) as archive:
        for entry in archive.infolist():
            if not entry.filename.lower().startswith("lib/") or not entry.filename.lower().endswith(".dll"):
                continue
            data = archive.read(entry)
            offset = data.find(b"MZ", 4)
            while offset != -1:
                size = struct.unpack_from("<I", data, offset - 4)[0]
                if 0 < size <= len(data) - offset:
                    resource = data[offset:offset + size]
                    if hashlib.sha256(resource).hexdigest() == EXPECTED:
                        print(f"{entry.filename} -> ViGEmClient.dll x64 ({size} bytes) SHA-256 {EXPECTED}")
                        return resource
                offset = data.find(b"MZ", offset + 2)
    raise ValueError("Reviewed ViGEmClient x64 resource not found. No DLL was written.")


if __name__ == "__main__":
    with urlopen(PACKAGE, timeout=30) as response:
        client = extract(io.BytesIO(response.read()))
    DEST.parent.mkdir(exist_ok=True)
    if DEST.exists():
        if DEST.read_bytes() != client:
            raise FileExistsError("Existing out/ViGEmClient.dll differs. Use a clean build directory.")
    else:
        with DEST.open("xb") as output:
            output.write(client)
