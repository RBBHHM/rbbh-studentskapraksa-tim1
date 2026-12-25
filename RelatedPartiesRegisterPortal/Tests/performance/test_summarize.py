import csv
import json
import os
import re
from pathlib import Path
import tempfile
import unittest
from contextlib import redirect_stdout
from io import StringIO
from unittest.mock import patch

from summarize import CATALOG, METRICS, diagnostics, escape, largest_requests, summarize


class ReportTests(unittest.TestCase):
    origin = "http://127.0.0.1:5273"

    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.output = Path(temporary.name)
        self.report = {
            "finalDisplayedUrl": self.origin + "/app",
            "categories": {name: {"score": 1, "auditRefs": []}
                           for name in ("performance", "accessibility", "best-practices")},
            "audits": {key: {"numericValue": 0} for key in METRICS.values()},
        }
        self.report["audits"]["total-byte-weight"] = {"numericValue": 2048}
        self.report["audits"]["network-requests"] = {"details": {"items": []}}

    def run_report(self, route="dashboard:/app", device="mobile", save=True, dataset="default"):
        name, _ = route.split(":", 1)
        if save:
            (self.output / f"{name}-{device}.report.json").write_text(json.dumps(self.report))
        with patch.dict(os.environ, {"LIGHTHOUSE_DATASET": dataset}), redirect_stdout(StringIO()):
            status = summarize(device, self.output, self.origin, [route])
        return status, (self.output / f"summary-{device}.md").read_text(encoding="utf-8")

    def test_catalog_covers_unique_app_routes(self):
        catalog = json.loads(CATALOG.read_text())
        paths = [item["path"] for item in catalog.values()]
        self.assertEqual(len(paths), len(set(paths)))
        pages = CATALOG.parents[2] / "Components" / "Pages"
        declared = {route for page in pages.glob("*.razor")
                    for route in re.findall(r'^@page "(/app(?:/[^"]*)?)"$', page.read_text(), re.MULTILINE)}
        self.assertEqual(declared, set(paths))

    def test_exports_measurements_and_diagnostic_links(self):
        self.report["audits"]["largest-contentful-paint"]["numericValue"] = 1234.5
        status, summary = self.run_report()
        with (self.output / "metrics-mobile.csv").open() as stream:
            row, = list(csv.DictReader(stream))
        self.assertEqual(0, status)
        self.assertEqual("1234", row["LCP ms"])
        self.assertEqual("Pass", row["Budget"])
        self.assertIn("TTFB ms", summary)
        self.assertIn("dashboard-mobile.report.html", (self.output / "diagnostics-mobile.md").read_text())

    def test_budget_failures_identify_individual_metrics(self):
        self.report["categories"]["performance"]["score"] = 0.89
        self.report["categories"]["accessibility"]["score"] = 0.94
        self.report["audits"]["cumulative-layout-shift"]["numericValue"] = 0.12
        status, summary = self.run_report(device="desktop")
        self.assertEqual(1, status)
        for failure in ("performance 89", "accessibility 94", "CLS 0.12"):
            self.assertIn(failure, summary)

    def test_populated_runs_measure_without_default_dataset_budgets(self):
        self.report["categories"]["performance"]["score"] = 0.5
        status, summary = self.run_report(dataset="populated")
        self.assertEqual(0, status)
        self.assertIn("Review", summary)

    def test_wrong_route_missing_output_and_runtime_error_fail(self):
        for scenario, save in (("redirect", True), ("missing", False), ("runtime", True)):
            with self.subTest(scenario=scenario):
                (self.output / "dashboard-mobile.report.json").unlink(missing_ok=True)
                self.report["finalDisplayedUrl"] = self.origin + ("/login" if scenario == "redirect" else "/app")
                self.report["runtimeError"] = {"code": "test"} if scenario == "runtime" else None
                status, summary = self.run_report(save=save)
                self.assertEqual(1, status)
                self.assertIn("Audit failures", summary)

    def test_unmeasured_optional_metric_is_not_reported_as_zero(self):
        del self.report["audits"]["server-response-time"]
        status, summary = self.run_report()
        self.assertEqual(0, status)
        self.assertIn("—", summary)

    def test_resource_diagnostics_keep_only_largest_and_drop_url_queries(self):
        items = [{"url": self.origin + f"/file-{i}?token=fixture", "resourceType": "Script", "transferSize": i * 1024}
                 for i in range(7)]
        rows = largest_requests(items, self.origin)
        self.assertEqual(5, len(rows))
        self.assertEqual(("/file-6", "Script", 6.0), rows[0])
        self.assertNotIn("token", repr(rows))

    def test_diagnostics_prioritize_lower_scores_and_skip_non_scored_audits(self):
        audits = {"bad": {"score": 0.2, "title": "Render blocking", "details": {"overallSavingsMs": 160}},
                  "medium": {"score": 0.7, "title": "Unused CSS", "displayValue": "20 KiB"},
                  "info": {"score": None}, "pass": {"score": 1}}
        self.report["audits"].update(audits)
        self.report["categories"]["performance"]["auditRefs"] = [{"id": key} for key in reversed(audits)]
        self.assertEqual([(20, "Render blocking", "Estimated savings 160 ms"), (70, "Unused CSS", "20 KiB")],
                         diagnostics(self.report)["performance"])

    def test_markdown_escapes_table_breaks_and_markup(self):
        self.assertEqual(r"a\|b \<tag\>", escape("a|b\n<tag>"))


if __name__ == "__main__":
    unittest.main()
