"""Summarize CI test outcomes without copying potentially sensitive failure messages."""
import argparse
from collections import Counter
import json
from pathlib import Path
import xml.etree.ElementTree as ET


def dotnet(directory):
    lines = ["| Test assembly | Passed | Failed | Skipped | Total | Lines covered | Branches covered |",
             "|---|---:|---:|---:|---:|---:|---:|"]
    for report in sorted(directory.glob("*.trx")):
        root = ET.parse(report).getroot()
        namespace = {"trx": root.tag.split("}")[0][1:]}
        method = root.find("trx:TestDefinitions/trx:UnitTest/trx:TestMethod", namespace)
        suite = Path(method.get("codeBase")).stem if method is not None else report.stem
        outcomes = Counter(item.get("outcome") for item in root.findall("trx:Results/trx:UnitTestResult", namespace))
        passed, skipped = outcomes["Passed"], outcomes["NotExecuted"]
        total = outcomes.total()
        coverage = next((directory / report.stem / "In").rglob("coverage.cobertura.xml"), None)
        rates = ["—", "—"]
        if coverage is not None:
            metrics = ET.parse(coverage).getroot()
            rates = [f"{float(metrics.get(key, 0)):.1%}" for key in ("line-rate", "branch-rate")]
        lines.append("| " + " | ".join(map(str, [suite, passed, total - passed - skipped, skipped, total, *rates])) + " |")
    return lines if len(lines) > 2 else ["No .NET TRX report was generated."]


def browser(file):
    if not file.exists():
        return ["No Playwright JSON report was generated."]
    report = json.loads(file.read_text())
    groups = Counter()

    def visit(suite):
        for spec in suite.get("specs", []):
            groups.update(test["status"] for test in spec["tests"])
        for child in suite.get("suites", []):
            visit(child)

    for suite in report.get("suites", []):
        visit(suite)
    return ["| Passed | Failed | Skipped | Flaky | Duration s |",
            "|---:|---:|---:|---:|---:|",
            f"| {groups['expected']} | {groups['unexpected']} | {groups['skipped']} | {groups['flaky']} | {report['stats']['duration'] / 1000:.1f} |"]


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("kind", choices=["dotnet", "browser"])
    parser.add_argument("path", type=Path)
    args = parser.parse_args()
    print("\n".join(dotnet(args.path) if args.kind == "dotnet" else browser(args.path)))
