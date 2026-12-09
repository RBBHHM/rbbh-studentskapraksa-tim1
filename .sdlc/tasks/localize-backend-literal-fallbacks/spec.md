---
id: spec-localize-backend-literal-fallbacks
status: in-progress
created: 2026-12-09
---

# Specification: Localize remaining hardcoded exception/validation literals

## Context

Follow-up to RBBHDT-569 ("Ukloniti hardkodirane poslovne vrijednosti i uvesti centralizovane
šifrarnike"). A full-project audit for remaining hardcoded user-facing text (requested directly
by the user, not from a plan) found that the project's localization system
(`BackendMessages`/`RuntimeLocalizationCatalog` backed by the `LANGUAGES`/`LANGUAGE_PACKS`
code lists on the backend, `AppText`/`T["..."]` backed by `Frontend/Localization/{bs,en,de}.json`
+ runtime pack on the frontend) is applied consistently almost everywhere. This story fixes the
small number of genuine exceptions found: three backend call sites that build a user-facing
string directly instead of through `BackendMessages.Message(...)`, and one frontend method with
unlocalized English default parameter values that are a latent hardcoded-text trap even though
no current call site exercises them.

This is the smallest, lowest-risk of three follow-up stories from the same audit (the others are
`localize-excel-export-content` and `harden-frontend-source-guard-tests` — independent, no
ordering dependency between the three).

## Architecture Approach

No new architecture. Every fix replaces a literal string with the existing, already-proven
pattern used throughout the codebase:
- Backend: `BackendMessages.Message("resource.key")` (and `.Message("resource.key", args...)` for
  parameterized text), with new keys added via an EF Core migration that inserts rows into the
  `LANGUAGE_PACKS` code list, following the exact SQL shape of
  `Backend/Migrations/20261208093000_SeedRegulatoryReportPageResources.cs`.
- Frontend: remove the hardcoded default parameter values so every caller must supply an
  already-localized string (via `T["..."]` at the call site, as the only real call site already
  does) — a compile-time guarantee instead of a silent English fallback.

## Files to Modify

| File Path | Change Description | Target Function/Component |
|-----------|-------------------|---------------------------|
| `Backend/BL/Services/LimitService.cs` | Line 293: replace `throw new RBBH.ConnectedParties.Exceptions.ValidationException(field, "Unesite ispravan iznos bez separatora hiljada.")` with `throw new RBBH.ConnectedParties.Exceptions.ValidationException(field, BackendMessages.Message("validation.limits.amount.format"))`, following the exact pattern already used by every other message in this file (e.g. `ValidateFields` at lines 300-306). | `Amount(IXLCell, string)` |
| `Backend/Helpers/RequireActorEmailAttribute.cs` | Lines 16-21: replace the literal `Title`/`Detail` strings with `BackendMessages.Message("errors.actor.identity.incomplete.title")` / `BackendMessages.Message("errors.actor.identity.incomplete.detail")`, matching the pattern used for every other `ProblemDetails` in the codebase (e.g. `Backend/API/Controllers/UsersController.cs:121,126-156`). | `OnActionExecuting(ActionExecutingContext)` |
| `Backend/IoC/Extensions/Controllers/ControllersExtensions.cs` | In `FriendlyFieldName` (currently around lines 41-47): replace the literal `"podaci"` fallback with `BackendMessages.Message("validation.field.generic")`. This method already runs inside the `InvalidModelStateResponseFactory` delegate registered a few lines above (lines 12-35), which already calls `BackendMessages.Message(...)` for `Title`/`Detail` on the same `ValidationProblemDetails` — so the per-request language pack is already active at this call site; no new plumbing needed. | `FriendlyFieldName(string)` |
| `Backend/Migrations/<timestamp>_SeedBackendLiteralFallbackResources.cs` | New migration, same shape as `Backend/Migrations/20261208093000_SeedRegulatoryReportPageResources.cs`: `Up` inserts the 4 new keys (×3 languages, see table below) into `CODELIST_VALUES` under the `LANGUAGE_PACKS` definition with the idempotent `WHERE NOT EXISTS` guard and `MODIFIED_AT` bump; `Down` is a no-op comment ("Preserve language pack resources, including administrator edits.") exactly like the reference migration. | `Up(MigrationBuilder)` / `Down(MigrationBuilder)` |
| `Frontend/Components/Registry/AuditChange.cs` | In `Compare(...)` (lines 12-15): remove the default values from the `yes`, `no`, and `unavailable` parameters (`string yes = "Yes"`, `string no = "No"`, `string unavailable = "Unavailable reference"` become plain required `string yes`, `string no`, `string unavailable`). This is a pure signature tightening — the only call site, `Frontend/Components/Pages/Audit.razor:195`, already passes `T["common.yes"]`, `T["common.no"]`, `T["audit.unavailable-reference"]` explicitly, so behavior is unchanged; the compiler now rejects any future call site that omits them instead of silently rendering English. | `Compare(string?, string?, IReadOnlyDictionary<long,string>?, string, string, string, IReadOnlyDictionary<string,Dictionary<long,string>>?)` |

## New resource keys (migration content)

All four keys follow the existing format `^[a-z][a-z0-9]*(?:[.-][a-z][a-z0-9]*)+$`
(`Backend/BL/Services/RuntimeLocalizationCatalog.cs:159`).

| Key | BS | EN | DE |
|---|---|---|---|
| `validation.limits.amount.format` | Unesite ispravan iznos bez separatora hiljada. | Enter a valid amount without thousands separators. | Geben Sie einen gültigen Betrag ohne Tausendertrennzeichen ein. |
| `errors.actor.identity.incomplete.title` | Identitet nije potpun. | Incomplete identity. | Unvollständige Identität. |
| `errors.actor.identity.incomplete.detail` | Prijavite se ponovo. Autentificirani email je obavezan. | Please sign in again. An authenticated email is required. | Bitte melden Sie sich erneut an. Eine authentifizierte E-Mail-Adresse ist erforderlich. |
| `validation.field.generic` | podaci | data | Daten |

`validation.field.generic` replaces a one-word fallback used as a JSON error `Field` name
(lowercase, no trailing punctuation, matching the style of the field names it stands in for —
see `FriendlyFieldName`'s normal-case output: first letter lowercased).

## Key Patterns to Follow

| Pattern | Reference Implementation |
|---------|------------------------|
| Resource-key-driven `ValidationException` | `Backend/BL/Services/LimitService.cs:300-306` (`ValidateFields`) |
| Resource-key-driven `ProblemDetails` Title+Detail | `Backend/API/Controllers/UsersController.cs:126-130` (`InvalidRoles` case) |
| Migration that seeds new `LANGUAGE_PACKS` rows without creating a new category | `Backend/Migrations/20261208093000_SeedRegulatoryReportPageResources.cs` (idempotent `WHERE NOT EXISTS`, `Down` is a documented no-op) |
| Resource key format validation | `Backend/BL/Services/RuntimeLocalizationCatalog.cs:159` — `^[a-z][a-z0-9]*(?:[.-][a-z][a-z0-9]*)+$` |

## Existing Code to Reuse

No existing implementations cover these fixes directly — each is a one-off literal that needs to
adopt the existing `BackendMessages.Message(...)` mechanism already used by every comparable call
site in the same files. No new service, helper, or component is being introduced.

## Verification Criteria

### Component Tests (CT)
| Test Name | ITPF Test Type | What it verifies | Risk mitigated | BAC |
|-----------|----------------|------------------|----------------|-----|
| `Amount_InvalidNumberFormat_ThrowsLocalizedValidationException` | Functional | `LimitService`'s private `Amount` parsing path throws a `ValidationException` whose `ErrorMessage` equals `BackendMessages.Message("validation.limits.amount.format")`, not the old literal BS string | A future refactor silently reintroduces a hardcoded message that an admin cannot translate | BAC-1 |
| `RequireActorEmailAttribute_MissingIdentity_ReturnsLocalizedProblemDetails` | Functional | `OnActionExecuting` on a context with no authenticated actor sets `context.Result` to a 401 `ProblemDetails` whose `Title`/`Detail` equal `BackendMessages.Message("errors.actor.identity.incomplete.title"/".detail")` | The one remaining raw-literal 401 response regresses silently | BAC-1 |
| `FriendlyFieldName_UnresolvableField_ReturnsLocalizedFallback` | Functional | Model-binding validation with an empty/`"dto"` field key produces a `Field` name equal to `BackendMessages.Message("validation.field.generic")` | The generic fallback field name stays hardcoded to Bosnian regardless of request language | BAC-1 |
| `AuditChangeCompare_RequiresExplicitLabels` | Functional (compile-time) | `AuditChange.Compare` no longer compiles without explicit `yes`/`no`/`unavailable` arguments (a build-breaking signature change is itself the test — confirmed by the existing call site in `Audit.razor:195` continuing to compile unchanged) | A future caller silently renders unlocalized English | BAC-2 |

### System / Integration Tests (ST · SIT)
| Test Name | ITPF Test Type | What it verifies | Risk mitigated | BAC |
|-----------|----------------|------------------|----------------|-----|
| `LimitImport_InvalidAmountCell_ReturnsLocalizedErrorInRequestLanguage` | Functional | Importing a limits workbook with a malformed amount cell, with `Accept-Language: EN`, returns the English translation of `validation.limits.amount.format` in the import result's error details | The fix doesn't actually reach the HTTP response in the real request pipeline | BAC-1 |

Manual verification: none needed — all four changes are deterministic and covered by the
automated tests above.

## Blast Radius

- **Files directly modified:** `Backend/BL/Services/LimitService.cs`, `Backend/Helpers/RequireActorEmailAttribute.cs`, `Backend/IoC/Extensions/Controllers/ControllersExtensions.cs`, one new migration file, `Frontend/Components/Registry/AuditChange.cs`.
- **Dependent systems affected:** none — all four call sites are leaf-level message construction; no caller depends on the exact previous literal text (the import-result/ProblemDetails/model-validation consumers only read whatever string is in `Message`/`Detail`/`Field`, not a specific hardcoded value).
- **Regression risk:** low. The `AuditChange.cs` signature change is the only one with a theoretical blast radius beyond its own file (a compile break if any other caller existed) — confirmed via the frontend audit that `Audit.razor:195` is the only call site in the codebase.

## Test Data Requirements

- **Fixtures needed:** none beyond what the existing `LimitServiceTests`, a new attribute-filter test host (or direct unit instantiation of `RequireActorEmailAttribute` with a mocked `ActionExecutingContext`), and `ControllersExtensionsTests` (or equivalent) already use.
- **Seed data:** the new migration itself is the seed data for `validation.limits.amount.format`, `errors.actor.identity.incomplete.title/.detail`, `validation.field.generic` — no additional test-only seeding needed since `BackendMessages.Message` falls back to the static embedded `BackendMessages.json` catalog when the DB pack isn't loaded in a unit-test host (confirmed pattern from the existing test suite).
- **Edge case data:** an amount cell value that is non-numeric and non-parseable as `decimal` in both `InvariantCulture` and `bs-BA` culture (e.g. `"abc"`), to hit the `Amount` throw path.

## Out of Scope

- Excel export literals (headers, sheet titles, `"Rezident"/"Nerezident"` display values) — covered by the separate `localize-excel-export-content` spec.
- `FrontendSourceGuardTests` blind-spot hardening — covered by the separate `harden-frontend-source-guard-tests` spec.
- Import-header alias lists (`LegalEntityService.Import.cs`, `RelatedPersonService.cs`, `LimitService.cs`'s `ImportHeaders`) — explicitly decided to remain a fixed parsing schema, not localized, per the audit's human-decision step.
- `Frontend/Components/Registry/ImportFeedback.cs`'s hardcoded Bosnian string-matching against raw backend validation messages — flagged as existing technical debt (fragile if backend wording changes) but out of scope for this story; no behavior change requested.
- The pre-existing, previously-documented PARTIAL/non-DE-covered labels (audit/module/person-type/email-preview presentation labels, per `docs/BACKEND-FRONTEND-CONTRACT-FINAL.md`) — a prior handoff explicitly states "No new localization refactor is authorized" for those; not touched here.
