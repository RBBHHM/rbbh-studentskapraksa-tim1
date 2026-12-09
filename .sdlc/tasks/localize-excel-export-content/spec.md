---
id: spec-localize-excel-export-content
status: in-progress
created: 2026-12-09
---

# Specification: Localize Excel export headers, sheet titles, and value labels

## Context

Follow-up to RBBHDT-569, from the same full-project hardcoded-text audit as
`localize-backend-literal-fallbacks` (see that spec's Context for the audit background — no
dependency between the two, this one is independent and larger).

The audit found a systemic gap: every Excel export endpoint in the backend builds its workbook's
sheet title, column headers, and some cell values (`"Rezident"/"Nerezident"`) from raw Bosnian
string literals, instead of `BackendMessages.Message(...)` like the rest of the backend. A user
downloads and opens these `.xlsx` files directly — the content is as user-facing as any API
response body or UI label, so per `docs/ONBOARDING.md`'s "No hardcoded text" rule, it needs the
same treatment. This was previously tracked as EXEMPT ("follow-up candidate") for the
`"Rezident"/"Nerezident"` duplication specifically in
`docs/HARDCODED-BUSINESS-VALUES-INVENTORY.md`; this story resolves that follow-up and extends the
fix to every other literal in the same export code paths.

One file (`Backend/BL/Services/ReportService.cs`) already has the *correct* pattern for a related
case (`ReportWorksheetName`, lines 354-358, 364, 697-698) — sheet names resolved through
`BackendMessages.Message(key).Trim()` with a length/invalid-character-safe literal fallback. This
story applies the same idea (resource-key-driven content, `BackendMessages.Message(...)` at the
point of use) to every other export, but does **not** need the length-safety wrapper for column
headers and cell values (only sheet *names* have Excel's 31-character/invalid-character
constraint — `RegistryExcelExporter.SafeSheetName` already truncates/sanitizes any sheet name
passed to `RegistryExcelExporter.Create`, so a translated header or cell value needs no special
handling).

**Design decision — export language:** every export endpoint already runs through
`BackendLocalizationFilter` (registered in `ControllersExtensions.cs:9`), which installs the
per-request `LANGUAGE_PACKS` pack into `BackendMessages`'s `AsyncLocal` scope from the request's
`Accept-Language` header before the controller action runs (confirmed pattern: `ReportService.cs`
already calls `BackendMessages.Message(...)` inside export-building code and gets request-language
text). So no new plumbing is needed — replacing a literal with `BackendMessages.Message("key")`
inside any of the files below automatically produces a workbook in the requesting user's current
UI language, exactly like every other backend response already does.

## Architecture Approach

1. Add a shared set of `common.*` resource keys for field labels and value labels that repeat
   across multiple export endpoints (`Naziv`, `Porezni broj`, `FBA ID`, `Datum od`, `Datum do`,
   `Kreirao`, `Kreirano`, `Izmijenio`, `Izmijenjeno`, `Verifikovao`, `Verifikovano`, `Komentar`) —
   one key per concept, reused everywhere it appears, instead of a new key per
   controller/occurrence. This matches the existing convention (`common.status`, `common.yes`,
   `common.no` already exist and are shared this way across unrelated features).
2. **Reuse three keys that already exist** (found during this story's investigation — do not
   recreate them): `person.resident` (BS "Rezident"/EN "Resident"/DE "Ansässig"),
   `person.nonresident` (BS "Nerezident"/EN "Non-resident"/DE "Nicht ansässig"), and
   `person.residency` (BS "Rezidentnost") — see `Backend/Migrations/Resources/CodebookLanguageCatalog.json:529,533-534,1327,1332,1789,1801,1984,1989`
   for their existing translations. Also reuse `common.status`, `common.yes`, `common.no`,
   `workbook.value.empty` (all already seeded).
3. Add new, export-specific keys for headers/titles that don't generalize (e.g. `"Tip limita"`,
   `"Odobreni limit"`, sheet title `"Kapital"`) — one migration seeds all of them.
4. Replace every literal string identified below with the matching `BackendMessages.Message(key)`
   call, in place, with no other logic change.
5. `RegistryExcelExporter.LegalTitle`/`PhysicalTitle` (currently `internal const string`) become
   `internal static string` properties that call `BackendMessages.Message(...)` — a `const` cannot
   hold a runtime-resolved value, so the declaration type must change; every existing call site
   (`RegistryExcelExporter.LegalTitle`/`.PhysicalTitle`, used as a plain value) is unaffected by
   this signature change.
6. `RegistryExcelExporter.SetValue`'s boolean branch (line 89, `cell.Value = boolean ? "Da" : "Ne"`)
   switches to `BackendMessages.Message("common.yes")`/`BackendMessages.Message("common.no")` —
   this is a shared, generic helper used by every export, so this one change fixes every
   boolean-valued export cell across the whole codebase in one place.

## Files to Modify

| File Path | Change Description | Target Function/Component |
|-----------|-------------------|---------------------------|
| `Backend/Helpers/Excel/RegistryExcelExporter.cs` | Line 8-9: `LegalTitle`/`PhysicalTitle` become `internal static string LegalTitle => BackendMessages.Message("workbook.export.legal.title");` / `PhysicalTitle => BackendMessages.Message("workbook.export.physical.title");`. Line 89: `"Da"`/`"Ne"` → `BackendMessages.Message("common.yes")`/`BackendMessages.Message("common.no")`. | `LegalTitle`, `PhysicalTitle`, `SetValue(IXLCell, object?)` |
| `Backend/API/Controllers/CapitalController.cs` | Lines 53-56: sheet title `"Kapital"` → `BackendMessages.Message("workbook.export.capital.title")`; headers `["Osnovni kapital", "Regulatorni kapital", "Dopunski kapital", "Vrijedi od", "Vrijedi do"]` → the matching new/shared keys (see table below). | `Export()` |
| `Backend/API/Controllers/LegalEntityController.cs` | Lines 61-71: header array and the inline `item.IsResident ? "Rezident" : "Nerezident"` → resource keys (reuse `person.resident`/`person.nonresident` for the value; new/shared keys for headers). | `Export()` |
| `Backend/API/Controllers/LimitController.cs` | Lines 48-52: header array and `item.IsResident ? "Rezident" : "Nerezident"` → resource keys, same approach as `LegalEntityController`. | `Export([FromQuery] long?, [FromQuery] string?, [FromQuery] DateTime?)` |
| `Backend/API/Controllers/RelatedPersonController.cs` | Line 90: the 29-entry header array passed to `RegistryExportOrder.Physical<string>([...])` → resource keys (reuse shared `common.*`/`person.*` keys where the concept matches a Capital/LegalEntity/Limit header; add new keys for physical-person-specific headers). Row values (`item.ResidencyLabel`, `item.StatusLabel`, etc., line 92) are already resolved through the service layer — verify during implementation that they already route through `BackendMessages`/a code list and leave them unchanged if so (per the backend audit, no violation was found in `RelatedPersonService.cs`'s DTO mapping). | `Export()` |
| `Backend/API/Controllers/CodeListController.cs` | Line 419: `RegistryExcelExporter.Create("Šifrarnik", ["Vrijednost"], ...)` → `BackendMessages.Message("workbook.export.codelist.title")` and `[BackendMessages.Message("common.value")]` (new key — "Vrijednost"/"Value"/"Wert"; check first whether a `common.value`-equivalent key already exists elsewhere in `CodebookLanguageCatalog.json` before adding a new one, since this is a very generic term). | `Export(string, CancellationToken)` |
| `Backend/BL/Services/ReportService.cs` | Lines 825-830 (`BuildLimitsExcel`): sheet title `"Limiti"` and header array → resource keys (reuse the same keys as `LimitController`'s own `"Limiti"` export at `LimitController.cs:49` — these are duplicate literals for the same concept, so this story also deduplicates them onto one shared key per header). `item.IsResident ? "Rezident" : "Nerezident"` (line 830) → `person.resident`/`person.nonresident`. Lines 832-835 (`GenerateExposureExcel`): sheet name literal `"Izvještaj"` → `BackendMessages.Message("workbook.export.generic.sheet")` (a safe short fallback name is NOT needed here the way `ReportWorksheetName` needs one, because this is a fixed short literal today — but check during implementation whether the translated EN/DE text still fits the sheet-name rules in `RegistryExcelExporter.SafeSheetName`/`XLWorkbook`'s own 31-char limit, and wrap with `ReportWorksheetName`-style truncation if not). Lines 853-863: header arrays → resource keys. | `BuildLimitsExcel(List<LimitExportRow>)`, `GenerateExposureExcel(List<ExposureSnapshotRow>, bool, string)` |
| `Backend/BL/Services/ReportService.Fba.cs` | Line 198: sheet cell title `"Registar povezanih lica i lica u posebnom odnosu sa Bankom"` → `BackendMessages.Message("workbook.export.fba.title")`. Lines 209-216: header array → resource keys. | `CreateFbaWorkbook(FbaMonthlySnapshot)` |
| `Backend/Migrations/<timestamp>_SeedExcelExportLocalizationResources.cs` | New migration, same shape as `Backend/Migrations/20261208093000_SeedRegulatoryReportPageResources.cs`: `Up` inserts every new key (×3 languages) from the table below into `CODELIST_VALUES` under `LANGUAGE_PACKS` with the idempotent `WHERE NOT EXISTS` guard; `Down` is the same documented no-op. | `Up(MigrationBuilder)` / `Down(MigrationBuilder)` |
| `docs/HARDCODED-BUSINESS-VALUES-INVENTORY.md` | Update the `"Rezident"/"Nerezident" label` row's Status from `EXEMPT (follow-up candidate)` to `FIXED`, with a note that it's now resolved via the existing `person.resident`/`person.nonresident` keys across all export call sites. | n/a (documentation) |

## Data and Contract Mappings

Shared keys to reuse (already seeded — confirm exact spelling against
`Backend/Migrations/Resources/CodebookLanguageCatalog.json` before use, do not reseed):

| Key | Existing BS value | Used for |
|---|---|---|
| `person.resident` | Rezident | Every `IsResident ? ... : ...` true-branch across exports |
| `person.nonresident` | Nerezident | Every `IsResident ? ... : ...` false-branch across exports |
| `person.residency` | Rezidentnost | "Rezidentnost" column header |
| `common.status` | Status | "Status" column header |
| `common.yes` / `common.no` | Da / Ne | `RegistryExcelExporter.SetValue`'s boolean branch |
| `workbook.value.empty` | prazno | (already used elsewhere — not directly needed here, listed for completeness since it's in the same key family) |

New keys to seed (BS source text taken verbatim from the literals found; add EN and DE
translations in the migration matching the terminology/tone already established by the existing
keys above and by `Backend/Migrations/20261208093000_SeedRegulatoryReportPageResources.cs`'s
EN/DE columns — e.g. "Datum od"/"Datum do" should translate the same way `guide.legal.point4`'s
"Valid-from"/"valid-to" phrasing already does elsewhere in the catalog):

| Key | BS source text | Where used |
|---|---|---|
| `workbook.export.legal.title` | Pravna lica | `RegistryExcelExporter.LegalTitle` |
| `workbook.export.physical.title` | Fizička lica | `RegistryExcelExporter.PhysicalTitle` |
| `workbook.export.capital.title` | Kapital | `CapitalController.Export` sheet title |
| `workbook.export.codelist.title` | Šifrarnik | `CodeListController.Export` sheet title |
| `workbook.export.generic.sheet` | Izvještaj | `ReportService.GenerateExposureExcel` sheet name |
| `workbook.export.fba.title` | Registar povezanih lica i lica u posebnom odnosu sa Bankom | `ReportService.Fba.cs`'s `CreateFbaWorkbook` title cell |
| `common.name` | Naziv | Capital/LegalEntity/Limit export headers ("Naziv") |
| `common.tax-number` | Porezni broj | LegalEntity/Limit export headers |
| `common.fba-id` | FBA ID | LegalEntity/Limit/RelatedPerson export headers |
| `common.date-from` | Datum od | LegalEntity/Limit/RelatedPerson export headers; also Capital's "Vrijedi od" (confirm during implementation whether "Vrijedi od"/"Vrijedi do" should share this key or get their own `common.valid-from`/`common.valid-to` — they are a slightly different concept, "valid from" vs "date from"; default to separate keys unless build-task finds they're interchangeable in existing UI copy) |
| `common.date-to` | Datum do | same as above |
| `common.valid-from` | Vrijedi od | `CapitalController` headers |
| `common.valid-to` | Vrijedi do | `CapitalController` headers |
| `common.created-by` | Kreirao | all export headers with a "Kreirao" column |
| `common.created-at` | Kreirano | all export headers with a "Kreirano" column |
| `common.modified-by` | Izmijenio | all export headers with an "Izmijenio" column |
| `common.modified-at` | Izmijenjeno | all export headers with an "Izmijenjeno" column |
| `common.verified-by` | Verifikovao | all export headers with a "Verifikovao" column |
| `common.verified-at` | Verifikovano | all export headers with a "Verifikovano" column |
| `common.comment` | Komentar | Limit export headers |
| `common.value` | Vrijednost | `CodeListController.Export` header — **check for an existing equivalent key first; skip adding if one already exists** |
| `workbook.export.capital.core` | Osnovni kapital | Capital/LegalEntity/Limit headers |
| `workbook.export.capital.regulatory` | Regulatorni kapital | same |
| `workbook.export.capital.supplementary` | Dopunski kapital | `CapitalController` only |
| `workbook.export.capital.date` | Datum kapitala | `LimitController` header |
| `workbook.export.legal.tin` | Porezni broj | *(reuse `common.tax-number` instead — do not duplicate)* |
| `workbook.export.legal.matbroj` | Matbroj | LegalEntity/Limit headers |
| `workbook.export.legal.matični-broj` | Matični broj | Limit export header (note: distinct from "Matbroj" in the same row — both exist as separate literals today, confirm with a human only if this looks like unintentional duplication; otherwise keep as two keys) |
| `workbook.export.legal.gcc-number` | GCC broj | LegalEntity header |
| `workbook.export.legal.gcc-name` | GCC naziv | LegalEntity header |
| `workbook.export.legal.large-exposure` | Velika izloženost | LegalEntity header |
| `workbook.export.legal.connection-basis` | Osnov povezanosti | LegalEntity header |
| `workbook.export.legal.connection-description` | Opis povezanosti | LegalEntity header |
| `workbook.export.legal.connected-with-bank` | Povezano lice s Bankom | LegalEntity/RelatedPerson headers |
| `workbook.export.limit.type` | Tip limita | Limit headers |
| `workbook.export.limit.approved` | Odobreni limit | Limit headers |
| `workbook.export.limit.max-expected-utilization` | Maksimalna očekivana utilizacija | Limit headers |
| `workbook.export.limit.expected-utilization-deadline` | Rok očekivane utilizacije | Limit headers |
| `workbook.export.limit.exposure-limit` | Limit izloženosti | `ReportService.GenerateExposureExcel` headers |
| `workbook.export.limit.current-exposure` | Trenutna izloženost | same |
| `workbook.export.limit.currency` | Valuta | same |
| `workbook.export.limit.regulatory-reporting` | Regulatorno izvještavanje | same (`isFinrep` branch) |
| `workbook.export.limit.exposure-no-tax-investments` | Bilans_exponiranost_bez_Ulaganja_sredstava_poreza | same (`isFinrep` branch — verify whether this internal-looking identifier should be localized at all or is a fixed regulatory-form field name; flag for a human decision if build-task finds it's a fixed external-reporting-form column name) |
| `workbook.export.limit.vb-total` | VB_Ukupno | same (same caveat as above) |
| `common.first-name` | Ime | RelatedPerson headers |
| `common.last-name` | Prezime | RelatedPerson headers |
| `workbook.export.person.jmbg` | JMBG | RelatedPerson headers |
| `workbook.export.person.passport-number` | Broj pasoša | RelatedPerson headers |
| `workbook.export.person.special-relation-basis` | Osnov posebnog odnosa | RelatedPerson headers |
| `workbook.export.person.no-family-declaration` | Izjava bez članova porodice | RelatedPerson headers |
| `workbook.export.person.special-relationship-with-bank` | Poseban odnos s Bankom | RelatedPerson headers |
| `workbook.export.person.special-contract` | Poseban ugovor | RelatedPerson headers |
| `workbook.export.person.malus-clawback` | Malus & Clawback | RelatedPerson headers |
| `workbook.export.person.identified-staff` | Identifikovani zaposlenik | RelatedPerson headers |
| `workbook.export.person.related-jmbg` | JMBG povezanog lica | RelatedPerson headers |
| `workbook.export.person.related-passport` | Pasoš povezanog lica | RelatedPerson headers |
| `workbook.export.person.related-fba-id` | FBA ID povezanog lica | RelatedPerson headers |
| `workbook.export.person.special-relation-basis-description` | Opis osnova posebnog odnosa | RelatedPerson headers |
| `workbook.export.person.related-name` | Ime i prezime povezanog lica | RelatedPerson headers |
| `workbook.export.person.relation-basis-description` | Opis zakona za osnov povezanosti | RelatedPerson headers |
| `workbook.export.fba.row-number` | Redni broj | FBA workbook headers |
| `workbook.export.fba.id` | ID / FBA | FBA workbook headers |
| `workbook.export.fba.identification-number` | Identifikacijski/matični broj | FBA workbook headers |
| `workbook.export.fba.name` | Naziv / Ime i prezime | FBA workbook headers |
| `workbook.export.fba.connection-basis` | Osnov povezanosti prema novom ZoB-u i pratećim Odlukama | FBA workbook headers |
| `workbook.export.fba.special-relationship-with-bank` | Lice u posebnom odnosu sa bankom | FBA workbook headers |
| `workbook.export.fba.nkf` | NKF | FBA workbook headers |
| `workbook.export.fba.prokuristi` | Prokuristi | FBA workbook headers |
| `workbook.export.fba.no-family-declaration` | Izjava o nepostojanju članova obitelji | FBA workbook headers |
| `workbook.export.fba.special-contract` | Poseban ugovor (8) | FBA workbook headers |
| `workbook.export.fba.dpd` | DPD | FBA workbook headers |
| `workbook.export.fba.references` | Sadržaj referentnih članova ZoB | FBA workbook headers |

This list was built from the literals found during the audit's backend sweep; while implementing,
re-grep each file listed under "Files to Modify" immediately before editing (literals can shift
line numbers between the audit and implementation) to catch any literal this table missed, and
extend the migration with any additional key found rather than leaving it hardcoded.

## Key Patterns to Follow

| Pattern | Reference Implementation |
|---------|------------------------|
| Resource-key-driven sheet name with length/char safety | `Backend/BL/Services/ReportService.cs:354-358` (`ReportWorksheetName`) |
| Resource-key-driven workbook title/summary cell | `Backend/BL/Services/ReportService.cs:366,368,847` |
| Migration seeding new `LANGUAGE_PACKS` rows | `Backend/Migrations/20261208093000_SeedRegulatoryReportPageResources.cs` |
| Shared field-label key reused across unrelated features | `common.status` (`CodebookLanguageCatalog.json:150,1079,1736`) |

## Existing Code to Reuse

| Existing Asset | Location | How to Reuse | Why Not Create New |
|---------------|----------|--------------|-------------------|
| `person.resident` / `person.nonresident` / `person.residency` resource keys | `Backend/Migrations/Resources/CodebookLanguageCatalog.json:529,533-534` (+ EN/DE) | Call `BackendMessages.Message("person.resident")` / `.Message("person.nonresident")` / `.Message("person.residency")` wherever a literal `"Rezident"`/`"Nerezident"`/`"Rezidentnost"` is found | Already fully translated BS/EN/DE and already used elsewhere in the app for the exact same concept — recreating them as new export-specific keys would fragment translations that must stay in sync |
| `common.status`, `common.yes`, `common.no` | same file, lines 141,150,153 (+EN/DE) | Call `BackendMessages.Message(...)` directly | Same reasoning — generic, already-translated, reused concepts |
| `RegistryExcelExporter.Create`/`SafeSheetName` | `Backend/Helpers/Excel/RegistryExcelExporter.cs:17-109` | No change to its structure — only the literal values passed into it and its one internal `"Da"/"Ne"` branch change | Already the correct shared workbook-building abstraction; this story only changes what strings flow *into* it |
| `ReportWorksheetName` helper | `Backend/BL/Services/ReportService.cs:354-358` | Reuse directly for `GenerateExposureExcel`'s `"Izvještaj"` sheet name if the translated text risks exceeding Excel's sheet-name constraints | Already solves exactly this problem for two other sheets in the same file |

## Verification Criteria

### Component Tests (CT)
| Test Name | ITPF Test Type | What it verifies | Risk mitigated | BAC |
|-----------|----------------|------------------|----------------|-----|
| `RegistryExcelExporter_LegalTitle_ResolvesFromLanguagePack` | Functional | `RegistryExcelExporter.LegalTitle` returns `BackendMessages.Message("workbook.export.legal.title")`'s value, not a hardcoded literal | Regression reintroduces a `const` literal | BAC-1 |
| `RegistryExcelExporter_SetValue_BooleanCell_UsesLocalizedYesNo` | Functional | A `bool` value written via `Create(...)` renders the current language's `common.yes`/`common.no` text, not always `"Da"/"Ne"` | Every boolean export column silently stays Bosnian-only regardless of request language | BAC-1 |
| `CapitalController_Export_HeadersMatchCurrentLanguagePack` | Functional | For `Accept-Language: EN`, the exported workbook's header row equals the English translations of the new/shared keys, not the Bosnian literals | The most common review miss — a key added to the migration but a controller left on the old literal | BAC-1 |
| `LegalEntityController_Export_ResidencyColumn_UsesSharedResidentKeys` | Functional | The `"Rezident"/"Nerezident"` column resolves via `person.resident`/`person.nonresident`, matching exactly the text used elsewhere in the app for the same concept (cross-check against `RelatedPersonController`'s existing, already-correct `ResidencyLabel`) | Two different literal spellings for the same concept drift apart over time | BAC-2 |
| `LimitController_Export_HeadersAndResidencyLocalized` | Functional | Same shape as the LegalEntity test, for `LimitController.Export` | Same risk, different endpoint | BAC-1 |
| `RelatedPersonController_Export_HeadersMatchCurrentLanguagePack` | Functional | Header array resolves from resource keys for `Accept-Language: DE` | Same risk, DE specifically (most likely to be missed since it's the least-used locale in manual testing) | BAC-1 |
| `CodeListController_Export_TitleAndHeaderLocalized` | Functional | `Export(kategorija, ct)`'s sheet title/header resolve from resource keys | Same risk, smallest endpoint — easy to accidentally skip during implementation | BAC-1 |
| `ReportService_BuildLimitsExcel_HeadersAndResidencyLocalized` | Functional | Same shape as the controller tests, for the duplicate `"Limiti"` export inside `ReportService` | Confirms the deduplication onto shared keys didn't just move the literal, and that both `LimitController` and `ReportService`'s "Limiti" exports stay visually identical after the fix | BAC-1, BAC-2 |
| `ReportService_GenerateExposureExcel_SheetNameAndHeadersLocalized` | Functional | Sheet name and both header variants (`isFinrep` true/false) resolve from resource keys | Same risk; the `isFinrep` branch is easy to only half-fix | BAC-1 |
| `ReportServiceFba_CreateFbaWorkbook_TitleAndHeadersLocalized` | Functional | FBA workbook title cell and all 15 headers resolve from resource keys | Same risk for the largest single header array in the audit | BAC-1 |

### System / Integration Tests (ST · SIT)
| Test Name | ITPF Test Type | What it verifies | Risk mitigated | BAC |
|-----------|----------------|------------------|----------------|-----|
| `LegalEntityExport_EndToEnd_ReturnsWorkbookInRequestLanguage` | Functional | `GET api/legal-entities/export` with `Accept-Language: EN` (through a `WebApplicationFactory`-hosted client) returns a `.xlsx` whose header row, read back with ClosedXML, contains the English column names | The per-request language pack doesn't actually apply inside a real controller action, not just in the unit-tested service method | BAC-1 |

### Acceptance Verification (UAT)
| Test Name | ITPF Test Type | What it verifies | Risk mitigated | BAC |
|-----------|----------------|------------------|----------------|-----|
| `Manual_SwitchLanguageAndExportEachRegistry` | Manual | For each of the three UI languages, exporting Legal Entities, Related Persons, Limits, and Capital produces a workbook with headers in that language and no leftover Bosnian text | Automated tests check individual endpoints; this confirms the full, user-visible before/after across the whole feature | BAC-1, BAC-2 |

## Blast Radius

- **Files directly modified:** `Backend/Helpers/Excel/RegistryExcelExporter.cs`, `Backend/API/Controllers/CapitalController.cs`, `Backend/API/Controllers/LegalEntityController.cs`, `Backend/API/Controllers/LimitController.cs`, `Backend/API/Controllers/RelatedPersonController.cs`, `Backend/API/Controllers/CodeListController.cs`, `Backend/BL/Services/ReportService.cs`, `Backend/BL/Services/ReportService.Fba.cs`, one new migration, `docs/HARDCODED-BUSINESS-VALUES-INVENTORY.md`.
- **Dependent systems affected:** none external — exports are terminal, downloaded artifacts; no other backend/frontend code parses their header text programmatically (confirmed: import-side header parsing uses its own separate literal alias lists, explicitly kept out of scope and unrelated to export headers).
- **Regression risk:** moderate, concentrated in two places: (1) `RegistryExcelExporter.LegalTitle`/`PhysicalTitle` changing from `const` to a computed property — any code that currently uses these in a `const`-only context (e.g. an attribute argument, a `switch` pattern, or anything requiring a compile-time constant) would fail to compile; grep for every usage before changing the declaration. (2) The `"Limiti"` export existing in two places (`LimitController.cs` and `ReportService.cs`) being deduplicated onto shared keys — confirm both still produce visually identical output after the change, since any pre-existing wording difference between the two (if one exists) would otherwise silently change.

## Test Data Requirements

- **Fixtures needed:** sample `LegalEntity`/`RelatedPerson`/`Limit`/`Capital` rows already used by the existing export tests (if any exist today — check `tests/Backend.*Tests` for current `*Export*` test coverage first; if none exist, this story also adds the first ones).
- **Seed data:** the new migration is the seed for every new key; existing `person.resident`/`person.nonresident`/`common.*` keys are assumed already present in any test database that runs the full migration history.
- **Edge case data:** a `LegalEntity`/`RelatedPerson` row with `IsResident = false` (to exercise the `person.nonresident` branch, which is less commonly covered by existing fixtures than the resident case) for each of the affected controllers.

## Out of Scope

- Backend exception/`ProblemDetails` literals and the frontend `AuditChange.cs` defaults — covered by `localize-backend-literal-fallbacks`.
- `FrontendSourceGuardTests` hardening — covered by `harden-frontend-source-guard-tests`. (That story's hardened tests do not scan `Backend/`, so there is no overlap or ordering dependency.)
- Import-header alias lists (`LegalEntityService.Import.cs`, `RelatedPersonService.cs`, `LimitService.cs`) — explicitly decided to remain a fixed parsing schema, not localized.
- Any cell *value* other than the boolean yes/no and the resident/non-resident label — e.g. actual names, dates, amounts, free-text comments stay as the underlying data, unlocalized (they are data, not UI text).
