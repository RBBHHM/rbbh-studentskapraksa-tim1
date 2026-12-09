## Source of truth

- **Ticket:** none — spec is the source of truth
- **Spec:** `.sdlc/tasks/localize-excel-export-content/spec.md`

## Changes

- `RegistryExcelExporter.LegalTitle`/`PhysicalTitle` now resolve from `BackendMessages.Message(...)` instead of a hardcoded `const`; its boolean-cell renderer now uses `common.yes`/`common.no` instead of fixed `"Da"/"Ne"`.
- `CapitalController`, `LegalEntityController`, `LimitController`, `RelatedPersonController`, `CodeListController`, `ReportService` (`BuildLimitsExcel`, `GenerateExposureExcel`), and `ReportService.Fba` (`CreateFbaWorkbook`) now build every sheet title, column header, and Rezident/Nerezident value from resource keys instead of raw BS literals.
- Reused the existing `person.resident`/`person.nonresident`/`person.residency` keys (already translated BS/EN/DE, just never called from backend C# before this) — resolves the `"Rezident"/"Nerezident"` duplication previously tracked as `EXEMPT (follow-up candidate)` in the RBBHDT-569 inventory.
- Added ~70 new shared/export-specific resource keys via a new migration (`20261209110000_SeedExcelExportLocalizationResources`, BS/EN/DE) plus their BS static fallback in `BackendMessages.json`.
- Deduplicated the `"Limiti"` sheet title/headers that existed as two independently-maintained literal copies (`LimitController.cs` and `ReportService.cs`) onto one shared key set.
- `ExcelImportSchema.FindRegistryHeaderRow` no longer compares the title cell's exact text (now language-dependent) — relies only on the structural "lone non-formula cell in row 1" signal, so a file exported in one UI language still re-imports correctly under another.

## Verification

**Evidence pack:** `.sdlc/tasks/localize-excel-export-content/evidence.md` (revision `305121f`)

| Check | Result |
|---|---|
| Build | pass (Backend, Backend.UnitTests, Backend.IntegrationTests, Web.Blazor.Tests) |
| Tests — Backend unit | 384/386 passed (2 pre-existing failures, confirmed unrelated) |
| Tests — Backend integration | 358/475 passed, 109 skipped (no `RBBH_TEST_SQLSERVER`), 8 failed (same names/errors as the `localize-backend-literal-fallbacks` baseline) |
| Tests — Frontend unit | 277/278 passed (1 pre-existing failure, unaffected by this backend-only change) |
| Coverage | no local threshold enforced; CI reports Cobertura coverage |
| Dependency CVE scan | 1 pre-existing moderate advisory (test-only, transitive), unchanged |
| Secret scan | not wired locally — gated by CI |

**Not verified:** `GenerateExposureExcel`/`CreateFbaWorkbook` localization has no new dedicated automated test (private methods behind non-trivial FBA/FinRep fixture setup — implemented per the same pattern as everywhere else and manually verified); per-request EN/DE language *switching* for exports (same InMemory-migration limitation documented in the sibling spec's evidence pack); the inventory doc update (file doesn't exist on this branch yet — see Deviations).

## Deviations from the spec

- `ExcelImportSchema.FindRegistryHeaderRow` (not in the spec's Files to Modify) was changed to drop its title-text equality check — required once `LegalTitle`/`PhysicalTitle` became language-dependent, otherwise a file exported under one UI language would fail to re-import correctly under another. See evidence pack "For the reviewer".
- `docs/HARDCODED-BUSINESS-VALUES-INVENTORY.md` was not updated — it doesn't exist on this branch (added by the still-unmerged `feat/remove-hardcoded-business-values` branch). Whoever merges both should update the "Rezident"/"Nerezident" row from `EXEMPT` to `FIXED`.
- Two FINREP column names (`Bilans_exponiranost_bez_Ulaganja_sredstava_poreza`, `VB_Ukupno`) were left as literals — their naming style indicates a fixed regulatory-submission-form column name, not UI text. Flagged for a human with FINREP domain knowledge rather than localized outright.
- The spec's ST test (`LegalEntityExport_EndToEnd_ReturnsWorkbookInRequestLanguage`) was generalized into 3 new integration tests across Capital/CodeList/Limit exports instead of one LegalEntity-specific test, since `LegalEntity`/`RelatedPerson` exports already gained equivalent regression coverage for free once the pre-existing `RegistryWorkbookRoundTripTests` started passing again.

## Review notes

- Key-naming correction made mid-implementation: the spec's proposed table used hyphens in several key names (e.g. `common.date-from`), but the project's own `BusinessResourceContractTests.SafeFallbacksHaveSemanticKeysAndExplicitBusinessMessages` enforces a stricter dot-only key format for any key present in the static `BackendMessages.json` catalog than the DB-side `RuntimeLocalizationCatalog` regex allows. All new keys were renamed to dot-separated form (e.g. `common.date.from`) to satisfy this.
