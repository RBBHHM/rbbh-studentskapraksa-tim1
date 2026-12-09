## Source of truth

- **Ticket:** none — spec is the source of truth
- **Spec:** `.sdlc/tasks/localize-backend-literal-fallbacks/spec.md`

## Changes

- `LimitService.Amount` now routes its "invalid amount format" validation message through `BackendMessages.Message("validation.limits.amount.format")` instead of a raw BS literal.
- `RequireActorEmailAttribute`'s 401 `ProblemDetails` `Title`/`Detail` now resolve from `BackendMessages.Message("errors.actor.identity.incomplete.title"/".detail")` instead of raw BS literals — the only remaining `ProblemDetails` construction in the codebase that didn't already do this.
- `ControllersExtensions.FriendlyFieldName`'s generic fallback field name (`"podaci"`) now resolves from `BackendMessages.Message("validation.field.generic")`.
- `AuditChange.Compare`'s `yes`/`no`/`unavailable` parameters are no longer optional with English defaults — every caller must now supply already-localized text, closing a latent hardcoded-text trap (no behavior change for the real call site, `Audit.razor:195`, which already passed all three explicitly).
- New migration `20261209100000_SeedBackendLiteralFallbackResources` seeds the four new keys into `LANGUAGE_PACKS` (BS/EN/DE); the BS text is also added to the static `BackendMessages.json` fallback catalog, matching the project's existing dual-catalog convention.

## Verification

**Evidence pack:** `.sdlc/tasks/localize-backend-literal-fallbacks/evidence.md` (revision `78b6942`)

| Check | Result |
|---|---|
| Build | pass (Backend, Frontend/Web.Blazor.Tests, Backend.UnitTests, Backend.IntegrationTests) |
| Tests — Backend unit | 26/28 passed (2 pre-existing failures, confirmed unrelated) |
| Tests — Frontend unit | 277/278 passed (1 pre-existing failure, confirmed unrelated) |
| Tests — Backend integration | 355/472 passed, 109 skipped (no `RBBH_TEST_SQLSERVER` locally), 8 failed (all pre-existing, same as prior story's baseline) |
| Coverage | no local threshold enforced; CI reports Cobertura coverage |
| Dependency CVE scan | 1 pre-existing moderate advisory (`Microsoft.AspNetCore.WebUtilities` 2.3.0, transitive, test-only) |
| Secret scan | not wired locally — gated by CI |

**Not verified:** the spec's ST test asking for proof of per-request language *switching* (EN translation) for the `LimitService.Import` path — the InMemory test host never applies migrations, so the new EN/DE `LANGUAGE_PACKS` rows aren't present there. Added a CT-level test proving the resource-key mechanism itself instead; real language-switching is already covered generically by the project's existing `[SqlServerFact]`-gated suite, which also doesn't run in this sandbox (no SQL Server available here).

## Deviations from the spec

- The spec's audit found only one call site for `AuditChange.Compare` (`Audit.razor:195`) since it scoped its search to `Frontend/Components/**`. `tests/Web.Blazor.Tests/AuditChangeTests.cs` had 3 more call sites relying on the removed defaults. Fixed by passing explicit literal values there (test fixture data, not localization) rather than reverting the signature change.
- The spec's ST test (`LimitImport_InvalidAmountCell_ReturnsLocalizedErrorInRequestLanguage`) was implemented as a CT-level test instead (`LimitServiceTests.Import_WithUnparseableApprovedAmount_FailsRowWithLocalizedMessage`) for the reason above — see evidence pack's "Not verified" section.

## Review notes

- Found (but did not act on, out of scope for this story) a blind spot in the existing `BusinessResourceContractTests.ServiceValidationAndImportMessagesDoNotEmbedUserFacingText` guard: its regex only catches `ValidationException("literal")`/`ValidationException("code", "literal")`, not `ValidationException(variableName, "literal")` — the exact shape of the `LimitService.cs:293` bug this story fixes. Worth a follow-up hardening story on the backend side, mirroring `harden-frontend-source-guard-tests` on the frontend.
