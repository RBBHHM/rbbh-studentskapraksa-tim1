## Source of truth

- **Ticket:** RBBHDT-569
- **Spec:** `.sdlc/tasks/remove-hardcoded-business-values/spec.md`

## Changes

- Added two new `IsSystemRequired` code-list categories (`UNLOCK_REQUEST_STATUS`, `RECORD_STATUS_LEGEND`), seeded by migration `20261208121346_SeedUnlockRequestAndRecordStatusCodebooks`, plus a new `codes.delete.system-required` runtime message key (BS/EN/DE, both in the static catalogs and the `LanguagePacks` codebook).
- `Period.razor`'s unlock-request status filter now sources its options from `UNLOCK_REQUEST_STATUS` via the existing `References.OptionsAsync(...)` pattern (`Limits.razor`'s pattern), instead of a hardcoded `string[]`.
- `Guide.razor`'s record-status legend now sources its entries from `RECORD_STATUS_LEGEND` the same way.
- `CodeListService.DeletionBlockers` now blocks deleting a single row of *any* `IsSystemRequired` category, not just the two category-level protections (`Languages`/`LanguagePacks`) that already existed — closes a gap the fix exposed.
- Emptied `FrontendSourceGuardTests.KnownHardcodedBusinessLists` — the two previously-tracked debt entries (`Period.razor|Statuses`, `Guide.razor|States`) are gone.
- Extended the `BrowserHostProgram` fixture seed, `period.spec.ts`, `shell-profile-guide.spec.ts`, and `CodeListServiceTests` to cover the new categories and the new deletion guard.
- Published `docs/HARDCODED-BUSINESS-VALUES-INVENTORY.md` (RBBHDT-569 AC1: the full inventory — what's fixed, what was already compliant, and what's intentionally exempt with rationale) and a runbook subsection in `docs/ONBOARDING.md` (AC5: how to add a code-list value without a code change). Updated `docs/FRONTEND-COVERAGE.md` and `README.md`'s localization key count accordingly.

## Verification

**Evidence pack:** `.sdlc/tasks/remove-hardcoded-business-values/evidence.md` (revision `0ba1165`, one commit behind the pushed HEAD due to the evidence pack's own chicken-and-egg self-reference — no further content changes since)

| Check | Result |
|---|---|
| Lint (Roslyn analyzers) | pass |
| Build | pass (`dotnet build -c Release -p:RunAnalyzers=true`) |
| Tests — Backend unit | 385/387 passed (2 pre-existing failures, confirmed unrelated and present on `development` HEAD before this change) |
| Tests — Backend integration | 355/472 passed, 109 skipped (no `RBBH_TEST_SQLSERVER` in this sandbox), 8 failed (7 of 8 pre-existing and unrelated, confirmed against `development` HEAD; all `CodeList*` integration tests pass) |
| Tests — Frontend unit | 277/278 passed (1 pre-existing failure, confirmed unrelated and present on `development` HEAD) |
| Coverage | no local threshold enforced; CI reports Cobertura coverage |
| Dependency CVE scan | 1 pre-existing moderate advisory (`Microsoft.AspNetCore.WebUtilities` 2.3.0, transitive, test-only), present on `development` HEAD |
| Secret scan | not wired locally — gated by CI's full-history credential scanner at publication |

**Not verified:** E2E Playwright (`period.spec.ts`, `shell-profile-guide.spec.ts`) — this sandbox cannot download the Chromium binary Playwright needs (`npx playwright install chromium` fails with `UNABLE_TO_GET_ISSUER_CERT_LOCALLY`; `npm ci` succeeded). SAST (CodeQL) is CI-only per project convention.

## Review notes

- The new migration's raw SQL targets the *current* schema (`CODELIST_DEFINITIONS`/`CODELIST_VALUES` with slot columns `ID15`/`ID17`/etc., read directly from `ConnectedPartiesDbContextModelSnapshot.cs`), not the older friendly column names the spec's pattern-reference migration (`AddRuntimeLocalizationCodebooks`) used before later migrations renamed them — worth a second look given how easy it'd be to copy the old names by mistake.
- Caught and fixed during verification: the new resource key was initially `codes.delete.system_required` (underscore). `RBI.Localization`'s startup key-format validator only allows hyphens, so the bad key broke every `WebApplicationFactory`-based frontend test, not just localization ones, until renamed to `codes.delete.system-required`.
- Dropdown/legend display order now follows `GetDropdownByKategorija`'s existing `OrderBy(Naziv)` (alphabetical-by-label) instead of the previous fixed array order — intentional, consistent with every other code-list-driven dropdown in the app (flagged in the spec's Blast Radius), not a regression.
- Per the spec's "Out of Scope": `RolePermissionMatrix.cs` (role→permission grants) and the duplicated "Rezident"/"Nerezident" literals were investigated and deliberately left alone — rationale is in `docs/HARDCODED-BUSINESS-VALUES-INVENTORY.md`.
