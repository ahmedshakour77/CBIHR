#!/usr/bin/env python3
"""P0-Final (FC-09): CodeQL severity gate.

Success of the CodeQL ACTION is not success of the SCAN. This gate reads the open
code-scanning alerts for the repository (uploaded by the codeql-action/analyze step)
and FAILS the build when confirmed Critical or High severity alerts are open.
Lower severities are reported as warnings and do not fail the gate.

Usage:
    python eng/check-codeql.py            # uses gh api via subprocess
    python eng/check-codeql.py --json alerts.json   # evaluate a saved alert list
"""
import json
import subprocess
import sys

FAIL_LEVELS = {"critical", "high"}


def evaluate(alerts):
    counts = {}
    failures = []
    for alert in alerts:
        rule = alert.get("rule") or {}
        severity = (rule.get("security_severity_level") or "").lower()
        level = (rule.get("severity") or "").lower()
        key = severity or level or "unknown"
        counts[key] = counts.get(key, 0) + 1
        if severity in FAIL_LEVELS:
            failures.append((alert.get("html_url") or alert.get("url") or "?", severity))

    for severity in sorted(counts):
        print(f"open CodeQL alerts [{severity}]: {counts[severity]}")

    if failures:
        print("::error::Confirmed Critical/High CodeQL findings are open — resolve or "
              "document an institutional exception before merging:")
        for url, severity in failures[:20]:
            print(f"::error::  [{severity}] {url}")
        return 1

    print("CodeQL severity gate: no open Critical/High findings.")
    return 0


def main():
    if "--json" in sys.argv:
        path = sys.argv[sys.argv.index("--json") + 1]
        with open(path, encoding="utf-8") as fh:
            return evaluate(json.load(fh))

    proc = subprocess.run(
        ["gh", "api", "repos/{owner}/{repo}/code-scanning/alerts",
         "--paginate", "-q", "[.[] | select(.state==\"open\")]"],
        capture_output=True, text=True)
    if proc.returncode != 0:
        print(proc.stderr)
        print("::error::Could not query code-scanning alerts (gh api failed).")
        return 1
    # --paginate with -q concatenates JSON arrays; merge them.
    text = proc.stdout.strip()
    if not text:
        alerts = []
    else:
        merged = []
        depth = 0
        start = None
        for i, ch in enumerate(text):
            if ch == "[":
                if depth == 0:
                    start = i
                depth += 1
            elif ch == "]":
                depth -= 1
                if depth == 0 and start is not None:
                    merged.extend(json.loads(text[start:i + 1]))
                    start = None
        alerts = merged
    return evaluate(alerts)


if __name__ == "__main__":
    sys.exit(main())
