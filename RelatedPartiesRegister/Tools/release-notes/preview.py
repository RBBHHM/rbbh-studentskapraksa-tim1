"""Build isolated example payloads using the same release collector as production."""
import json
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory

from prepare import ZERO_SHA, prepare, write_summary


def git(*args):
    return subprocess.check_output(["git", *args], text=True).strip()


def commit(subject, body):
    git("commit", "--allow-empty", "-qm", subject, "-m", body)
    return git("rev-parse", "HEAD")


def generate(output):
    original = Path.cwd()
    with TemporaryDirectory() as sandbox:
        os.chdir(sandbox)
        try:
            git("init", "-q", "-b", "development")
            git("config", "user.name", "Release preview")
            git("config", "user.email", "release-preview@example.test")
            base = commit("Previous release", "Synthetic baseline")
            commit("Show codebooks for readers", "Check an explicit codebook grant without administration access.")
            head = commit("Filter relationships by expiry date", "Show the nearest expiry first.")
            git("tag", "uat-v0.0.1", base)
            git("tag", "v0.0.2", head)
            git("update-ref", "refs/remotes/origin/release-v0.0.2", head)
            for name, ref, before in [
                ("development", "refs/heads/development", base),
                ("uat", "refs/tags/v0.0.2", ZERO_SHA),
                ("prod", "refs/heads/main", base),
            ]:
                payload = prepare(dict(ref=ref, before=before, after=head))
                if payload is not None:
                    (output / f"{name}.json").write_text(json.dumps(payload, ensure_ascii=False), encoding="utf-8")
                summary = output / f"{name}.md"
                summary.write_text("", encoding="utf-8")
                write_summary(payload, summary)
            assert not (output / "development.json").exists()
            assert all((output / f"{name}.json").is_file() for name in ("uat", "prod"))
        finally:
            os.chdir(original)


if __name__ == "__main__":
    directory = Path(sys.argv[1]).resolve()
    directory.mkdir(parents=True, exist_ok=True)
    generate(directory)
