"""Build the release event from immutable Git refs and the GitHub push payload."""
import argparse
from datetime import datetime, timezone
import json
from pathlib import Path
import re
import subprocess

SHA = re.compile(r"[0-9a-f]{40}")
VERSION = re.compile(r"v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)")
BRANCH = "refs/heads/release-"
TAG = "refs/tags/"
ZERO_SHA = "0" * 40


def git(*args):
    return subprocess.check_output(["git", *args], text=True, encoding="utf-8", errors="replace")


def resolve(ref):
    result = subprocess.run(["git", "rev-parse", "--verify", "--quiet", f"{ref}^{{commit}}"],
                            capture_output=True, text=True)
    return result.stdout.strip() if result.returncode == 0 else None


def ancestor(before, after):
    result = subprocess.run(["git", "merge-base", "--is-ancestor", before, after], check=False)
    if result.returncode > 1:
        raise RuntimeError(f"Could not compare {before} and {after}")
    return result.returncode == 0


def previous_uat(version, head):
    target = tuple(map(int, VERSION.fullmatch(version).groups()))
    candidates = []
    for tag in git("tag", "--list", "v*", "uat-v*").splitlines():
        match = VERSION.fullmatch(tag.removeprefix("uat-"))
        if match:
            number = tuple(map(int, match.groups()))
            if number < target:
                candidates.append((number, tag))
    for _, tag in sorted(candidates, reverse=True):
        previous = resolve(TAG + tag)
        if not previous:
            continue
        if not tag.startswith("uat-"):
            branch = resolve("refs/remotes/origin/release-" + tag)
            if not branch or not ancestor(previous, branch):
                continue
        if ancestor(previous, head):
            return previous
    return None


def release_range(event):
    ref, after = event["ref"], event["after"]
    if event.get("deleted") or after == ZERO_SHA:
        return None
    if not SHA.fullmatch(after):
        raise ValueError("Invalid push SHA")

    if ref == "refs/heads/main":
        before = event["before"]
        if not SHA.fullmatch(before):
            raise ValueError("Invalid previous SHA")
        if before != ZERO_SHA and resolve(before) is None:
            subprocess.run(["git", "fetch", "--no-tags", "origin", before], check=True)
        return "prod", after, None if before == ZERO_SHA else before, after

    is_branch = ref.startswith(BRANCH)
    version = ref.removeprefix(BRANCH if is_branch else TAG)
    if not (is_branch or ref.startswith(TAG)) or not VERSION.fullmatch(version):
        return None

    head = resolve(TAG + version)
    branch_head = resolve("refs/remotes/origin/release-" + version)
    if head is None or branch_head is None:
        return None
    if (is_branch and not ancestor(head, after)) or (not is_branch and resolve(after) != head):
        return None
    if not ancestor(head, branch_head):
        return None
    return "uat", version, previous_uat(version, head), head


def push_timestamp(event):
    value = event.get("repository", {}).get("pushed_at")
    if isinstance(value, (int, float)):
        return datetime.fromtimestamp(value, timezone.utc).isoformat()
    if isinstance(value, str):
        parsed = datetime.fromisoformat(value)
        return parsed.isoformat() if parsed.tzinfo else parsed.replace(tzinfo=timezone.utc).isoformat()
    return datetime.now(timezone.utc).isoformat()


def prepare(event):
    release = release_range(event)
    if release is None:
        return None
    environment, version, before, head = release
    history = git("log", "-z", "--topo-order", "--format=%H%x00%B", f"{before}..{head}" if before else head, "--")
    fields = history.removesuffix("\0").split("\0") if history else []
    commits = [{"sha": fields[index], "message": fields[index + 1].rstrip("\n")}
               for index in range(0, len(fields), 2)]
    return dict(environment=environment, version=version, head=head, previousHead=before,
                createdAt=push_timestamp(event), commits=commits)


def write_summary(payload, output):
    with output.open("a", encoding="utf-8") as summary:
        if payload is None:
            summary.write("No release event. UAT requires the matching release branch and version tag.\n")
            return
        environment, version = payload["environment"].upper(), payload["version"]
        summary.write(f"## {environment} `{version}`\n\n")
        summary.write(f"Commits included: **{len(payload['commits'])}**\n\n")
        summary.write(f"Range: `{payload['previousHead'] or 'first release'}` → `{payload['head']}`\n\n")
        for commit in payload["commits"][:100]:
            subject = commit["message"].partition("\n")[0].replace("`", "'")[:250]
            summary.write(f"- `{commit['sha'][:12]} {subject}`\n")
        if len(payload["commits"]) > 100:
            summary.write("\nThe release artifact contains all commits and full messages.\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("event", type=Path)
    parser.add_argument("payload", type=Path)
    parser.add_argument("summary", type=Path)
    args = parser.parse_args()
    payload = prepare(json.loads(args.event.read_text()))
    if payload is not None:
        args.payload.write_text(json.dumps(payload, ensure_ascii=False), encoding="utf-8")
    write_summary(payload, args.summary)


if __name__ == "__main__":
    main()
