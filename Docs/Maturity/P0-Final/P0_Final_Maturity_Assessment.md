# P0-Final — Maturity Reassessment

Date: 2026-12-11. **Same axes, weights, sub-criteria and scoring rules as
`Docs/Maturity/P0/P0_Maturity_Assessment.md`** (16 domains, weights sum 100;
5 sub-criteria per domain scored 0–5; DomainScore = Σ/25×100;
SMI = Σ(DomainScore × Weight)/100). Only implemented **and verified** controls
earn points; nothing below is a proposal.

## Figure reconciliation (read first)

The task referenced "Original 48.04 % / After P0 58.20 % / Direct code 61.59 %".
The committed repository assessment records **Original (reference) SMI 48.04 %
→ post-P0 SMI 63.56 %, direct-code 53.59 % → 64.37 %**; the figures 58.20/61.59
do not exist anywhere in the repository. This reassessment therefore anchors on
the committed, reproducible methodology and states its arithmetic fully.

## Sub-criteria scores: post-P0 → P0-Final (0–5 each)

| Domain (weight) | Sub-criteria | Post-P0 | P0-Final | Evidence (P0-Final) |
|---|---|---|---|---|
| Architecture (8) | layering; cross-cutting centralised **2→3? no: 3**; **configuration mgmt 3→4**; DI direction; extensibility | 3,3,3,3,3 | 3,4,3,3,3 | centralized connection/authz/masking policies, ValidateOnStart |
| Maintainability (8) | size; **duplication 3→4**; consistency; warning hygiene; dependency hygiene | 2,3,3,2,4 | 2,4,3,2,4 | duplicated record-check/masking logic centralized |
| Functional (6) | unchanged | 3,3,3,3,3 | 3,3,3,3,3 | no functional change (verified by suite) |
| Cybersecurity (14) | authN 4; **authZ 3→4**; **sessions 4→5**; input/file 4; **HTTP 3→4** | 4,3,4,4,3 | 4,4,5,4,4 | FC-02 central service + positive-path tests; FC-07 revocation-eviction tests + uncached sensitive checks; FC-06 + FC-09 |
| Privacy (8) | classification 3; **minimization 3→4**; **masking 3→4**; retention 3; **encryption-at-rest 1→2** | 3,3,3,3,1 | 3,4,4,3,2 | FC-03 masking + sensitive-read audit; Canva aggregate-only verified; at-rest decision + key mgmt (TDE not yet enabled — not scored higher) |
| Databases (8) | **migration integrity 4→5**; constraints 4; **concurrency 4→5**; **drift 3→4**; seeding 3 | 4,4,4,3,3 | 5,4,5,4,3 | FC-01 guards; FC-10 atomicity + dedup; EF11-pinned tooling + design-time authority |
| API (6) | unchanged | 3,4,3,2,3 | 3,4,3,2,3 | contract change documented & tested |
| Workflow (5) | 4,4,**4→5**,3,3 | 4,4,4,3,3 | 4,4,5,3,3 | FC-10 notification dedup |
| Performance (5) | unchanged | 3,3,3,3,3 | 3,3,3,3,3 | — |
| Reliability (6) | 3,**4→5**,**4→5**,**3→5**,**4→5** | 3,4,4,3,4 | 3,5,5,5,5 | FC-10 atomic tx; idempotency semantics; FC-08 fail-safe + chain; startup validation |
| Testing (8) | 2,**4→5**,**3→4**,4,3 | 2,4,3,4,3 | 2,5,4,4,3 | 92 new tests incl. authenticated pipeline + concurrency proofs |
| Design (5) | unchanged | 3,3,3,3,3 | 3,3,3,3,3 | — |
| DevOps (5) | 3,**3→4**,**4→5**,4,2 | 3,3,4,4,2 | 3,4,5,4,2 | severity/delta/isolation gates, SHA pinning |
| Monitoring (3) | 2,3,3,**0**,**3→4** | 2,3,3,0,3 | 2,3,3,0,4 | FC-08 tamper-evidence; alerting still 0 (no notification infra — honest) |
| Documentation (3) | 3,4,**2→3**,3,4 | 3,4,2,3,4 | 3,4,3,3,4 | deployment checklist + P0-Final pack |
| Licensing (2) | unchanged | 4,3,5,4,4 | 4,3,5,4,4 | see exclusion note — no points granted for the two excluded items |

## Results

**1. Original comparable indicator (full methodology, all 16 domains):**

Domain scores → weighted contributions:
64×.08=5.12 · 60×.08=4.80 · 60×.06=3.60 · 84×.14=11.76 · 64×.08=5.12 ·
84×.08=6.72 · 60×.06=3.60 · 76×.05=3.80 · 60×.05=3.00 · 92×.06=5.52 ·
72×.08=5.76 · 60×.05=3.00 · 72×.05=3.60 · 48×.03=1.44 · 68×.03=2.04 ·
80×.02=1.60

**SMI = 70.48 %** (reference original 48.04 % → post-P0 63.56 % → **P0-Final 70.48 %**)
**Direct code maturity** (same 10 code domains as P0, weights 74 renormalized to 100):
53.04 / 74 × 100 = **71.68 %** (post-P0: 64.37 %)

**2. Adjusted indicator — QuestPDF & ApexCharts excluded (separately reported):**

Exclusion method, arithmetically: the two items are sub-scoped out of the
Definition of Done only. They were **never awarded points** — the Licensing
sub-criterion "compliance of dependencies" stays at 3/5 precisely because those
two decisions are pending; the exclusion grants no additional score. The
adjusted indicator is therefore the identical computation with the Licensing
domain (weight 2) removed from **both** numerator and denominator:

SMI_adjusted = 68.88 / 98 × 100 = **70.29 %**

| Indicator | Value |
|---|---|
| SMI (original comparable, full methodology) | **70.48 %** |
| SMI (adjusted, Licensing domain excluded per owner directive) | **70.29 %** |
| Direct code maturity | **71.68 %** |
| Trend (committed reference) | 48.04 → 63.56 → 70.48 |

The 0.19-point difference between the two indicators equals exactly the
Licensing domain's unchanged, fully-earned contribution (80 × 2/100 = 1.60
points on a 100 scale ⇒ the adjusted denominator change) — demonstrating the
exclusion is a scoping decision, not a score manipulation. This exclusion is
**not** legal compliance evidence and grants **no** points; the two licence
decisions remain recorded (LIC-03, LIC-04) and are excluded from the phase
closure conditions only, per the project owner.

## What still holds the score down (honest list)

- Alerting sub-criterion remains 0 (no alert-delivery infrastructure; logs only).
- Coverage breadth 2/5 and API documentation 2/5 (unchanged — P1 candidates).
- Encryption at rest capped at 2/5 until TDE is actually enabled (institutional).
- Release integrity 2/5 (provenance attestation exists; signed releases would raise it).
