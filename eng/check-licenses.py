#!/usr/bin/env python3
"""P0-01 licence gate: checks a CycloneDX SBOM (and vendored client libraries)
against eng/license-policy.json. Exit code 1 = policy violation (blocks CI).

Usage: python eng/check-licenses.py <sbom.json> [--report out.md]
"""
import json
import os
import sys


def version_tuple(v):
    parts = []
    for p in (v or "0").split("-")[0].split("."):
        parts.append(int(p) if p.isdigit() else 0)
    return tuple(parts)


def licences_of(component):
    ids = []
    for entry in component.get("licenses", []) or []:
        lic = entry.get("license")
        if lic:
            ids.append(lic.get("id") or lic.get("name") or lic.get("url") or "")
        if entry.get("expression"):
            ids.append(entry["expression"])
    return [i for i in ids if i]


def expression_allowed(expr, allowed):
    # Accept "A OR B" when any alternative is allowed; "A AND B" when all are.
    if " OR " in expr:
        return any(expression_allowed(p.strip(" ()"), allowed) for p in expr.split(" OR "))
    if " AND " in expr:
        return all(expression_allowed(p.strip(" ()"), allowed) for p in expr.split(" AND "))
    return expr.strip(" ()") in allowed


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    sbom_path = sys.argv[1]
    report_path = sys.argv[sys.argv.index("--report") + 1] if "--report" in sys.argv else None
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    policy = json.load(open(os.path.join(root, "eng", "license-policy.json"), encoding="utf-8"))
    sbom = json.load(open(sbom_path, encoding="utf-8"))

    allowed = set(policy["allowedSpdx"])
    exceptions = {e["name"]: e for e in policy["exceptions"]}
    denied = policy["deniedPackages"]

    rows, violations, approvals = [], [], []
    for c in sbom.get("components", []):
        name, version = c.get("name", "?"), c.get("version", "?")
        ids = licences_of(c)
        status = "Allowed"
        for d in denied:
            if d["name"] == name and version_tuple(version) >= version_tuple(d.get("minVersion", "0")):
                status = "DENIED"
                violations.append(f"{name} {version}: denied ({d['reason']})")
        if status != "DENIED":
            if name in exceptions:
                status = exceptions[name]["status"]
                if status != "Approved":
                    approvals.append(f"{name} {version}: {status}")
            elif not ids:
                status = "UNKNOWN"
                violations.append(f"{name} {version}: no licence metadata and no recorded exception")
            elif not all(expression_allowed(i, allowed) for i in ids):
                status = "NOT ALLOWED"
                violations.append(f"{name} {version}: licence {', '.join(ids)} is not in the allow-list")
        rows.append((name, version, ", ".join(ids) or "-", status))

    for lib in policy.get("clientLibraries", []):
        path = os.path.join(root, lib["path"])
        if not os.path.exists(path):
            continue
        rows.append((lib["name"] + " (client)", lib["version"], lib["licence"], lib["status"]))
        if lib["status"] != "Approved":
            approvals.append(f"{lib['name']} {lib['version']} (client): {lib['status']}")

    if report_path:
        with open(report_path, "w", encoding="utf-8") as f:
            f.write("| Component | Version | Licence | Status |\n|---|---|---|---|\n")
            for r in sorted(rows, key=lambda r: r[0].lower()):
                f.write(f"| {r[0]} | {r[1]} | {r[2]} | {r[3]} |\n")

    print(f"Components checked: {len(rows)}")
    for a in approvals:
        print(f"::warning::Licence decision pending: {a}")
    for v in violations:
        print(f"::error::Licence policy violation: {v}")
    return 1 if violations else 0


if __name__ == "__main__":
    sys.exit(main())
