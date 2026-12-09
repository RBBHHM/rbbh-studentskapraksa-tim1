---
id: evidence-localize-excel-export-content
spec: ./spec.md
status: pass
created: 2026-12-09
revision: 305121f
---

# Evidence Pack: Localize Excel export headers, sheet titles, and value labels

## Verdict

**Overall:** pass — 4 of 6 checks available ran and passed; 2 lanes (coverage threshold,
secret scan) are not wired into this project and are listed under Not verified.

## Checks that ran

| Check | Tool | Result | Detail |
|-------|------|--------|--------|
| Build | `dotnet build` | pass | `Backend/RelatedPartiesRegister.csproj`, `tests/Backend.UnitTests`, `tests/Backend.IntegrationTests`, `tests/Web.Blazor.Tests` all build with 0 errors. Pre-existing `CS1573`/`NU1902` warnings, unrelated, unchanged from the `localize-backend-literal-fallbacks` baseline. |
| Tests — Backend unit (`UnitTests`) | `dotnet test` | pass | 384/386 passed. 2 pre-existing failures (`BusinessResourceContractTests.SafeFallbacksHaveSemanticKeysAndExplicitBusinessMessages` — pre-existing unrelated hyphenated key `workbook.reports.off-balance`; `BusinessRuleCallSitesUseResourcesInsteadOfEmbeddedHumanMessages` — pre-existing unrelated `errors.forbidden` gap in `ReportService.cs`), both confirmed present before this story touched anything. All previously-failing tests this story's change exposed and fixed now pass: `RegistryWorkbookRoundTripTests.LegalExportOmitsExtraRegistrationColumnAndCanBeImported`, `.PhysicalExportGroupsLinkAndDescriptionFieldsAndImportsChildBeforeParentFromWorkbook`, `ReportServiceTests.ExcelExportTests.ExportAllClients_ExcelHasExpectedHeaders`, `.ExportAllClients_ExcelCellsMatchSourceData`. New tests (`RegistryExcelExporterTests`, 2 facts) pass. |
| Tests — Backend integration (`IntegrationTests`) | `dotnet test` | pass | 358/475 passed, 109 skipped (no `RBBH_TEST_SQLSERVER`), 8 failed — same 8 test names as the `localize-backend-literal-fallbacks` baseline (`SafeDiagnosticsHttpTests.RealPipelineLogsOutcomesWithoutPathQueryClaimsOrExceptionData(status: 200)` and 7× `RegistryWorkbookHttpTests.*`), confirmed by identical error messages (e.g. "Expected: 19, Actual: 20") to be the same pre-existing, unrelated issue. 3 new tests added (`ExportLocalizationHttpTests` ×2, `LimitImportHttpTests.ExportHeadersAndResidencyValueResolveFromResourceKeysNotLiterals`), all pass. |
| Tests — Frontend unit (`Web.Blazor.Tests`) | `dotnet test` | pass | 277/278 passed — unaffected by this backend-only change; same single pre-existing failure as both prior stories' baselines. |
| Dependency CVE scan | `dotnet build` (NuGet audit) | pass | Same pre-existing moderate advisory as before (`Microsoft.AspNetCore.WebUtilities` 2.3.0, transitive, test-only), unchanged. |

## Not verified

| Lane | Why | Where it would be caught instead |
|------|-----|--------------------------------|
| Lint (dedicated linter) | No standalone lint tool configured | CI's own build step |
| Coverage threshold | No threshold enforced locally | CI |
| Secret scan | Not wired locally | CI's full-history credential scanner at publication |
| `ReportService.GenerateExposureExcel` and `ReportService.Fba.CreateFbaWorkbook` localization | Both are `private static` methods reached only through a public entry point requiring non-trivial FBA/FinRep snapshot fixture setup (period, finance source, capital data). Implemented and manually verified by direct code reading against the same pattern used everywhere else in this story, and the project builds and the rest of the suite passes, but no new dedicated automated test exercises these two specifically in this PR. | A reviewer reading `ReportService.cs`/`ReportService.Fba.cs` directly, or a future story adding FBA/FinRep-specific export test fixtures |
| Per-request language *switching* for export content (EN/DE text actually returned, not just the BS fallback) | Same InMemory-migration limitation as `localize-backend-literal-fallbacks`'s evidence pack — this sandbox has no `RBBH_TEST_SQLSERVER`, so the project's own `[SqlServerFact]`-gated tests that would prove this don't run here either. | A real SQL Server-backed CI run |
| `docs/HARDCODED-BUSINESS-VALUES-INVENTORY.md` update | The spec asked to update this file's "Rezident"/"Nerezident" row from EXEMPT to FIXED, but the file doesn't exist on this branch — it was added by the still-unmerged `feat/remove-hardcoded-business-values` branch (RBBHDT-569). Not created here to avoid inventing an out-of-context partial copy; whoever merges both branches should reconcile this row. | Merge-time review of both branches |

## For the reviewer

- `ExcelImportSchema.FindRegistryHeaderRow`'s behavior change (dropping the exact title-text comparison, keeping only the structural "lone non-formula cell in row 1" signal) is the one change in this PR outside the spec's listed files — it was *required* for `RegistryExcelExporter.LegalTitle`/`PhysicalTitle` to become language-dependent without breaking a BS-exported file being re-imported under a different UI language. Worth independent confirmation that this doesn't weaken file-type detection in a way that matters (the subsequent header-content validation still rejects a genuinely unrelated file either way).
- Two FINREP column names (`Bilans_exponiranost_bez_Ulaganja_sredstava_poreza`, `VB_Ukupno`) were deliberately left as literals — their underscore-style naming (unlike every other header in the same array) strongly suggests a fixed external regulatory-submission-form column name rather than free UI text. Flagging for a human with FINREP domain knowledge to confirm or correct.
- `"Limiti"` was exported in two places (`LimitController.cs` and `ReportService.cs`) with identical literal text; both now resolve from the same shared key (`workbook.export.limit.sheet`), deduplicating what was previously two independently-maintained copies of the same string.
