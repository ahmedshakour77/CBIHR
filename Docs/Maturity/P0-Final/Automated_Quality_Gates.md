# Automated Quality Gates (FC-09)

Pipeline: `.github/workflows/ci.yml`. All gates blocking unless noted.

## Gate inventory (after P0-Final)

| Gate | What it proves | Failure behaviour |
|---|---|---|
| Locked restore + NuGet audit | reproducible dependency graph; no known vulns (High/Critical fail) | block |
| Release build | compile health | block |
| Unit + security regression tests (CI filter) | functional + security correctness | block |
| **Database connection isolation gate (new)** | `DatabaseConnectionPolicyTests` + `LocalDbOnlyConnectionGuardTests` — connection policy cannot be bypassed | block |
| Coverage floor | ratchet (23 % → current 25.10 %) | block |
| Vulnerable packages (direct+transitive) | SCA | block |
| **Secret scan — tree (blocking)** + **history delta gate (new)** | no secrets in the tree; no NEW secrets in history beyond the reviewed baseline (1 synthetic test key) | block |
| **CodeQL + severity gate (new)** | `eng/check-codeql.py` fails on open **Critical/High** alerts — tool success ≠ clean results | block |
| Migration gates (model sync, apply/rollback/re-apply on disposable LocalDB, idempotent script artefact) | schema integrity | block |
| Integration tests (guarded LocalDB) + Windows Defender tests | end-to-end behaviour on approved isolated DB | block |
| SBOM + licence gate | supply-chain inventory, licence policy | block |
| Publish artefact + SHA256SUMS + build provenance | release integrity | block |

## Supply-chain hardening (new)

- All GitHub Actions referenced by **commit SHA** (verified via the GitHub API,
  annotated with the tag): checkout, setup-dotnet, upload-artifact,
  codeql-action init/analyze (v3.28.15), attest-build-provenance. The gitleaks
  scanner runs as a container **pinned by immutable digest**
  (`sha256:cdbb7c9…`).
- Dependency lock files enforced (`--locked-mode`, `RestoreLockedMode` under CI).
- `global.json` pins SDK 11.0.100; local tools pinned in `.config/dotnet-tools.json`
  (dotnet-ef 11.0.1 — matching the runtime; eliminates the EF10-tools/EF11-runtime
  discrepancy class).

## Secret-scanning verification (without exposing secrets)

- Tree scan: `--redact`, SARIF artefact retained 30 days, findings fail the build.
- History scan: redacted report + **delta gate**
  (`eng/check-gitleaks-history.py`): the single reviewed baseline finding
  (synthetic test key) is tolerated; any additional history finding fails.
  History rewriting/rotation itself requires institutional authorisation and is
  intentionally NOT automated.
- Allowlists in `.gitleaks.toml` reviewed (see register, SEC-FC-14 note).

## CodeQL severity classification

`eng/check-codeql.py` queries the repository's open code-scanning alerts
(`security-extended` query suite), classifies by
`rule.security_severity_level`, fails on critical/high, reports the rest as
warnings. Exit paths verified locally with synthetic alert payloads (fail on
high, pass on clean/medium-only).

## Honest limitations

- The CodeQL gate reads **default-branch** alerts; findings from a PR analysis
  materialise in the branch state and gate on merge/push. No PR-time bypass was
  added.
- The history delta gate counts findings rather than fingerprinting them; a
  revert-then-reintroduce cycle below the baseline count is theoretically
  possible — the blocking tree scan covers current content.
- Coverage floor is a ratchet, not a target; P0-Final raised the measured value
  to 25.10 % organically.
