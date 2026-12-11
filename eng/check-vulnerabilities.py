#!/usr/bin/env python3
"""P0-10 vulnerable-package gate over `dotnet list package --vulnerable --format json`.
High / Critical fail the build; Low / Moderate are reported as warnings (triage within the SLA
recorded in P0_Residual_Risks.md)."""
import json
import sys

BLOCKING = {"high", "critical"}


def main():
    data = json.load(open(sys.argv[1], encoding="utf-8-sig"))
    blocking = 0
    for project in data.get("projects", []):
        for fw in project.get("frameworks", []):
            for kind in ("topLevelPackages", "transitivePackages"):
                for pkg in fw.get(kind, []) or []:
                    for vuln in pkg.get("vulnerabilities", []) or []:
                        severity = (vuln.get("severity") or "").lower()
                        line = f"{pkg.get('id')} {pkg.get('resolvedVersion')} [{severity}] {vuln.get('advisoryurl')}"
                        if severity in BLOCKING:
                            blocking += 1
                            print(f"::error::Vulnerable package: {line}")
                        else:
                            print(f"::warning::Vulnerable package: {line}")
    print(f"Blocking vulnerabilities: {blocking}")
    return 1 if blocking else 0


if __name__ == "__main__":
    sys.exit(main())
