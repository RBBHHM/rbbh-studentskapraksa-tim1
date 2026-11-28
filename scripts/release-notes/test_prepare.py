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

    def test_first_prod_push_preserves_unicode_and_initial_history(self):
        head = self.commit("Šifrarnici i fizička lica", "Izmjena pretrage")
        event = dict(ref="refs/heads/main", before=ZERO_SHA, after=head,
                     repository={"pushed_at": "2026-11-28T21:00:00+01:00"})
        payload = prepare(event)
        self.assertIsNone(payload["previousHead"])
        self.assertEqual("2026-11-28T21:00:00+01:00", payload["createdAt"])
        self.assertEqual([head, self.head, self.middle, self.base], [row["sha"] for row in payload["commits"]])
        self.assertEqual("Šifrarnici i fizička lica\n\nIzmjena pretrage", payload["commits"][0]["message"])

    def test_normal_branch_and_malformed_version_never_publish(self):
        for ref in ("refs/heads/feature/report", "refs/heads/release-v1.2", "refs/tags/v1.02.3"):
            with self.subTest(ref=ref):
                self.assertIsNone(prepare(dict(ref=ref, before=self.base, after=self.head)))

    def test_legacy_tag_can_be_used_as_a_previous_uat_version(self):
        self.git("tag", "uat-v1.2.0", self.middle)
        self.tag_release("v1.2.1", self.head)
        payload = prepare(dict(ref="refs/tags/v1.2.1", before=ZERO_SHA, after=self.head))
        self.assertEqual(self.middle, payload["previousHead"])
        self.assertEqual([self.head], [row["sha"] for row in payload["commits"]])

    def test_uat_rejects_a_tag_outside_the_matching_release_branch(self):
        self.git("tag", "v1.2.0", self.head)
        self.git("update-ref", "refs/remotes/origin/release-v1.2.0", self.middle)
        self.assertIsNone(prepare(dict(ref="refs/tags/v1.2.0", before=ZERO_SHA, after=self.head)))

    def test_prod_range_includes_the_merge_commit_and_its_branch(self):
        self.git("switch", "-qc", "feature", self.base)
        feature = self.commit("Feature branch change")
        self.git("switch", "-q", "main")
        self.git("merge", "--no-ff", "-qm", "Merge feature", feature)
        merge = self.git("rev-parse", "HEAD")
        payload = prepare(dict(ref="refs/heads/main", before=self.head, after=merge))
        self.assertEqual({merge, feature}, {row["sha"] for row in payload["commits"]})


if __name__ == "__main__":
    unittest.main()
