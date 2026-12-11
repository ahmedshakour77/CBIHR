# P0 Maturity Assessment

Method (unchanged from the reference assessment): 16 domains with fixed weights; five sub-criteria per domain scored 0-5; DomainScore = sum of sub-scores / 25 x 100; **SMI = SUM(DomainScore x Weight / 100)**.

Scoring rules applied: only implemented **and verified** controls earn points; proposals, pending institutional decisions and gates not yet executed on GitHub do not earn full credit; absence of evidence of a problem is not treated as evidence of its absence.

## Comparison basis

The reference figures (SMI 48.04, direct code maturity 53.59) were supplied without their per-domain breakdown, and no breakdown exists in the repository. To compare like with like, the pre-P0 code (baseline captured before any change in this work) was re-scored with the **same rubric and the same assessor** as the post-P0 state. The reconstructed baseline is reported next to the reference figure; the improvement is measured against the reconstructed baseline.

| Index | Reference (supplied) | Reconstructed baseline (pre-P0) | After P0 | Change vs reconstructed baseline |
|---|---|---|---|---|
| SMI (all 16 domains) | 48.04 | 39.52 | **63.56** | +24.04 |
| Direct code maturity (10 code domains, weights renormalised) | 53.59 | 39.26 | **64.37** | +25.11 |

The reconstructed baseline is 8.52 points below the supplied reference. The difference is attributed to the stricter evidence rule used here (for example, controls whose bypass or failure was found in discovery - licence check, IsStaff, refresh tokens - score 0-1, not the value of the control as designed). The post-P0 score should therefore be read as a conservative figure.

## Domain scores

| Domain | Weight | Baseline | After P0 | Weighted contribution (after) |
|---|---|---|---|---|
| Architecture | 8 | 52 | 60 | 4.80 |
| Maintainability | 8 | 48 | 56 | 4.48 |
| Functional completeness | 6 | 60 | 60 | 3.60 |
| Cybersecurity | 14 | 36 | 72 | 10.08 |
| Privacy | 8 | 16 | 52 | 4.16 |
| Databases | 8 | 40 | 72 | 5.76 |
| API | 6 | 48 | 60 | 3.60 |
| Workflow | 5 | 40 | 72 | 3.60 |
| Performance | 5 | 48 | 60 | 3.00 |
| Reliability | 6 | 36 | 72 | 4.32 |
| Testing | 8 | 36 | 64 | 5.12 |
| Design | 5 | 60 | 60 | 3.00 |
| DevOps | 5 | 20 | 64 | 3.20 |
| Monitoring | 3 | 28 | 44 | 1.32 |
| Documentation | 3 | 36 | 64 | 1.92 |
| Licensing | 2 | 8 | 80 | 1.60 |
| **Total** | **100** | **39.52** | **63.56** | |

## Sub-criteria and evidence

### Architecture (weight 8)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Layering & separation | 3 | 3 |
| Cross-cutting security centralised | 2 | 3 |
| Configuration management | 2 | 3 |
| DI / dependency direction | 3 | 3 |
| Extensibility | 3 | 3 |

Evidence: RecordAccess, SafeErrorMessage, DocumentImageIntake, LogSanitizer centralise concerns; config precedence fixed.

### Maintainability (weight 8)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Size / complexity | 2 | 2 |
| Duplication | 2 | 3 |
| Consistency | 3 | 3 |
| Warning hygiene | 2 | 2 |
| Dependency hygiene | 3 | 4 |

Evidence: Duplicate image-save code removed; redundant packages removed; ~213 unique build warnings (217 before) remain, mostly Blazor analyzers; very large .razor files unchanged.

### Functional completeness (weight 6)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Core HR features | 3 | 3 |
| Mobile API coverage | 3 | 3 |
| Self-service | 3 | 3 |
| Reporting | 3 | 3 |
| Admin features | 3 | 3 |

Evidence: No feature work in P0 (constraint); no regression (367/367 tests).

### Cybersecurity (weight 14)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Authentication | 3 | 4 |
| Authorization (function & object level) | 1 | 3 |
| Session management | 1 | 4 |
| Input & file handling | 2 | 4 |
| HTTP / transport hardening | 2 | 3 |

Evidence: Deny-by-default tested over all /api endpoints; IsStaff/IDOR fixes; refresh rotation + replay + revocation; document intake + Excel guard; proxies/cookies/CSP. Formation scope, 'unsafe-inline', TrustServerCertificate remain.

### Privacy (weight 8)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Data classification | 0 | 3 |
| Minimisation | 1 | 3 |
| Masking / redaction | 1 | 3 |
| Retention | 1 | 3 |
| Encryption at rest | 1 | 1 |

Evidence: Classification document; tracker minimised; log masking; retention jobs. No field-level encryption.

### Databases (weight 8)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Migration integrity | 2 | 4 |
| Constraints / uniqueness | 2 | 4 |
| Concurrency control | 2 | 4 |
| Drift detection | 1 | 3 |
| Safe seeding | 3 | 3 |

Evidence: Idempotent drift migration; 4 filtered unique indexes with pre-flight guard; rowversion; pending-model check (local, CI pending).

### API (weight 6)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Contract consistency | 3 | 3 |
| Error handling | 2 | 4 |
| Input validation | 2 | 3 |
| Documentation / versioning | 2 | 2 |
| Abuse protection | 3 | 3 |

Evidence: Safe error messages; mass-assignment fix; logout endpoints; mobile contract preserved.

### Workflow (weight 5)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| State transitions | 2 | 4 |
| Atomicity | 2 | 4 |
| Concurrency | 2 | 4 |
| Authorization | 1 | 3 |
| Auditability | 3 | 3 |

Evidence: Publish-from-Draft, atomic start, 409 on concurrency, permission-gated start/reassign/definitions.

### Performance (weight 5)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Query efficiency | 3 | 3 |
| Caching | 2 | 3 |
| Resource limits | 2 | 3 |
| Async I/O | 3 | 3 |
| Payload limits | 2 | 3 |

Evidence: Session check cached 15 s; header-only image identify; request/Excel limits.

### Reliability (weight 6)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Error handling | 2 | 3 |
| Transactional integrity | 2 | 4 |
| Idempotency | 1 | 4 |
| No lost logs / graceful shutdown | 2 | 3 |
| Startup validation | 2 | 4 |

Evidence: Transactions, idempotency, drain-on-shutdown, ValidateOnStart, licence fail-fast.

### Testing (weight 8)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Coverage breadth | 2 | 2 |
| Security regression tests | 2 | 4 |
| Integration tests | 0 | 3 |
| Synthetic test data | 3 | 4 |
| Automated execution | 2 | 3 |

Evidence: 307 -> 367 tests: 60 new (47 security regression, 9 integration on isolated LocalDB, 4 connection-guard); 23.79 % line coverage (gate 23 %).

### Design (weight 5)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Design system | 3 | 3 |
| RTL/LTR | 3 | 3 |
| Accessibility | 3 | 3 |
| Consistency | 3 | 3 |
| Responsiveness | 3 | 3 |

Evidence: Not in P0 scope; unchanged.

### DevOps (weight 5)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| CI build & test | 3 | 3 |
| Security gates | 1 | 3 |
| Supply chain (SBOM, locks) | 0 | 4 |
| Reproducibility (SDK pin) | 1 | 4 |
| Release integrity | 0 | 2 |

Evidence: Pipeline implemented and every command verified locally; not yet executed on GitHub, so gates are scored below full.

### Monitoring (weight 3)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Structured logs | 2 | 2 |
| Correlation | 1 | 3 |
| Security events | 2 | 3 |
| Alerting | 0 | 0 |
| Log retention / integrity | 2 | 3 |

Evidence: Trace ids, audited security events, client cannot forge Auth/Security events. No alerting.

### Documentation (weight 3)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Architecture | 3 | 3 |
| Security | 1 | 4 |
| Runbooks | 1 | 2 |
| API | 3 | 3 |
| Decisions / exceptions | 1 | 4 |

Evidence: 12 P0 deliverables incl. threat model, authorization matrix, licence decisions.

### Licensing (weight 2)

| Sub-criterion | Baseline (0-5) | After (0-5) |
|---|---|---|
| Inventory | 1 | 4 |
| Compliance of dependencies | 1 | 3 |
| No bypass | 0 | 5 |
| Automated gate | 0 | 4 |
| Decisions recorded | 0 | 4 |

Evidence: Bypass removed; SBOM; gate; QuestPDF & ApexCharts pending institutional decision.

## What would raise the score next (P1, not done here)

- Execute the CI pipeline on GitHub and keep all gates green (DevOps, Testing).
- Institutional decisions: QuestPDF / ApexCharts licences, SQL certificate trust, field-level encryption, org-unit access rule (Licensing, Cybersecurity, Privacy).
- Remove 'unsafe-inline' (Blazor nonces), alerting on security events, Linux key protection.
- Authenticated HTTP tests per role, bUnit tests for record-level UI checks, raise the coverage floor.
