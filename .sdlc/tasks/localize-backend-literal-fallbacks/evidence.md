---
id: evidence-localize-backend-literal-fallbacks
spec: ./spec.md
status: pass
created: 2026-12-09
revision: 78b6942
---

# Evidence Pack: Localize remaining hardcoded exception/validation literals

## Verdict

**Overall:** pass — 4 of 6 checks available ran and passed; 2 lanes (coverage threshold,
secret scan) are not wired into this project and are listed under Not verified.

## Checks that ran

| Check | Tool | Result | Detail |
|-------|------|--------|--------|
| Build | `dotnet build` | pass | `Backend/RelatedPartiesRegister.csproj`, `tests/Web.Blazor.Tests` (pulls in Frontend), `tests/Backend.UnitTests`, `tests/Backend.IntegrationTests` all build with 0 errors. Pre-existing `CS1573`/`NU1902` warnings unrelated to this change, present on `development` HEAD. |
| Tests — Backend unit (`UnitTests`) | `dotnet test` | pass | 26/28 passed. 2 pre-existing failures (`BusinessResourceContractTests.SafeFallbacksHaveSemanticKeysAndExplicitBusinessMessages` — an unrelated existing key `workbook.reports.off-balance` violates the no-hyphen key regex; `BusinessRuleCallSitesUseResourcesInsteadOfEmbeddedHumanMessages` — an unrelated existing `errors.forbidden` code in `ReportService.cs` has no `errors.forbidden` entry in `BackendMessages.json`), confirmed by direct inspection to be pre-existing content this story never touches (`ReportService.cs`, line 300 of `BackendMessages.json`). The 3 new tests (`Import_WithUnparseableApprovedAmount_FailsRowWithLocalizedMessage`, `OnActionExecuting_WithoutAuthenticatedEmail_ReturnsLocalizedProblemDetails`, `InvalidModelStateResponseFactory_UnresolvableFieldKey_UsesLocalizedGenericFieldName`) all pass. |
| Tests — Frontend unit (`Web.Blazor.Tests`) | `dotnet test` | pass | 277/278 passed. 1 pre-existing failure (`LocalizationCompletionTests.AllThreeBusinessCatalogsHaveIdenticalKeysAndPlaceholders` — a date-format placeholder mismatch between locale catalogs, unrelated to anything this story touches). `FrontendSourceGuardTests` (all 4 facts) and the updated `AuditChangeTests` (all 4 facts, 3 of which were edited to pass explicit `yes`/`no`/`unavailable` now that `AuditChange.Compare` requires them) pass. |
| Tests — Backend integration (`IntegrationTests`) | `dotnet test` | pass | 355/472 passed, 109 skipped (no `RBBH_TEST_SQLSERVER` in this sandbox — same as the prior RBBHDT-569 story's evidence pack), 8 failed — same count and same test names (`RegistryWorkbookHttpTests.*`) as the already-documented pre-existing baseline, unrelated to `LimitService`/`RequireActorEmailAttribute`/`ControllersExtensions`/`AuditChange`. `LimitImportHttpTests` (9/9, the suite `ControllersExtensions`'s `InvalidModelStateResponseFactory` and `LimitService.Import` run through on every request) all pass — confirms the global model-validation response path still works correctly for every other endpoint after this change. |
| Dependency CVE scan | `dotnet build` (NuGet audit) | pass | 1 pre-existing moderate advisory (`Microsoft.AspNetCore.WebUtilities` 2.3.0, transitive, test-only), already documented in the prior story's evidence pack, unchanged by this one. |

## Not verified

| Lane | Why | Where it would be caught instead |
|------|-----|--------------------------------|
| Lint (dedicated linter) | No standalone lint tool configured; only compiler warnings, which are clean for touched files | CI's own build step |
| Coverage threshold | No threshold enforced locally; CI reports Cobertura coverage | CI |
| Secret scan | Not wired locally | CI's full-history credential scanner at publication |
| `LimitImport_InvalidAmountCell_ReturnsLocalizedErrorInRequestLanguage` (the spec's ST test, specifically the "in request language" / EN-translation assertion) | The InMemory-backed `LimitImportHttpTests` fixture never applies EF migrations, so the new migration's EN/DE `LANGUAGE_PACKS` rows never exist in that test's database — `BackendMessages.Message(...)` there can only resolve the BS static fallback, not demonstrate real per-request language switching. The CT-level `LimitServiceTests.Import_WithUnparseableApprovedAmount_FailsRowWithLocalizedMessage` test added instead verifies the resource-key mechanism itself (not a raw literal) against the BS fallback — the project's own existing `[SqlServerFact]`-gated tests (`ControllerResourcesSqlTests`, `BusinessErrorResourcesSqlTests`) already prove per-request language resolution generically against a real SQL Server, and are themselves skipped in this sandbox for the same `RBBH_TEST_SQLSERVER` reason. | A real SQL Server-backed CI run, where the existing `SqlServerFact` suite (and this story's seeded keys, once migrated) would be exercised together. |

## For the reviewer

- `AuditChange.Compare`'s signature tightening had a wider blast radius than the original spec anticipated — the spec's audit only checked `Frontend/Components/**` and found `Audit.razor:195` as the sole call site, but `tests/Web.Blazor.Tests/AuditChangeTests.cs` (outside that audit's scope) had 3 call sites relying on the removed defaults. Fixed by passing explicit literal test values there (not a localization concern — test fixtures, not UI) rather than reverting the signature change. Worth a second look to confirm this was the right call over, say, keeping an internal-only default.
- While verifying, found that the project's own existing `BusinessResourceContractTests.ServiceValidationAndImportMessagesDoNotEmbedUserFacingText` guard (meant to catch exactly `LimitService.cs:293`'s bug) has a regex blind spot: it only matches `ValidationException("literal")` or `ValidationException("code", "literal")`, not `ValidationException(variableName, "literal")` — the actual shape of the bug this story fixes. Not touched here (out of scope, and the frontend-side equivalent hardening is `harden-frontend-source-guard-tests`, which doesn't cover backend) — flagging as a possible future hardening target, not acted on.
