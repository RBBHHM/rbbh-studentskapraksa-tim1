"""Prepare release notes for the API commit selected for deployment."""
import argparse
import json
from datetime import datetime, timezone
from pathlib import Path

from prepare import VERSION, ancestor, git, prepare, resolve


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("environment", choices=("UAT", "PROD"))
    parser.add_argument("head")
    parser.add_argument("before")
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.unlink(missing_ok=True)
    head = resolve(args.head)
    before = resolve(args.before) if args.before else None
    if head != args.head or (args.before and before != args.before):
        raise ValueError("Deployment commit is missing from Git history")
    if before and head != before and ancestor(head, before):
        print("Rollback selected. Keeping the existing release history.")
        return
    if args.environment == "UAT":
        versions = []
        for tag in git("tag", "--points-at", head).splitlines():
            if VERSION.fullmatch(tag):
                branch = resolve("refs/remotes/origin/release-" + tag)
                if branch and ancestor(head, branch):
                    versions.append(tag)
        if not versions:
            print("No UAT note for this commit. A matching release branch and version tag are required.")
            return
        if len(versions) != 1:
            raise ValueError("More than one UAT version tag points at the deployment commit")
        ref = "refs/tags/" + versions[0]
    else:
        ref = "refs/heads/main"
    payload = prepare({"ref": ref, "after": head, "before": before or "0" * 40,
                       "repository": {"pushed_at": datetime.now(timezone.utc).isoformat()}})
    if payload is None:
        raise ValueError("The selected deployment could not be resolved to a release")
    args.output.write_text(json.dumps(payload, ensure_ascii=False), encoding="utf-8")


if __name__ == "__main__":
    main()
