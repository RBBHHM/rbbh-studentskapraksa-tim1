"""Summarize the fixture browser audit and check established budgets."""
import json
from pathlib import Path
import sys


def summarize(device, output, origin, routes):
    lines = [
        "| Route | Performance | Accessibility | Best practices | LCP (ms) | TBT (ms) | CLS | Requests | Transfer (KiB) |",
        "|---|---:|---:|---:|---:|---:|---:|---:|---:|",
    ]
    errors = []
    for route in routes:
        name, path = route.split(":", 1)
        file = output / f"{name}-{device}.report.json"
        report = json.loads(file.read_text(encoding="utf-8"))
        if report.get("runtimeError") or report["finalDisplayedUrl"] != origin + path:
            errors.append(f"{file.name}: audit failed or redirected")
            continue
        performance, accessibility, practices = (round(report["categories"][score]["score"] * 100)
            for score in ("performance", "accessibility", "best-practices"))
        audits = report["audits"]
        lcp = round(audits["largest-contentful-paint"]["numericValue"])
        tbt = round(audits["total-blocking-time"]["numericValue"])
        cls = round(audits["cumulative-layout-shift"]["numericValue"], 3)
        requests = len(audits["network-requests"]["details"]["items"])
        transfer = round(audits["total-byte-weight"]["numericValue"] / 1024)
        lines.append(f"| `{path}` | {performance} | {accessibility} | {practices} | {lcp} | {tbt} | {cls} | {requests} | {transfer} |")
        floor = 70 if device == "mobile" else 90
        if name != "requested" and (performance < floor or min(accessibility, practices) < 95 or cls > 0.1):
            errors.append(f"{file.name}: fell below an established fixture budget on performance, accessibility, best practices or CLS")

    lines.extend(["", *(f"- {error}" for error in errors)])
    summary = "\n".join(lines) + "\n"
    (output / f"summary-{device}.md").write_text(summary, encoding="utf-8")
    print(summary)
    return 1 if errors else 0


if __name__ == "__main__":
    _, device, output, origin, *routes = sys.argv
    sys.exit(summarize(device, Path(output), origin, routes))
