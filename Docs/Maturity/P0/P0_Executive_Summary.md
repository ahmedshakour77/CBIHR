# P0 Executive Summary - Critical Risk Remediation

**System:** API.HR.Node (HR platform: ASP.NET Core 11 / Blazor Server / EF Core 11 / SQL Server, web and mobile).
**Date:** 2026-12-11. **Scope:** P0-01 to P0-12 only. P1 has not been started.

## Results at a glance

| Item | Result |
|---|---|
| Findings recorded | **65**: 7 Critical, 28 High, 21 Medium, 7 Low, 2 Info |
| Remediated | **56**: 40 Verified by automated tests or validation, 16 Fixed (code review and build only) |
| Requires institutional approval | 5 (QuestPDF licence, ApexCharts licence, SQL certificate trust, encryption at rest, org-unit access rule) |
| Not started (documented, low priority) | 3 (Data Protection on Linux, Development-only DDL, xunit v3) |
| Not applicable | 1 (antiforgery on bearer endpoints) |
| Critical findings left open | **0** |
| Tests | 307 → **367 passing, 0 failing** (60 new: 47 security regression, 9 integration on an isolated database, 4 isolation-guard) |
| Release build | 0 errors; warnings 217 → 213 (none introduced) |
| Vulnerable packages | 0 |
| SBOM | CycloneDX 1.7, 77 components (`SBOM.json`) |
| Licence bypasses | 0 (ImageSharp bypass removed; library replaced by MIT SkiaSharp) |
| Secrets exposed in code | None found (values are never reproduced in reports) |
| Maturity index (same weights and method) | **63.56 / 100** (reconstructed pre-P0 baseline 39.52; reference figure 48.04) |
| Direct code maturity | **64.37 / 100** (reconstructed baseline 39.26; reference figure 53.59) |

## Most important outcomes

1. **Every employee could read or change other employees' identity documents.** A role check counted every employee as staff. This is closed: one record-level rule (own record, or the specific permission), and deny-by-default for all APIs, verified by a test that sweeps every endpoint.
2. **Mobile sessions can now be revoked.** Refresh tokens rotate on every use and are stored only as hashes. A reused token ends the whole session, and logout, force-logout, password change, lockout and device unbinding all take effect immediately. The mobile contract is unchanged.
3. **Identity-document images go through one safe pipeline**: size limit, malware scan that rejects on failure, format checks, metadata stripping and server-generated storage paths. Excel imports are protected against ZIP bombs.
4. **Financial and workflow integrity.** Double submissions no longer duplicate financial movements. The database now enforces one running workflow per entity, one active device per user and one current allowance period per employee, and the migration stops safely if existing data conflicts. A schema drift that broke financial queries on new databases is fixed, and the migration also works on a database where the column was added by hand.
5. **Privacy.** The UI tracker no longer sends what users type into ordinary fields. Personal data and tokens are masked in logs, and retention is in place for activity trails and session records.
6. **Licensing.** The licence-check bypass is removed, the commercial test library was downgraded to its Apache-2.0 version, and there is an SBOM and a blocking licence gate. The QuestPDF licence is now an explicit configuration decision.
7. **CI/CD.** The pipeline has blocking gates: locked restore, NuGet audit, Release build, tests, a coverage floor, migration validation, a vulnerable-package gate, gitleaks, CodeQL, SBOM with a licence gate, and artefact hashes with provenance. Every command was run locally; the workflow has not yet run on GitHub.

## Incident during the work (transparent disclosure)

While adding HTTP integration tests, a test host connected to a **remote database** whose connection string is stored in this machine's developer user secrets. The cause was a configuration-precedence defect, now fixed. It attempted one schema statement 9 times. **Every attempt failed and was rolled back; no data or schema change was applied**, according to the application log. Two safeguards now prevent a recurrence: the precedence fix, and an EF connection guard that allows only the isolated LocalDB test database. Details are in IR-01 in `P0_Residual_Risks.md`. The database owner may wish to confirm this from the server's own logs.

## Decisions needed from the institution

1. **Before the next production deployment:** set `Licensing:QuestPdf` after confirming licence eligibility. The application will not start in production without it.
2. ApexCharts licence (revenue threshold).
3. SQL Server certificate trust (`TrustServerCertificate=True`).
4. Encryption at rest for identity data.
5. The org-unit (formation) access rule.
6. Telegram bot data sharing.
7. Retention periods, and whether to purge activity data collected before P0.

## Deliverables

`Docs/Maturity/P0/`: P0_Baseline_Assessment, P0_Security_Findings, P0_Remediation_Register, P0_Authorization_Matrix, P0_Data_Classification, P0_Threat_Model, P0_License_Compliance, P0_Test_Results, P0_Residual_Risks, P0_Maturity_Assessment, P0_Executive_Summary (all `.md`), and SBOM.json.

## ملخص تنفيذي (عربي)

- **المشكلات المكتشفة:** 65، منها 7 حرجة و28 عالية الخطورة.
- **المعالجة:** عولجت 56 مشكلة، تحقّقت الاختبارات الآلية من 40 منها. لا توجد مشكلة حرجة مفتوحة. خمس مشكلات تتطلب موافقة مؤسسية.
- **الاختبارات:** ارتفع عددها من 307 إلى 367، وجميعها ناجحة. البناء بصيغة Release ناجح، ولا توجد حزم مصابة بثغرات معروفة، وأُنتج SBOM.
- **مؤشر النضج الجديد:** 63.56/100 (الأساس المعاد احتسابه بالمنهجية نفسها 39.52، والرقم المرجعي 48.04). مؤشر نضج الكود المباشر 64.37/100.
- **حادثة أثناء العمل:** أثناء إضافة اختبارات التكامل اتصلت بيئة الاختبار بقاعدة بيانات بعيدة مخزّنة في أسرار المستخدم على هذا الجهاز. فشلت المحاولات كلها وأُلغيت دون أي تغيير، وأُضيفت ضمانتان تمنعان تكرارها.
- **قبل النشر القادم:** يجب ضبط الإعداد `Licensing:QuestPdf` بعد تأكيد أهلية الترخيص، وإلا فلن يبدأ التطبيق في بيئة الإنتاج.
