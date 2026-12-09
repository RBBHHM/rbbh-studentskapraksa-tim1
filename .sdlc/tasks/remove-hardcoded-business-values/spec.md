---
id: spec-remove-hardcoded-business-values
status: in-progress
created: 2026-12-08
jira: RBBHDT-569
---

# Specification: Ukloniti hardkodirane poslovne vrijednosti i uvesti centralizovane šifrarnike

## Context

RBBHDT-569 asks the team to find and remove hardcoded business values (roles, permissions,
statuses, limit types, DA/NE values, dropdown values, validation messages, business
classifications) from the frontend and backend, so that every business option list is driven
by a code list (šifarnik) or configuration, with a build-time check that stops new hardcoded
options from being reintroduced, and documentation for adding new values without a code change.

Direct-mode task (no plan/PRD pipeline exists in this repository). Full-codebase research
(see Architecture Approach) showed the premise behind the ticket is largely **already true**:
the project has a mature `CodeList`/`CodeListDefinition` šifarnik infrastructure, a build-time
guard (`FrontendSourceGuardTests`), and roles/permissions/limit types/validation messages are
already centralized. Concretely:

- `docs/FRONTEND-COVERAGE.md` already records "No hardcoded select/checkbox options | VERIFIED
  | Guard test; **two entries remain on a tracked allowlist** (Period `Statuses`, Guide `States`)".
- `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs` has a
  `KnownHardcodedBusinessLists` allowlist with exactly those two entries and the comment
  "tracked debt: remove it when the list is served by a code list."
- Roles (`ApplicationAccessRoles`), permissions (`ApplicationPermissions`) and validation
  messages (`BackendMessages.Message(...)`) are already centralized/DB-backed or
  resource-key-driven; limit types and connection-basis values already come from the
  `VRSTE_LIMITA` / `OSNOV_POVEZANOSTI` / `OSNOV_POSEBNOG_ODNOSA` code lists.

This story's job is therefore narrow and concrete: eliminate the last two tracked hardcoded
lists so the guard test's allowlist becomes empty, close a related gap in the deletion-safety
logic that the fix exposes, write the missing "how to add a value without a deploy" runbook
(AC5), and publish the full inventory (AC1) — explicitly recording the items that were
investigated and found to be **already compliant or intentionally out of scope**, with
reasoning, so the ticket's inventory requirement is satisfied without silently expanding this
story's blast radius into unrelated security-sensitive code.

**Design decision (confirmed with the reporter):** both tracked lists are converted to
code-list-backed dropdowns, matching the guard test's own stated remediation path, rather than
documented as permanent exceptions.

## Architecture Approach

### What was investigated and found already compliant (no change)

| Area | Finding | Evidence |
|---|---|---|
| Roles | Centralized in `ApplicationAccessRoles` constants + DB `Roles`/`UserRoles` tables; `ONBOARDING.md`: "Roles are data." No `[Authorize(Roles=...)]` literals found. | `Backend/Helpers/Constants/ApplicationAccessRoles.cs` |
| Permissions | Centralized in `ApplicationPermissions` constants, granted per user via DB. | `Backend/Helpers/Constants/ApplicationPermissions.cs` |
| Limit types | Already a code list (`VRSTE_LIMITA`), consumed via `ReferenceOption`/`OptionsAsync`. | `Frontend/Components/Pages/Limits.razor:202` |
| Connection basis | Already code lists (`OSNOV_POVEZANOSTI`, `OSNOV_POSEBNOG_ODNOSA`). | `Frontend/Components/Pages/LegalEntities.razor:204`, `PhysicalPersons.razor:310` |
| Validation messages | Already routed through `BackendMessages.Message("validation....")`, not raw literals. | `Backend/Helpers/Validators/RelatedPersonValidator.cs` |
| Dropdown/`<option>` literals | None found anywhere in `Frontend/Components` beyond the two tracked lists below (verified by the existing guard regex and direct grep). | `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs` |

### What is explicitly out of scope, with rationale (see "Out of Scope")

- `Backend/Helpers/Constants/RolePermissionMatrix.cs` (role → permission grants compiled into
  code).
- The "Rezident"/"Nerezident" label duplicated across report/export/import code and two Yes/No
  radio forms.
- The `Indicator.razor` icon/tone vocabulary switch.

### What this story fixes

Two static business lists remain in frontend source, each tracked as an explicit, named debt
item in the existing guard test:

1. **`Frontend/Components/Pages/Period.razor:72`** —
   `Statuses = ["PENDING", "NEEDS_INFO", "APPROVED", "REJECTED"]`, used to populate the unlock
   request status filter `<RbiSelect>` (line 35) and to validate a status string in
   `StatusLabel` (line 87).
2. **`Frontend/Components/Pages/Guide.razor:40`** —
   `States = ["draft", "verified", "rejected", "inactive"]`, used to render the record-status
   legend in the user guide (line 23), via the `Indicator` component.

Both lists are **code-coupled** (the four unlock-request statuses are hardwired into
`PeriodWorkflow.cs`'s state transitions; the four guide states are a subset of
`Indicator.razor`'s icon switch), so they are not open business configuration the way
`VRSTE_LIMITA` is. The fix therefore sources the **set of valid codes** from a new, generic
code-list category per list — exactly the existing `OptionsAsync("CATEGORY", token)` →
`GET api/code-lists/dropdown/{category}` pattern already used by `Limits.razor` and
`LegalEntities.razor` — while the **labels stay on the existing localization resource keys**
(`T["period.status." + code]`, `T["guide.status." + code]`) so no new translation work or
new resource-key completeness risk is introduced. The two new categories are seeded via an EF
Core migration (same pattern as `AddRuntimeLocalizationCodebooks`) and marked
`IsSystemRequired = true` so the category itself cannot be deleted.

Marking the category `IsSystemRequired` only protects the **category**, not each **individual
code row**, today (`CodeListService.DeleteCategory` checks `IsSystemRequired`;
`CodeListService.Delete`/`DeletionBlockers` does not). Since these two categories are
code-coupled, deleting a single row (e.g. `"NEEDS_INFO"`) would silently remove a dropdown
option the backend logic still depends on. This story closes that gap generically — any
future system-required category benefits, not just these two — by adding a row-level blocker
in `DeletionBlockers` whenever `value.Definition.IsSystemRequired` is true.

```mermaid
flowchart LR
    subgraph Before
        A1["Period.razor: static string[] Statuses"] --> A2["&lt;option&gt; loop"]
        B1["Guide.razor: static string[] States"] --> B2["legend loop"]
    end
    subgraph After
        C1["CodeListDefinitions: UNLOCK_REQUEST_STATUS (IsSystemRequired)"] --> C2["GET api/code-lists/dropdown/UNLOCK_REQUEST_STATUS"]
        C2 --> C3["Period.razor: References.OptionsAsync(...)"] --> C4["&lt;option&gt; loop (unchanged markup)"]
        D1["CodeListDefinitions: RECORD_STATUS_LEGEND (IsSystemRequired)"] --> D2["GET api/code-lists/dropdown/RECORD_STATUS_LEGEND"]
        D2 --> D3["Guide.razor: References.OptionsAsync(...)"] --> D4["legend loop (unchanged markup)"]
    end
```

## Files to Create

| File Path | Purpose | Pattern Reference |
|-----------|---------|-------------------|
| `Backend/Migrations/<timestamp>_SeedUnlockRequestAndRecordStatusCodebooks.cs` | Idempotent `IF NOT EXISTS ... INSERT` seed of two new `IsSystemRequired = 1` code-list categories (`UNLOCK_REQUEST_STATUS`: PENDING/NEEDS_INFO/APPROVED/REJECTED; `RECORD_STATUS_LEGEND`: draft/verified/rejected/inactive) and the new `codes.delete.system_required` LanguagePacks resource (BS/EN/DE). Generate with `dotnet ef migrations add SeedUnlockRequestAndRecordStatusCodebooks --project Backend/RelatedPartiesRegister.csproj --startup-project Backend/RelatedPartiesRegister.csproj`, then replace the generated `Up`/`Down` bodies with the raw-SQL seed (there is no schema change, only data). | `Backend/Migrations/20261102231423_AddRuntimeLocalizationCodebooks.cs` (seed section), `Backend/Migrations/20261129160000_SeedCodebookDeleteMessages.cs` |
| `docs/HARDCODED-BUSINESS-VALUES-INVENTORY.md` | AC1 deliverable: the full inventory table (fixed by this story / already compliant / explicitly exempt with rationale), per "Architecture Approach" and "Out of Scope" above. | `docs/FRONTEND-COVERAGE.md` (table format) |

## Files to Modify

| File Path | Change Description | Target Function/Component |
|-----------|-------------------|---------------------------|
| `Frontend/Components/Pages/Period.razor` | Add `@inject IRelatedPersonsApi References` (same injection name/type already used by `Limits.razor:10` for this generic dropdown pattern). Remove `private static readonly string[] Statuses`. Add `private IReadOnlyList<ReferenceOption> _statuses = [];`, populated in `LoadAsync` via `await References.OptionsAsync("UNLOCK_REQUEST_STATUS", _token)` (alongside the existing `Task.WhenAll(current, LoadRequestsAsync())`, or as a third parallel call — do not block the rest of the page on it). Change the `<option>` loop (line 35) to iterate `_statuses` and use `status.Kod`. Change `StatusLabel` (line 87) to check `_statuses.Any(s => s.Kod == status)` instead of `Statuses.Contains(status)`. | `LoadAsync`, `StatusLabel`, the status `<RbiSelect>` markup |
| `Frontend/Components/Pages/Guide.razor` | Add `@inject IRelatedPersonsApi References`. Remove `private static readonly string[] States`. Add `private IReadOnlyList<ReferenceOption> _states = [];`, populated in `LoadAsync` via `await References.OptionsAsync("RECORD_STATUS_LEGEND", _token)` only when `_authenticated` (same guard as the existing `_profile` fetch). Change the legend `@foreach (var state in States)` loop (line 23) to iterate `_states` and use `state.Kod`. | `LoadAsync`, the legend markup |
| `Backend/BL/Services/CodeListService.cs` | In `DeletionBlockers(CodeList value, ...)`, after the existing `Languages`/`LanguagePacks` branches and before the `List<string> blockers = []` block, add: if `value.Definition is { IsSystemRequired: true }`, return `["codes.delete.system_required"]` (a single row of a system-required category can never be safely removed, regardless of category). Keep the existing per-category blockers below it reachable for non-system-required categories. | `DeletionBlockers` |
| `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs` | Change `KnownHardcodedBusinessLists` to an empty `HashSet<string>` (keep the field and its comment, update the comment to state it is currently empty and exists for future tracked debt only — do not delete the mechanism). | `KnownHardcodedBusinessLists` |
| `tests/Web.Blazor.BrowserHost/BrowserHostProgram.cs` | In `SeedAsync`, extend the existing `db.CodeLists.AddRange(...)` call (lines 166-169) with the 8 rows for `UNLOCK_REQUEST_STATUS` (4) and `RECORD_STATUS_LEGEND` (4), using the same `Kod`/`Naziv`/`KreiraoKorisnik = "fixture"` shape as the existing `OSNOV_POVEZANOSTI`/`OSNOV_POSEBNOG_ODNOSA` rows, so every role fixture (admin/gost/kapital/PL/limiti/FL) has both dropdowns populated. | `SeedAsync` |
| `tests/Backend.UnitTests/Services/CodeListServiceTests/CodeListServiceTests.cs` | Add a test asserting `GetDeletionBlockers` returns `["codes.delete.system_required"]` for a value whose `Definition.IsSystemRequired == true`, and that the existing non-system-required cases are unaffected. | Follow the existing `codes.delete.default` assertion at line 237 as the pattern. |
| `tests/Web.Blazor.Browser/period.spec.ts` | In the existing `"reject, status filter and cancel..."` test, before selecting `"REJECTED"`, add an assertion that the status `<select>` exposes exactly the four expected `option` values (`PENDING`, `NEEDS_INFO`, `APPROVED`, `REJECTED`) — proves the dropdown is populated from data, not just that one option happens to still work. | Existing test at line 63 |
| `tests/Web.Blazor.Browser/shell-profile-guide.spec.ts` | Add one assertion (in the existing `"business guide is permission-aware..."` test, or a new small test) that the legend renders four `Indicator` items with their localized `guide.status.<code>` labels for `draft/verified/rejected/inactive`, proving the legend still renders correctly once sourced from the API. | Existing test at line 60 |
| `docs/FRONTEND-COVERAGE.md` | Update the "No hardcoded select/checkbox options" row: remove "two entries remain on a tracked allowlist (Period `Statuses`, Guide `States`)" — state the guard test's allowlist is now empty. Link to the new `docs/HARDCODED-BUSINESS-VALUES-INVENTORY.md`. | Row "No hardcoded select/checkbox options" |
| `docs/ONBOARDING.md` | Add a short "Adding a new code-list value without a code change" subsection under "Rules that the build enforces": point to the `/app/admin/code-lists` admin page and the CSV import endpoints (`api/code-lists/{category}/csv-template`, `csv-import`) as the normal path; separately note that a category created with `IsSystemRequired = true` (as done by a migration) protects both the category and its existing rows from deletion — new rows added afterwards through the admin UI are **not** automatically protected the same way unless the row itself is marked system-required, which the admin UI does not currently expose (existing limitation, not introduced by this story). | New subsection, after existing "No hardcoded options" bullet |
| `README.md` | Update "608 aligned keys" to the new total after adding `codes.delete.system_required` to `bs.json`/`en.json`/`de.json` (609). | Architecture bullet "Localization" |
| `Frontend/Localization/bs.json`, `en.json`, `de.json` | Add the `codes.delete.system_required` key (same text in all three catalogs as the migration seeds into the runtime `LanguagePacks` codebook, per the existing `codes.delete.*` keys which are kept in both places). | Alongside existing `codes.delete.*` keys |

## Key Patterns to Follow

| Pattern | Reference Implementation |
|---------|------------------------|
| Code-list-backed dropdown on a Blazor page | `Frontend/Components/Pages/Limits.razor:10,202` (`@inject IRelatedPersonsApi References`; `_types = await References.OptionsAsync("VRSTE_LIMITA", _token)`) |
| Dropdown REST contract | `Backend/API/Controllers/ReferenceDataController.cs` (`GET api/code-lists/dropdown/{kategorija}` → `ICodeListService.GetDropdownByKategorija`) — generic, no backend change needed for new categories |
| Idempotent code-list seed migration | `Backend/Migrations/20261102231423_AddRuntimeLocalizationCodebooks.cs` lines 140-170 (`IF NOT EXISTS (...) INSERT CodeListDefinitions ...` / `INSERT CodeLists ... IsSystemRequired = 1`) |
| Seeding a new `codes.delete.*` runtime message key | `Backend/Migrations/20261129160000_SeedCodebookDeleteMessages.cs` |
| Per-category deletion blocker | `Backend/BL/Services/CodeListService.cs` `DeletionBlockers`/`JeKategorijaUUpotrebi` |
| Test-only code-list seed for the BrowserHost fixture | `tests/Web.Blazor.BrowserHost/BrowserHostProgram.cs:166-169` and `BrowserFixtureControl.cs:538` (`VRSTE_LIMITA` seed) |
| Build-time "no hardcoded business list" guard | `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs` `MarkupHasNoLiteralSelectOptionsAndNoNewHardcodedBusinessLists` |

*Freya/`@freya/gds-web` detection: N/A — this project's frontend uses the `RBI.DesignSystem`/Freya-equivalent components already in place (`RbiSelect`, `RbiButton`, etc.); no new UI components are introduced, only data-source changes to existing markup, so component selection does not apply.*

## Existing Code to Reuse

| Existing Asset | Location | How to Reuse | Why Not Create New |
|---------------|----------|--------------|-------------------|
| `IRelatedPersonsApi.OptionsAsync(category, token)` + `GET api/code-lists/dropdown/{category}` | `Frontend/Api/RelatedPersonsApi.cs:81-82`, `Backend/API/Controllers/ReferenceDataController.cs` | Call directly from `Period.razor` and `Guide.razor` exactly as `Limits.razor`/`LegalEntities.razor` already do | Fully generic by category; no backend endpoint or client method change needed |
| `CodeListDefinition.IsSystemRequired` + `CodeListService.DeleteCategory` category-level protection | `Backend/DL/Entities/Sifarnici/CodeListDefinition.cs:15`, `Backend/BL/Services/CodeListService.cs:226` | Set `IsSystemRequired = 1` in the seed migration; extend the existing per-row `DeletionBlockers` with one new generic branch | Category-level protection already exists; only the row-level gap needs closing |
| `FrontendSourceGuardTests.KnownHardcodedBusinessLists` allowlist mechanism | `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs` | Empty it rather than replacing the guard test itself | AC4's "automated static check" already exists and already does the job; no new check needed |
| BrowserHost base fixture seed | `tests/Web.Blazor.BrowserHost/BrowserHostProgram.cs:166-169` | Extend the existing `AddRange` call | Same seeding mechanism already used for `OSNOV_POVEZANOSTI`/`OSNOV_POSEBNOG_ODNOSA` |

No new frontend components, API endpoints, or services are needed — every file listed under
"Files to Create" is new data/documentation, not new application logic.

## Verification Criteria

### Component Tests (CT)
| Test Name | ITPF Test Type | What it verifies | Risk mitigated | BAC |
|-----------|----------------|------------------|----------------|-----|
| `FrontendSourceGuardTests.MarkupHasNoLiteralSelectOptionsAndNoNewHardcodedBusinessLists` | Functional | Passes with an empty `KnownHardcodedBusinessLists` — no literal `<option>` and no untracked static business list anywhere in `Frontend/Components` | A new hardcoded dropdown silently reappearing in either page, or elsewhere, without being caught by the build | BAC-3, BAC-4 |
| `CodeListServiceTests.DeletionBlockersProtectIndividualRowsOfSystemRequiredCategories` (new) | Functional | `GetDeletionBlockers` returns `["codes.delete.system_required"]` for any value whose `Definition.IsSystemRequired == true`; existing non-system-required cases (`codes.delete.default`, empty list) are unaffected | An admin deleting a single `UNLOCK_REQUEST_STATUS`/`RECORD_STATUS_LEGEND` code and silently breaking the Period filter or Guide legend | BAC-5 |

### System / Integration Tests (ST · SIT)
| Test Name | ITPF Test Type | What it verifies | Risk mitigated | BAC |
|-----------|----------------|------------------|----------------|-----|
| `period.spec.ts` — `"reject, status filter and cancel..."` (extended) | Functional | The status filter `<select>` on `/app/admin/period` exposes exactly `PENDING`/`NEEDS_INFO`/`APPROVED`/`REJECTED`, sourced from `GET api/code-lists/dropdown/UNLOCK_REQUEST_STATUS` against the seeded BrowserHost fixture | The migration/fixture seed silently diverging from what `PeriodWorkflow.cs` actually produces | BAC-1 |
| `shell-profile-guide.spec.ts` — guide legend assertion (extended) | Functional | `/app/guide` renders four `Indicator` legend entries with correct localized labels, sourced from `GET api/code-lists/dropdown/RECORD_STATUS_LEGEND` | The legend silently rendering empty or partial if the seed/migration is missing in an environment | BAC-2 |

### Acceptance Verification (UAT)
| Test Name | ITPF Test Type | What it verifies | Risk mitigated | BAC |
|-----------|----------------|------------------|----------------|-----|
| Manual: run the full backend+browser suite (`dotnet test`, then all six Playwright roles) on a fresh database after applying the new migration | Functional | The two new code lists are present and correctly seeded on a clean deploy, not only in test fixtures | A production deploy missing the seed and shipping an empty status filter / empty guide legend | BAC-1, BAC-2 |
| Manual: open `/app/admin/code-lists`, locate `UNLOCK_REQUEST_STATUS` and `RECORD_STATUS_LEGEND`, attempt to deactivate/delete the category and a single value | Functional | Both the category (`codes.status_protected`/`codes.schema_protected`, pre-existing) and the individual rows (`codes.delete.system_required`, new) are blocked with a clear message | An administrator being able to silently disable a workflow-critical status | BAC-5 |

Manual-only: visually confirm the Period status filter and the Guide legend still read naturally in BS/EN/DE after the change (no behavior visible to an end user should change — this is a data-source swap, not a UX change).

## Blast Radius

- **Files directly modified:** 12 (2 Razor pages, 1 backend service, 1 new migration, 1 test-guard file, 1 BrowserHost fixture, 1 backend unit test file, 2 Playwright specs, 2 docs, 3 localization catalogs, `README.md`) — see "Files to Create"/"Files to Modify" tables for the exact list (14 counting the 3 localization files individually).
- **Dependent systems affected:** none outside this repository. The `GET api/code-lists/dropdown/{category}` endpoint and its DTOs are unchanged; only new category *data* is added.
- **Regression risk:**
  - Dropdown/legend order changes from the previous fixed array order to `GetDropdownByKategorija`'s `OrderBy(Naziv)` order — consistent with every other code-list-driven dropdown in the app (`VRSTE_LIMITA`, `OSNOV_POVEZANOSTI`), not a defect, but worth calling out since the visible order of options/legend entries will change.
  - If the new migration is not applied before deploy, the Period filter and Guide legend render with zero options instead of failing loudly — mitigated by the UAT manual check above and by treating a missing/failed migration as a release blocker, same as every other schema change per `README.md`'s Database section.
  - The new row-level `DeletionBlockers` branch is a behavior change for **every** existing and future `IsSystemRequired` category, not just the two new ones — currently only `Languages`/`LanguagePacks` are system-required, and those are already separately protected by the two branches above it in the same method, so this is additive, not a conflicting rule.

## Security Surface

- **New attack surface:** none — no new endpoints, inputs, or external interactions. The existing authenticated `GET api/code-lists/dropdown/{category}` endpoint is reused for two new category names.
- **Data sensitivity:** none — these are workflow/UI vocabulary codes, not PII or financial data.
- **Auth/authz changes:** none.
- **Input validation:** none new — `kategorija` is already validated/escaped by the existing endpoint and client code.

| What it must do | Verified by |
|---|---|
| Block deletion of a single row belonging to a system-required category | `CodeListServiceTests.DeletionBlockersProtectIndividualRowsOfSystemRequiredCategories` |
| Keep the two new categories' codes stable so `PeriodWorkflow.cs`'s literal status comparisons never silently break | Manual UAT step (attempt delete) + `period.spec.ts` option-list assertion |

## Test Data Requirements

- **Fixtures needed:** `tests/Web.Blazor.BrowserHost/BrowserHostProgram.cs` base seed extended with the 8 new `CodeList` rows (see Files to Modify) — required for every role's Playwright run, not just `period.spec.ts`/`shell-profile-guide.spec.ts`, since both pages load on every role.
- **Seed data:** the migration must seed exactly `PENDING`, `NEEDS_INFO`, `APPROVED`, `REJECTED` for `UNLOCK_REQUEST_STATUS` and exactly `draft`, `verified`, `rejected`, `inactive` for `RECORD_STATUS_LEGEND` — these literal codes must match `PeriodWorkflow.cs` and `Indicator.razor` exactly (case-sensitive), or the existing lookups (`StatusLabel`, `Indicator.Kind` switch) will silently fall through to their default branches.
- **Edge case data:** a `CodeListServiceTests` case where `Definition.IsSystemRequired == false` must still return the pre-existing per-category blockers (or an empty array), proving the new branch doesn't over-block ordinary categories.

## Out of Scope

- **`Backend/Helpers/Constants/RolePermissionMatrix.cs`** (role → permission grants compiled into
  code). This is the application's authorization policy, not business configuration — making it
  admin-editable through a code list would let a business administrator grant arbitrary
  permissions to a role through data, which is a security-model change, not a hardcoded-value
  cleanup. Recorded in the inventory as an intentional exception; raise as a separate,
  security-reviewed initiative if the business wants roles' permission grants to be runtime-editable.
- **"Rezident"/"Nerezident" literal duplication** across `LegalEntityController.cs`,
  `LimitController.cs`, `ReportService.cs`, `LegalEntityService.Import.cs`,
  `RelatedPersonService.cs`, and the Yes/No radio pairs in `PhysicalPersonForm.razor`/
  `LegalEntityForm.razor`. This is a real duplication (8 files), but it is label/string
  duplication, not a missing code list — `IsResident`/`ResidencyType` is a bounded binary
  classification that drives different required-field rules in code, not an admin-editable
  option set. Recorded in the inventory as a follow-up cleanup candidate (consolidate behind one
  shared constant/resource-key pair), out of scope for this story to keep it focused and low-risk.
- **`Indicator.razor`'s icon/tone vocabulary switch.** Icons are inherently code (an `AppIconName`
  enum value), not business data; cannot be sourced from a code list without a larger redesign.
  Recorded in the inventory as an accepted, permanent exception.
- **Extending the `FrontendSourceGuardTests` regex** to also catch yes/no radio duplication or
  backend literal strings. The existing guard already covers `<option>` elements and static
  business arrays, which is what AC4 asks for ("disallowed hardcoded options in forms"); widening
  it to backend string literals is a separate, larger static-analysis effort not required by this
  story's two concrete fixes.
- **Adding `IsSystemRequired` support to a single value row via the admin UI.** Today only a
  migration can create a `IsSystemRequired = true` row; the admin Code Lists UI has no control
  to mark a newly-added row as system-required. Documented as a known limitation in
  `docs/ONBOARDING.md`, not implemented here — no current category needs an admin to add a new
  system-required row after deploy.
