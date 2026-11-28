"""Exercise both release triggers against a disposable Git history."""
from pathlib import Path
import subprocess
import tempfile
import unittest

from prepare import ZERO_SHA, prepare


class ReleaseHistoryTest(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        import os
        previous = Path.cwd()
        os.chdir(self.temp.name)
        self.addCleanup(os.chdir, previous)
        self.git("init", "-q", "-b", "main")
        self.git("config", "user.email", "test@example.test")
        self.git("config", "user.name", "Test")
        self.base = self.commit("Baseline")
        self.middle = self.commit("First change", "More context")
        self.head = self.commit("Second change")

    def git(self, *args):
        return subprocess.check_output(["git", *args], text=True).strip()

    def commit(self, subject, body=None):
        args = ["commit", "--allow-empty", "-qm", subject]
        self.git(*args, *(["-m", body] if body else []))
        return self.git("rev-parse", "HEAD")

    def tag_release(self, tag, head):
        self.git("tag", tag, head)
        self.git("update-ref", f"refs/remotes/origin/release-{tag}", head)

    def test_main_push_includes_full_range_and_message(self):
        payload = prepare(dict(ref="refs/heads/main", before=self.base, after=self.head))
        self.assertEqual(("prod", self.head, self.base), (payload["environment"], payload["version"], payload["previousHead"]))
        self.assertEqual([self.head, self.middle], [row["sha"] for row in payload["commits"]])
        self.assertEqual("First change\n\nMore context", payload["commits"][1]["message"])

    def test_uat_requires_both_refs_and_uses_previous_eligible_version(self):
        self.tag_release("v1.2.9", self.base)
        self.git("tag", "v1.2.10", self.middle)  # Unpaired tag.
        self.git("tag", "-am", "Annotated", "v1.2.11", self.head)
        tag = dict(ref="refs/tags/v1.2.11", before=ZERO_SHA, after=self.git("rev-parse", "v1.2.11"))
        self.assertIsNone(prepare(tag))
        self.git("update-ref", "refs/remotes/origin/release-v1.2.11", self.head)
        first = prepare(tag)
        second = prepare(dict(ref="refs/heads/release-v1.2.11", before=ZERO_SHA, after=self.head))
        self.assertEqual("uat", first["environment"])
        self.assertEqual(self.base, first["previousHead"])
        self.assertEqual(first["commits"], second["commits"])
        self.assertEqual([self.head, self.middle], [row["sha"] for row in first["commits"]])

    def test_branch_first_and_deletion_are_skipped(self):
        self.git("update-ref", "refs/remotes/origin/release-v1.2.11", self.head)
        self.assertIsNone(prepare(dict(ref="refs/heads/release-v1.2.11", before=ZERO_SHA, after=self.head)))
        self.assertIsNone(prepare(dict(ref="refs/tags/v1.2.11", before=self.head, after=ZERO_SHA, deleted=True)))


if __name__ == "__main__":
    unittest.main()
