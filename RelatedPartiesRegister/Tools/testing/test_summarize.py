import json
from pathlib import Path
import tempfile
import unittest

from summarize import browser, dotnet


class TestResultSummaryTests(unittest.TestCase):
    def test_trx_preserves_passing_failure_and_skip_counts(self):
        content = '''<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
          <TestDefinitions><UnitTest><TestMethod codeBase="/tests/Sample.dll" /></UnitTest></TestDefinitions>
          <Results><UnitTestResult outcome="Passed" /><UnitTestResult outcome="Passed" /><UnitTestResult outcome="Failed" />
          <UnitTestResult outcome="NotExecuted" /><UnitTestResult outcome="NotExecuted" /></Results>
          <ResultSummary><Counters total="5" passed="2" failed="1" notExecuted="0" /></ResultSummary>
          </TestRun>'''
        with tempfile.TemporaryDirectory() as temp:
            directory = Path(temp)
            (directory / "run.trx").write_text(content)
            attachments = directory / "run" / "In" / "runner"
            attachments.mkdir(parents=True)
            (attachments / "coverage.cobertura.xml").write_text('<coverage line-rate="0.5" branch-rate="0.25" />')
            lines = dotnet(directory)
        self.assertIn("| Sample | 2 | 1 | 2 | 5 | 50.0% | 25.0% |", lines)

    def test_browser_summary_counts_nested_cases_and_retries_once(self):
        tests = [{"status": value, "results": [{}, {}]} for value in ["expected", "unexpected", "skipped", "flaky"]]
        report = {"suites": [{"suites": [{"specs": [{"tests": tests}]}]}], "stats": {"duration": 1500}}
        with tempfile.TemporaryDirectory() as temp:
            file = Path(temp) / "results.json"
            file.write_text(json.dumps(report))
            self.assertIn("| 1 | 1 | 1 | 1 | 1.5 |", browser(file))

    def test_browser_summary_reports_missing_artifact(self):
        with tempfile.TemporaryDirectory() as temp:
            self.assertEqual(["No Playwright JSON report was generated."], browser(Path(temp) / "missing.json"))
