# P0 License Compliance

## 1. Decisions taken in P0

| ID | Component | Licence | Decision | Status |
|---|---|---|---|---|
| LIC-01 | SixLabors.ImageSharp 4.1.4 | Six Labors Split License (commercial above USD 1M revenue) | The build-time licence check had been **bypassed** (`Directory.Build.targets`). Bypass removed; library replaced by **SkiaSharp 4.159.0 (MIT)** behind the existing `IImageProcessor` interface with the same behaviour (validated by all 55 upload tests). | Verified |
| LIC-02 | FluentAssertions 8.11.0 (tests) | Xceed (commercial) | Downgraded to **7.2.2 (Apache-2.0, confirmed from NuGet metadata)**; Dependabot and the licence policy block >= 8. | Verified |
| LIC-03 | QuestPDF 2026.9.2 | QuestPDF Community / Professional / Enterprise | `Community` is no longer hard-coded. The licence type is an explicit setting, `Licensing:QuestPdf`; **outside Development the application does not start until it is set.** The institution must confirm that it qualifies for Community, or buy Professional/Enterprise, and then set the value per environment. No licence was purchased and the library was not replaced. | **Requires Institutional Approval** |
| LIC-04 | ApexCharts 8.2.0 (vendored JS) | Community below a revenue threshold, otherwise commercial | Inventoried and reported by the gate on every run. Not replaced, because the charts belong to the approved design system. | **Requires Institutional Approval** |
| LIC-05 | Whole dependency graph | - | CycloneDX SBOM (`SBOM.json`), licence policy (`eng/license-policy.json`), blocking licence gate (`eng/check-licenses.py`) in CI. | Verified |

## 2. Required deployment action

Set `Licensing__QuestPdf` (environment variable) or `Licensing:QuestPdf` (configuration) to the licence the institution actually holds **before the next production deployment**; otherwise start-up stops with an explicit message. This is intentional: it turns an assumed licence into a recorded decision.

## 3. How the gate works

- `allowedSpdx`: MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, ISC, 0BSD, Zlib, MS-PL, PostgreSQL, Unlicense.
- `deniedPackages`: SixLabors.ImageSharp (any version), FluentAssertions >= 8.0.0.
- `exceptions`: components without SPDX metadata that were reviewed (QuestPDF - pending decision; Microsoft.Data.SqlClient.SNI.runtime - Microsoft redistributable, approved).
- `clientLibraries`: vendored JavaScript (ApexCharts, Leaflet, html2pdf.js, tesseract.js).
- Exit code 1 (build blocked) on any denied package, unknown licence or non-allow-listed licence. Pending institutional decisions are printed as warnings on every run.
- Verified locally: the real SBOM passes (exit 0, two pending decisions). A crafted SBOM containing ImageSharp, FluentAssertions 8 and a GPL package fails (exit 1, three violations).

## 4. Inventory (generated from SBOM.json + client libraries)

| Component | Version | Licence | Status |
|---|---|---|---|
| ApexCharts (client) | 8.2.0 | ApexCharts Community / Commercial | Requires Institutional Approval |
| ClosedXML | 0.105.1 | MIT | Allowed |
| ClosedXML.Parser | 2.0.0 | MIT | Allowed |
| DocumentFormat.OpenXml | 3.1.1 | MIT | Allowed |
| DocumentFormat.OpenXml.Framework | 3.1.1 | MIT | Allowed |
| ExcelNumberFormat | 1.1.0 | MIT | Allowed |
| Fido2 | 4.3.3 | MIT | Allowed |
| Fido2.Models | 4.3.3 | MIT | Allowed |
| html2pdf.js (bundles jsPDF, html2canvas) (client) | bundle | MIT | Approved |
| Humanizer.Core | 3.0.10 | MIT | Allowed |
| Leaflet (client) | 1.9.4 | BSD-2-Clause | Approved |
| libsodium | 1.0.20.1 | ISC | Allowed |
| Microsoft.AspNetCore.App.Internal.Assets | 11.0.0 | MIT | Allowed |
| Microsoft.AspNetCore.Authentication.MicrosoftAccount | 11.0.1 | MIT | Allowed |
| Microsoft.AspNetCore.Components.QuickGrid | 11.0.1 | MIT | Allowed |
| Microsoft.AspNetCore.Components.QuickGrid.EntityFrameworkAdapter | 11.0.1 | MIT | Allowed |
| Microsoft.AspNetCore.Diagnostics.EntityFrameworkCore | 11.0.1 | MIT | Allowed |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 11.0.1 | MIT | Allowed |
| Microsoft.Bcl.Cryptography | 11.0.1 | MIT | Allowed |
| Microsoft.Bcl.Memory | 9.0.14 | MIT | Allowed |
| Microsoft.Build.Framework | 18.9.6 | MIT | Allowed |
| Microsoft.CodeAnalysis.Analyzers | 5.9.0-1.26328.17 | MIT | Allowed |
| Microsoft.CodeAnalysis.Common | 5.9.0 | MIT | Allowed |
| Microsoft.CodeAnalysis.CSharp | 5.9.0 | MIT | Allowed |
| Microsoft.CodeAnalysis.CSharp.Workspaces | 5.9.0 | MIT | Allowed |
| Microsoft.CodeAnalysis.Workspaces.Common | 5.9.0 | MIT | Allowed |
| Microsoft.CodeAnalysis.Workspaces.MSBuild | 5.9.0 | MIT | Allowed |
| Microsoft.Data.SqlClient | 7.1.2 | MIT | Allowed |
| Microsoft.Data.SqlClient.Extensions.Abstractions | 7.1.2 | MIT | Allowed |
| Microsoft.Data.SqlClient.Internal.Logging | 7.1.2 | MIT | Allowed |
| Microsoft.Data.SqlClient.SNI.runtime | 7.1.2 | - | Approved |
| Microsoft.EntityFrameworkCore | 11.0.1 | MIT | Allowed |
| Microsoft.EntityFrameworkCore.Abstractions | 11.0.1 | MIT | Allowed |
| Microsoft.EntityFrameworkCore.Analyzers | 11.0.1 | MIT | Allowed |
| Microsoft.EntityFrameworkCore.Design | 11.0.1 | MIT | Allowed |
| Microsoft.EntityFrameworkCore.Relational | 11.0.1 | MIT | Allowed |
| Microsoft.EntityFrameworkCore.SqlServer | 11.0.1 | MIT | Allowed |
| Microsoft.EntityFrameworkCore.Tools | 11.0.1 | MIT | Allowed |
| Microsoft.Extensions.ApiDescription.Server | 11.0.0 | MIT | Allowed |
| Microsoft.Extensions.DependencyModel | 11.0.1 | MIT | Allowed |
| Microsoft.IdentityModel.Abstractions | 8.25.0 | MIT | Allowed |
| Microsoft.IdentityModel.JsonWebTokens | 8.25.0 | MIT | Allowed |
| Microsoft.IdentityModel.Logging | 8.25.0 | MIT | Allowed |
| Microsoft.IdentityModel.Protocols | 8.25.0 | MIT | Allowed |
| Microsoft.IdentityModel.Protocols.OpenIdConnect | 8.25.0 | MIT | Allowed |
| Microsoft.IdentityModel.Tokens | 8.25.0 | MIT | Allowed |
| Microsoft.NET.StringTools | 18.9.6 | MIT | Allowed |
| Microsoft.OpenApi | 3.11.0 | MIT | Allowed |
| Microsoft.SqlServer.Server | 1.0.0 | MIT | Allowed |
| Microsoft.VisualStudio.SolutionPersistence | 1.0.52 | MIT | Allowed |
| Microsoft.Win32.SystemEvents | 6.0.0 | MIT | Allowed |
| Mono.TextTemplating | 3.0.0 | MIT | Allowed |
| NSec.Cryptography | 25.4.0 | MIT | Allowed |
| QRCoder | 1.9.0 | MIT | Allowed |
| QuestPDF | 2026.9.2 | - | Requires Institutional Approval |
| RBush.Signed | 4.0.0 | MIT | Allowed |
| SixLabors.Fonts | 1.0.0 | Apache-2.0 | Allowed |
| SkiaSharp | 4.159.0 | MIT | Allowed |
| SkiaSharp.NativeAssets.Linux.NoDependencies | 4.159.0 | MIT | Allowed |
| SkiaSharp.NativeAssets.macOS | 4.159.0 | MIT | Allowed |
| SkiaSharp.NativeAssets.Win32 | 4.159.0 | MIT | Allowed |
| Swashbuckle.AspNetCore | 11.0.1 | MIT | Allowed |
| Swashbuckle.AspNetCore.Swagger | 11.0.1 | MIT | Allowed |
| Swashbuckle.AspNetCore.SwaggerGen | 11.0.1 | MIT | Allowed |
| Swashbuckle.AspNetCore.SwaggerUI | 11.0.1 | MIT | Allowed |
| System.CodeDom | 6.0.0 | MIT | Allowed |
| System.Composition | 10.0.1 | MIT | Allowed |
| System.Composition.AttributedModel | 10.0.1 | MIT | Allowed |
| System.Composition.Convention | 10.0.1 | MIT | Allowed |
| System.Composition.Hosting | 10.0.1 | MIT | Allowed |
| System.Composition.Runtime | 10.0.1 | MIT | Allowed |
| System.Composition.TypedParts | 10.0.1 | MIT | Allowed |
| System.Configuration.ConfigurationManager | 11.0.1 | MIT | Allowed |
| System.DirectoryServices | 11.0.1 | MIT | Allowed |
| System.DirectoryServices.AccountManagement | 11.0.1 | MIT | Allowed |
| System.DirectoryServices.Protocols | 11.0.1 | MIT | Allowed |
| System.Drawing.Common | 6.0.0 | MIT | Allowed |
| System.IdentityModel.Tokens.Jwt | 8.25.0 | MIT | Allowed |
| System.IO.Packaging | 8.0.1 | MIT | Allowed |
| System.Security.Cryptography.ProtectedData | 11.0.1 | MIT | Allowed |
| tesseract.js / tesseract-core (client) | bundle | Apache-2.0 | Approved |
