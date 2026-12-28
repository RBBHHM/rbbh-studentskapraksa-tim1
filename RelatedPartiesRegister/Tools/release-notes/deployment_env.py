"""Encode metadata for the API pod's existing Deployment environment."""
import base64
import gzip
from pathlib import Path
import sys


def main():
    source, output = map(Path, sys.argv[1:])
    payload = b""
    if source.exists():
        raw = source.read_bytes()
        encoded = base64.b64encode(gzip.compress(raw, mtime=0))
        # Keep the variable below Linux argument limits and leave room in the Deployment.
        if len(raw) <= 8 * 1024 * 1024 and len(encoded) <= 96 * 1024:
            payload = encoded
        else:
            print("::warning::Release metadata exceeds the Deployment size limit. The API will deploy without registering this release.")
    output.write_bytes(payload)


if __name__ == "__main__":
    main()
