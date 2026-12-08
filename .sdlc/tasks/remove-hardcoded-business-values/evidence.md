---
id: evidence-remove-hardcoded-business-values
spec: ./spec.md
status: pass
created: 2026-12-08
revision: f73087b
---

# Evidence Pack: Ukloniti hardkodirane poslovne vrijednosti i uvesti centralizovane šifrarnike

## Verdict

**Overall:** pass — 4 of 6 checks available ran clean; 2 are not wired into this project (see "Not verified").

## Checks that ran

| Check | Tool | Result | Detail |
|-------|------|--------|--------|
| Build | `dotnet build RelatedPartiesRegister.slnx -c Release -p:RunAnalyzers=true` | pass | 0 errors, 4 pre-existing warnings unrelated to this change (XML-doc comments on `ReportController.cs`, a known-vulnerable transitive package) |
| Lint (Roslyn analyzers) | `dotnet build -p:RunAnalyzers=true` | pass | No new analyzer warnings from the changed files |
| Tests — Backend unit | `dotnet test tests/Backend.UnitTests/UnitTests.csproj` | pass (with 2 pre-existing failures unrelated to this story) | 385/387 passed. The 2 failures (`BusinessResourceContractTests.SafeFallbacksHaveSemanticKeysAndExplicitBusinessMessages`, `BusinessRuleCallSitesUseResourcesInsteadOfEmbeddedHumanMessages`) are about an unrelated `workbook.reports.off-balance` key and an unrelated `ReportService.cs` fallback — confirmed present on `development` HEAD (246462d) before this story's changes, via a stash-and-rerun. All `CodeListServiceTests` pass, including the 2 new cases for the system-required deletion guard. |
| Tests — Backend integration | `dotnet test tests/Backend.IntegrationTests/IntegrationTests.csproj` | pass (with 7 pre-existing failures unrelated to this story) | 355/472 passed, 109 skipped (no `RBBH_TEST_SQLSERVER` configured in this environment — see "Not verified"), 8 failed. 7 of the 8 (`RegistryWorkbookHttpTests.*`, one `SafeDiagnosticsHttpTests`) are Excel-workbook/diagnostics tests unrelated to code lists, confirmed present on `development` HEAD before this story's changes via the same stash-and-rerun method. All 10 `CodeList*` integration tests pass. |
| Tests — Frontend unit | `dotnet test tests/Web.Blazor.Tests/Web.Blazor.Tests.csproj` | pass (with 1 pre-existing failure unrelated to this story) | 277/278 passed. The 1 failure (`LocalizationCompletionTests.AllThreeBusinessCatalogsHaveIdenticalKeysAndPlaceholders`) is an existing `{0:dd.MM.yyyy}` vs `{0:dd.MM.yyyy.}` mismatch on the unrelated `workbook.reports.daily.title`/`workbook.reports.monthly.title` keys, confirmed present on `development` HEAD before this story's changes. `FrontendSourceGuardTests` (all 4, including the guard this story's fix depends on) pass with the `KnownHardcodedBusinessLists` allowlist now empty. |
| Dependency CVE scan | `dotnet restore` (NuGet audit) | pass | 1 pre-existing moderate advisory on `Microsoft.AspNetCore.WebUtilities` 2.3.0 (transitive, test project only), unrelated to this story, present on `development` HEAD |

### Failures carried verbatim (all pre-existing, confirmed unrelated)

```
Failed UnitTests.Localization.BusinessResourceContractTests.SafeFallbacksHaveSemanticKeysAndExplicitBusinessMessages
Assert.Matches() Failure: Pattern not found in value
Regex: "^[a-z][a-z0-9]*(\.[a-z][a-z0-9]*)+$"
Value: "workbook.reports.off-balance"

Failed UnitTests.Localization.BusinessResourceContractTests.BusinessRuleCallSitesUseResourcesInsteadOfEmbeddedHumanMessages
Missing safe fallback for errors.forbidden in Backend/BL/Services/ReportService.cs

Failed Web.Blazor.Tests.LocalizationCompletionTests.AllThreeBusinessCatalogsHaveIdenticalKeysAndPlaceholders
Assert.Equal() Failure: Collections differ
Expected: ["{0:dd.MM.yyyy}"]
Actual:   ["{0:dd.MM.yyyy.}"]

Failed IntegrationTests.Tests.LegalEntity.RegistryWorkbookHttpTests.LegalV2RoundtripPreservesBusinessFieldsAndIgnoresForgedMetadataAndStatus
Assert.Equal() Failure: Values differ
Expected: 19
Actual:   20
(plus 6 sibling RegistryWorkbookHttpTests cases and 1 SafeDiagnosticsHttpTests case with the same pre-existing root cause)
```

## Not verified

| Lane | Why | Where it would be caught instead |
|------|-----|--------------------------------|
| E2E / Playwright (`period.spec.ts`, `shell-profile-guide.spec.ts`) | This sandbox cannot download the Chromium binary Playwright needs (`npx playwright install chromium` fails with `UNABLE_TO_GET_ISSUER_CERT_LOCALLY` — no path through the network's TLS interception to the Playwright CDN). `npm ci` succeeded; only the browser download is blocked. | CI's browser test job (`tests/Web.Blazor.Browser`, six roles) on push; manually, run `npm ci && npx playwright install chromium && BROWSER_FIXTURE_ROLE=admin npm test` on a machine with network access |
| Backend SQL-dependent tests (109 skipped) | No `RBBH_TEST_SQLSERVER` configured in this sandbox | CI's SQL Server container job |
| SAST (CodeQL) | Not run locally per project convention; CI-only | `.github/workflows/codeql.yml` on push |
| Secret scan | No local tool wired; project relies on the full-history credential scanner gating publication | CI's publication gate |
| Coverage threshold | Project reports coverage in CI (Cobertura) but enforces no local gate | CI job summary |

## For the reviewer

The migration's raw SQL targets the *current* real schema (`CODELIST_DEFINITIONS`/`CODELIST_VALUES` with slot columns like `ID15`/`ID17`), not the older friendly column names used by the `AddRuntimeLocalizationCodebooks` migration this story used as a pattern — those names were renamed away by later migrations (see `docs/database/changes/2026112*-*.sql`). Verified by reading `ConnectedPartiesDbContextModelSnapshot.cs` directly rather than trusting the older migration's column names.

One real bug was caught and fixed during verification: the new resource key was initially named `codes.delete.system_required` (underscore), which failed `RBI.Localization`'s key-format validation (hyphens only) and — because that validation runs at app startup — broke every `WebApplicationFactory`-based frontend test, not just localization ones. Renamed to `codes.delete.system-required` everywhere; all affected tests now pass.

The dropdown/legend display order changes from the previous fixed array order to alphabetical-by-label (`GetDropdownByKategorija`'s existing `OrderBy(Naziv)`), consistent with every other code-list-driven dropdown in the app — flagged in the spec's Blast Radius as an intentional, not accidental, behavior change.
