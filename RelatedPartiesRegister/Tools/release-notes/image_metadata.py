"""Capture release metadata from the exact checkout used to build the image."""
import json
from pathlib import Path
import re
import subprocess
import sys

VERSION = re.compile(r"v[0-9]+\.[0-9]+\.[0-9]+")


def git(*args):
    return subprocess.check_output(["git", *args], text=True, encoding="utf-8", errors="replace")


def metadata(tag):
    head = git("rev-parse", "HEAD").strip()
    # Include the actual commit so a moved tag never overwrites history.
    version = f"{tag}+{head[:12]}" if VERSION.fullmatch(tag) and len(tag) <= 37 else head
    previous = None
    for other in git("tag", "--merged", head, "--sort=-version:refname", "--list", "v*").splitlines():
        if other == tag or not VERSION.fullmatch(other):
            continue
        candidate = git("rev-parse", f"refs/tags/{other}^{{commit}}").strip()
        if candidate != head:
            previous = candidate
            break
    history = git("log", "-z", "--topo-order", "--format=%H%x00%B",
                  f"{previous}..{head}" if previous else head, "--")
    fields = history.removesuffix("\0").split("\0") if history else []
    commits = [{"sha": fields[i], "message": fields[i + 1].rstrip("\n")}
               for i in range(0, len(fields), 2)]
    payload = dict(version=version, head=head, previousHead=previous, commits=commits)
    encoded = json.dumps(payload, ensure_ascii=False).encode("utf-8")
    if len(encoded) > 8 * 1024 * 1024 or len(commits) > 50000:
        raise ValueError("Release metadata exceeds supported limits")
    return encoded


if __name__ == "__main__":
    Path(sys.argv[2]).write_bytes(metadata(sys.argv[1]))
