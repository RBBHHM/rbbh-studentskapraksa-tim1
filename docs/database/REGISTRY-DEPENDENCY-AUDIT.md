# Registry dependency audit — implementation gate

Companion to TARGET-DATABASE-DESIGN.md. Source: development branch, static inspection. No live SQL or test execution. Scope: core registry dependencies; external consumers and full DTO/EF snapshot reconciliation remain pending.

## Confirmed dependencies and required compatibility

| Source | Observed behavior | Required migration behavior |
|---|---|---|
| Backend/DL/Entities/RelatedPersons/RelatedPersonConfiguration.cs | Active-only unique JMBG, FBA and passport; CI_AS passport/FBA; active query filter; restrictive family and self FKs; HR expiry concurrency token | Preserve active uniqueness and normalization; retain link concurrency and expiry query; explicitly project inactive history |
| Backend/DL/Entities/RelatedPersons/FamilyMemberConfiguration.cs | Separate active filter, nonunique JMBG index, restrictive root and parent FKs | Preserve root and immediate parent separately; resolve cross-table identity conflicts before backfill |
| Backend/DL/Entities/LegalEntity/LegalEntityConfiguration.cs | Tax/FBA unique across all nonnull rows; FBA max length explicitly 50 | Preserve uniqueness scope; EF fluent configuration resolves earlier annotation concern at mapping level; check DTO validation separately |
| Backend/BL/Services/RelatedPersonService.cs:292–384 | Create draft; codebook checks; immediate-family policy; duplicate and link validation; audit; HR staging | Atomic identity/link writes, preserve validation order and error keys |
| Same:386–423 | Soft-delete person; detach active self-linked children, audit each | Target HARD DELETE; preserve children as register entries; do not cascade identity deletion |
| Same:425–460 | Active record verification; reject already verified/self; require shared role and edit permission | Verify register link, preserve original author and audit |
| Same:566–695 | Separate family CRUD; declaration gate; same-root parent validation; reject deletion with active children | Preserve legacy family endpoint behavior, even if UI does not use it |
| Same:697–1016 | Excel import, parent resolution by identifiers, same-file parent resolution, family tree projection | Preserve workbook columns, row errors, fixed values, parent resolution and tree ordering |
| Backend/Helpers/Policies/ImmediateFamilyPolicy.cs | UZA_PORODICA forces staff=false, bank=true, special relationship=false, contract=false, malus=false, no-family declaration=true; other bases clear parent | Keep server policy; declaration is currently register-context-specific, not demonstrably global identity property |
| Backend/BL/Services/LegalEntityService.cs:143–260 | Source-backed lookup, omitted GCC preservation, status owned by verification; hard delete blocked by any limit and FK race protection | Preserve ID, source values, hard-delete semantics and 409 errors; explicitly remove dependent link atomically only when permitted |
| Backend/BL/Services/LegalEntityService.Import.cs | Dedicated Excel import path | Preserve tax lookup, GCC validation and per-row errors; inspect all paths before implementation |
| Backend/Helpers/RegistryVerification.cs | Author resolution by username/email/confirmed subject, fallback unambiguous display name; active author; same FL/PL role; reviewer edit permission; reject self | Preserve provenance, do not rewrite CREATED_BY or require FK to deleted accounts |
| Backend/API/Controllers/VerificationController.cs | POST api/verification/physical-person/{id}, legal-person/{id}; stable problem codes | Maintain endpoint ID meaning and response shape |
| Backend/API/Controllers/RelatedPersonController.cs | List/detail/page/tree/check-duplicate/export/import/template and legacy family endpoints | Maintain routes, JSON and Excel contracts |
| Backend/API/Controllers/LegalEntityController.cs | CRUD, export/import/template, limit lookup and form data | Maintain routes and stable legal ID |
| Frontend/Api/RelatedPersonsApi.cs | Scalar ID, parent ID, integer status/residency, family count, audit fields; duplicate excludeId; page size 30; tree and file routes | Compatibility projection uses legacy register ID, not identity ID; preserve enum serialization, error codes and file contracts |
| Frontend/Components/Pages/PhysicalPersons.razor | Person type derived from parent ID and staff flag; selected parent loaded by ID | Preserve displayed type and searchable selection; no automatic multi-link UI redesign |
| Frontend/Components/Pages/LegalEntities.razor | Registry UI and row-level import errors | Preserve UX and localized errors |
| Backend/BL/Services/ReportService.Fba.cs:96–135 | Verified active records, inclusive end date and start before next day; PL customer key fallback; FL JMBG; configured nonresident key; duplicate FinanceKey rejected across PL/FL | Preserve exact eligibility and key rules; do not silently deduplicate multiple links or choose a basis arbitrarily |
| Backend/BL/Services/ReportService.cs | Customer/type grouping and duplicate-key checks | Preserve aggregation and no-party behavior; compare actual outputs before cutover |
| Backend/BL/Services/HrRelationshipNotices.cs | Expiry marker compared to DateTo | Keep marker on register link and prevent duplicate notices |

## Corrections to initial design

1. DECLARATION_NO_FAMILY_MEMBERS should remain on register link in compatibility phase, because ImmediateFamilyPolicy sets it based on relation context. Moving to identity requires business approval.
2. Source Legal FBA_ID EF mapping is 50; approved target is 10 digits for FL and PL.
3. Approved FL and PL register deletion is HARD DELETE. Preserve dependency protections and reconcile legacy family endpoint rules.
4. Multiple active relationships per identity are a proposed capability, not current API behavior. Current duplicate checks reject duplicate active identities. Do not expose new behavior during compatibility migration.
5. Existing FBA report rejects duplicate finance keys. Any future multi-link reporting requires an approved basis-selection or representation rule; generic DISTINCT is insufficient.
6. Existing Update methods do not explicitly reset verified status. Preserve current behavior during compatibility migration; re-verification policy is separate business change.
7. Define link direction explicitly: for a legacy RELATED_PERSONS row, INDIVIDUAL_ID is the row subject and RELATED_INDIVIDUAL_ID is its parent; for legacy FAMILY_MEMBERS, subject is member and root/parent context must be represented independently. Proposed PARENT_LINK_ID must not be overloaded as both root and direct parent. Finalize root representation before DDL.

## Existing regression anchors (paths located; tests not run)

Under tests/Backend.IntegrationTests/Tests/LegalEntity: PhysicalIdentityConstraintSqlTests, RegistryVerificationHttpTests, RegistryVerificationSqlTests, RegistryWorkbookHttpTests, RegistryWorkbookSqlRoundtripTests, RegistryWriteSqlTests, RegistrySearchSqlTests, RegistryGccHttpTests, BankReferenceSqlTests, LegalEntityAuthorizationTests.
Under tests/Backend.UnitTests/RelatedPersons: ImmediateFamilyRulesTests, PhysicalImportValidationTests, RelationshipTreeContractTests.
Under tests/Web.Blazor.Tests: RelatedPersonsApiTests, LegalEntityDraftTests.
Also FinanceMonthlySourceSqlTests, DatabaseReadinessSqlTests and DatabaseUserNotificationSqlTests.

Add migration-specific tests for active/inactive mapping, source ID collisions, family root/direct-parent equivalence, conflicting identifiers, link versus identity concurrency, rollback, historical snapshots and FBA key ambiguity. Existing tests must pass unchanged unless a separately approved contract change requires updates.

## Remaining gate

Before executable migration: inspect complete DTO validators, EF migration snapshot, FINREP and finance projections, raw SQL references, notification triggers and external consumers; obtain read-only preflight results; settle link direction/root representation and declaration scope; agree future multi-link verification/reporting semantics. No schema or application code changed in this audit.


## Approved target requirements — 2026-12-15

- FL and PL register deletion must be HARD DELETE, not soft delete. Preserve audit history, existing historical report snapshots and unrelated persons. Explicitly detach/reconcile dependent links transactionally; preserve existing limit protection for PL. Do not physically remove shared identities still required by other records. Legacy family endpoint dependency rules must be reconciled before implementation.
- FBA_ID for FL, PL and migrated family identities: nullable NVARCHAR(10), maximum ten ASCII digits, preserve leading zeroes. Apply consistent database constraints, EF mappings, DTO/server validators, frontend and Excel import validation. Preflight existing values; block migration on invalid values, never truncate or silently repair. Existing finance keys are distinct from FBA_ID and must not be narrowed automatically.
- Historical schema inventory and observed current behavior above describe the source, not the approved target. These requirements supersede conflicting earlier recommendations. No runtime changes yet.
