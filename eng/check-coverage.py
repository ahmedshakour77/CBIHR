#!/usr/bin/env python3
"""P0-12 coverage gate: fails when line coverage (Cobertura) is below --min-line percent.
The floor is a ratchet: raise it as coverage grows, never lower it without review."""
import glob
import os
import sys
import xml.etree.ElementTree as ET


def main():
    results_dir = sys.argv[1]
    minimum = float(sys.argv[sys.argv.index("--min-line") + 1]) if "--min-line" in sys.argv else 0.0
    files = glob.glob(os.path.join(results_dir, "**", "coverage.cobertura.xml"), recursive=True)
    if not files:
        print("::error::No coverage report found.")
        return 1
    covered = valid = 0
    for f in files:
        root = ET.parse(f).getroot()
        covered += int(root.get("lines-covered", 0))
        valid += int(root.get("lines-valid", 0))
    rate = 100.0 * covered / valid if valid else 0.0
    print(f"Line coverage: {rate:.2f}% ({covered}/{valid}); floor {minimum:.2f}%")
    if rate < minimum:
        print(f"::error::Line coverage {rate:.2f}% is below the floor {minimum:.2f}%.")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
