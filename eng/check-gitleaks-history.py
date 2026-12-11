#!/usr/bin/env python3
"""P0-Final (FC-09): gitleaks HISTORY delta gate.

The full-history scan's findings are reviewed once (the single baseline entry is a
synthetic test idempotency key, not a credential — see Security_Findings_Register.md,
SEC-CICD-03). This gate fails the build when the history scan finds MORE findings than
the reviewed baseline, i.e. when a newly pushed commit introduces a potential secret
in a way the (blocking) tree scan should have caught — a defense-in-depth check.

Usage: python eng/check-gitleaks-history.py gitleaks-history.sarif
"""
import json
import sys

# Reviewed baseline (2026-12-11): one synthetic `IdempotencyKey` literal in
# API.HR.Node.Tests/WorkflowEngineTests.cs — test double, not a credential.
BASELINE_COUNT = 1


def count_sarif(path):
    with open(path, encoding="utf-8") as fh:
        doc = json.load(fh)
    return len(doc.get("runs", [{}])[0].get("results", []))


def count_json(path):
    with open(path, encoding="utf-8") as fh:
        return len(json.load(fh))


def main():
    path = sys.argv[1]
    try:
        findings = count_sarif(path)
    except (json.JSONDecodeError, KeyError, IndexError):
        findings = count_json(path)

    print(f"gitleaks history findings: {findings} (reviewed baseline: {BASELINE_COUNT})")
    if findings > BASELINE_COUNT:
        print("::error::New potential secrets detected in git history beyond the reviewed "
              "baseline. Rotate the credential and seek institutional authorisation for "
              "history remediation; do not silence this gate.")
        return 1
    print("Gitleaks history delta gate: OK.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
