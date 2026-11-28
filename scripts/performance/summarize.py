"""Turn Lighthouse results into a CI gate, metric CSV and per-route diagnostic report."""
import csv
import json
import os
import re
from pathlib import Path
import sys
from urllib.parse import urlsplit

CATALOG = Path(__file__).with_name("routes.json")
CATEGORIES = ("performance", "accessibility", "best-practices")
METRICS = {
    "TTFB ms": "server-response-time",
    "FCP ms": "first-contentful-paint",
    "LCP ms": "largest-contentful-paint",
    "Speed index ms": "speed-index",
    "TBT ms": "total-blocking-time",
    "CLS": "cumulative-layout-shift",
}
BUDGETS = {"mobile": 70, "desktop": 90}
DETAIL_LIMIT = 5


def escape(value):
    """Keep audit text in one Markdown table cell, even for unexpected markup."""
    return re.sub(r"([\\|`<>*_])", r"\\\1", " ".join(str(value).split()))


def table(header, rows):
    return ["| " + " | ".join(map(escape, row)) + " |"
            for row in (header, ["---"] * len(header), *rows)]


def diagnostics(report):
    result = {}
    for category in CATEGORIES:
        findings = []
        for ref in report["categories"][category].get("auditRefs", []):
            audit = report["audits"].get(ref["id"], {})
            score = audit.get("score")
            if not isinstance(score, (int, float)) or score >= 0.9:
                continue
            saving = audit.get("details", {}).get("overallSavingsMs")
            label = audit.get("title", ref["id"])
            detail = audit.get("displayValue") or (f"Estimated savings {saving:.0f} ms" if saving else "See Lighthouse details")
            findings.append((score, -(saving or 0), label, detail))
        result[category] = [(round(score * 100), label, detail)
                            for score, _, label, detail in sorted(findings)[:DETAIL_LIMIT]]
    return result


def largest_requests(items, origin):
    def label(item):
        url = urlsplit(item["url"])
        if item["url"].startswith(origin + "/"):
            return url.path
        return f"{url.hostname or url.scheme}{url.path}"
    ordered = sorted(items, key=lambda item: item.get("transferSize", 0), reverse=True)
    return [(label(item), item.get("resourceType", "Other"), round(item.get("transferSize", 0) / 1024, 1))
            for item in ordered[:DETAIL_LIMIT]]


def metric(audits, name):
    value = audits.get(name, {}).get("numericValue")
    return "—" if value is None else round(value, 3) if name == METRICS["CLS"] else round(value)


def summarize(device, output, origin, routes):
    catalog = json.loads(CATALOG.read_text())
    dataset = os.environ.get("LIGHTHOUSE_DATASET", "default")
    rows, details, failures = [], [], []
    for route in routes:
        name, path = route.split(":", 1)
        file = output / f"{name}-{device}.report.json"
        try:
            report = json.loads(file.read_text(encoding="utf-8"))
            if report.get("runtimeError"):
                raise ValueError("Lighthouse reported a runtime error")
            if report["finalDisplayedUrl"] != origin + path:
                raise ValueError("the fixture redirected to a different route")
            scores = [round(report["categories"][category]["score"] * 100) for category in CATEGORIES]
            audits = report["audits"]
            requests = audits["network-requests"]["details"]["items"]
            measurements = [metric(audits, key) for key in METRICS.values()]
            transfer = round(audits["total-byte-weight"]["numericValue"] / 1024, 1)
            findings = diagnostics(report)
        except (OSError, ValueError, KeyError, TypeError) as error:
            failures.append(f"{path}: {escape(error)}")
            continue

        cls = measurements[-1]
        misses = []
        for actual, minimum, label in zip(scores, (BUDGETS[device], 95, 95), CATEGORIES):
            if actual < minimum:
                misses.append(f"{label} {actual} < {minimum}")
        if cls == "—" or cls > 0.1:
            misses.append(f"CLS {cls} (maximum 0.1)")
        gated = dataset == "default" and catalog.get(name, {}).get("gated", False)
        if misses and gated:
            failures.append(f"{path}: {escape(', '.join(misses))}")
        status = ("Fail" if gated else "Review") if misses else "Pass" if gated else "Observe"
        rows.append((path, *scores, *measurements, len(requests), transfer, status))

        details.extend(["", f"## {path}", "",
                        f"[Lighthouse HTML]({name}-{device}.report.html) · [Raw JSON]({name}-{device}.report.json)", ""])
        if misses:
            details.extend(["Targets outside range: " + escape(", ".join(misses)), ""])
        details.extend(["### Highest-transfer requests", "",
                        *table(("Request", "Type", "KiB"), largest_requests(requests, origin)), ""])
        for category, items in findings.items():
            if items:
                details.extend([f"### {category.capitalize()} findings", "",
                                *table(("Audit score", "Finding", "Lighthouse evidence"), items), ""])
        if not any(findings.values()):
            details.append("No scored audits below 90.")

    header = ("Route", "Performance", "Accessibility", "Best practices", *METRICS, "Requests", "Transfer KiB", "Budget")
    lines = [f"# Lighthouse fixture audit · {device} · {dataset}", "",
             "Initial navigation against the test host. These metrics describe the synthetic browser run and fixture data.",
             "Pass/Fail indicate enforced budgets. Observe/Review indicate diagnostic routes.", "",
             *table(header, rows)]
    if failures:
        lines.extend(["", "## Audit failures", "", *(f"- {failure}" for failure in failures)])
    summary = "\n".join(lines) + "\n"
    (output / f"summary-{device}.md").write_text(summary, encoding="utf-8")
    (output / f"diagnostics-{device}.md").write_text(summary + "\n".join(details) + "\n", encoding="utf-8")
    with (output / f"metrics-{device}.csv").open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(header)
        writer.writerows(rows)
    print(summary)
    return 1 if failures else 0


if __name__ == "__main__":
    _, device, output, origin, *routes = sys.argv
    sys.exit(summarize(device, Path(output), origin, routes))
