# Target database design — Related Parties Register

Status: proposed architecture, not executable migration. Baseline: development, docs/database/rprdb.sql blob a1d716cc3c678c8b541eab2dea7c2e46c049f0b9. Existing ERD-REVIEW.md and DB-CHANGE-WORKFLOW.md remain applicable. No live database changes authorized by this document.

## 1. Architecture and boundaries

Retain SQL Server, one database, dbo schema and modular monolith. Logical domains: Registry, Finance, Identity/Access, Workflow, Notifications, Reference Data, System. Do not change schemas or naming merely for cosmetic consistency. Preserve existing key generation and API contracts until compatibility is proven. Use uppercase plural names for new business tables, explicit FK/CK/UQ names, Unicode business strings, UTC datetime2(7) for new audit timestamps, date for new calendar-only fields only after verifying legacy time components. Preserve existing decimal precision and nullable semantics. No new index without a query or integrity requirement and execution-plan review.

## 2. Registry target (proposed)

Three permanent tables replace the three current registry tables. Existing LEGAL_ENTITIES ID remains stable; INDIVIDUALS and RELATED_PARTY_LINKS use independent bigint keys. During transition retain legacy tables and use a durable migration mapping keyed by source table + source ID, with identity ID, link ID, outcome and conflict reason. This mapping is additional transitional infrastructure, not counted as a business table.

### INDIVIDUALS

| Column | Type | Null | Meaning |
|---|---|---|---|
| ID | bigint | no | PK, generated |
| FIRST_NAME | nvarchar(100) | no | identity |
| LAST_NAME | nvarchar(100) | no | identity |
| RESIDENCY | nvarchar(20) | no | existing residency codes |
| JMBG | nvarchar(13) | yes | resident identifier |
| PASSPORT_NUMBER | nvarchar(50) | yes | nonresident identifier |
| FBA_ID | nvarchar(10) | yes | external identifier, ASCII digits only |
| DECLARATION_NO_FAMILY_MEMBERS | bit | yes | unknown for legacy family-only rows; confirm scope |
| IS_ACTIVE | bit | no | identity lifecycle, independent of link status |
| CREATED_AT | datetime2(7) | no | original UTC creation |
| CREATED_BY | nvarchar(100) | no | original actor |
| MODIFIED_AT | datetime2(7) | yes | last change |
| MODIFIED_BY | nvarchar(100) | yes | actor |

Identity uniqueness: preserve existing active filtered uniqueness as baseline; inspect historical duplicates, collation and passport issuer ambiguity before changing scope. Resident JMBG format and nonresident identifier requirements must match current validators; do not invent missing identifiers. Names cannot be blank. Identity updates must trigger explicit re-verification policy, not silently invalidate or preserve approval.

### LEGAL_ENTITIES

Retain ID bigint PK, IS_RESIDENT bit NOT NULL, TAX_NUMBER nvarchar(13) NULL, REGISTRATION_NUMBER nvarchar(50) NULL, FBA_ID nvarchar(10) NULL, NAME nvarchar(200) NOT NULL, BANK_CUSTOMER_NUMBER nvarchar(50) NULL, GCC_NAME nvarchar(200) NULL, GCC_NUMBER nvarchar(50) NULL, IS_LARGE_EXPOSURE bit NULL, IS_ACTIVE bit NOT NULL and standard four audit columns as above. Move BASIS_OF_CONNECTION, CONNECTED_WITH_BANK, DATE_FROM, DATE_TO, STATUS, VERIFIED_BY and VERIFIED_AT to link. Preserve original IDs for LIMITS FK. Source SQL FBA_ID length is 50; approved target is 10 digits. Preflight before narrowing; never truncate. GCC snapshot fields remain until authoritative source and historical reporting requirements are verified.

### RELATED_PARTY_LINKS

| Column | Type | Null | Meaning |
|---|---|---|---|
| ID | bigint | no | PK |
| INDIVIDUAL_ID | bigint | yes | FK INDIVIDUALS |
| LEGAL_ENTITY_ID | bigint | yes | FK LEGAL_ENTITIES |
| RELATED_INDIVIDUAL_ID | bigint | yes | FK INDIVIDUALS, family/related target |
| PARENT_LINK_ID | bigint | yes | FK same table, legacy tree path if required |
| RELATION_BASIS | nvarchar(500) | yes | original physical or legal basis |
| SPECIAL_RELATION_BASIS | nvarchar(500) | yes | physical special basis |
| DATE_FROM | datetime2(7) | yes | preserve original date/time |
| DATE_TO | datetime2(7) | yes | preserve original date/time |
| IS_IDENTIFIED_STAFF | bit | yes | physical only |
| CONNECTED_WITH_BANK | bit | yes | preserve legal tri-state |
| SPECIAL_RELATIONSHIP_WITH_BANK | bit | yes | physical only |
| SPECIAL_CONTRACT | bit | yes | physical only |
| MALUS_CLAWBACK | bit | yes | physical only |
| HR_EXPIRY_NOTIFIED_FOR | datetime2(7) | yes | preserve notification deduplication |
| STATUS | nvarchar(50) | yes | legacy family-only status unknown, not verified |
| VERIFIED_BY | nvarchar(100) | yes | original verifier |
| VERIFIED_AT | datetime2(7) | yes | original timestamp |
| IS_ACTIVE | bit | no | link lifecycle |
| CREATED_AT | datetime2(7) | no | original timestamp |
| CREATED_BY | nvarchar(100) | no | original actor |
| MODIFIED_AT | datetime2(7) | yes | original timestamp |
| MODIFIED_BY | nvarchar(100) | yes | original actor |

Exactly one owner FK nonnull; no self relation; no self parent; date end >= start when both known. NO ACTION deletes. Family target required for family basis after confirming codebook semantics. Parent link must belong to correct tree; cycle detection and concurrent graph writes require transactional service enforcement. Do not assume arbitrary graph relationships are forbidden just because display is a tree. Index candidates: owner + active + status + dates, related individual, parent link. Exact duplicate and overlap rules pending business confirmation; no blanket unique owner constraint. Legacy family rows lack status, dates and basis: preserve unknown values and provenance, never manufacture approval. Confirm whether parent link is necessary after legacy tree equivalence tests; remove only if demonstrably redundant.

## 3. Mapping and invariants

RELATED_PERSONS: identity fields to INDIVIDUALS; relation flags, bases, dates, status, verification and HR marker to link; RELATED_TO_PERSON_ID remapped to target individual. FAMILY_MEMBERS: identity fields to INDIVIDUALS; RELATED_PERSON_ID remapped to root identity, PARENT_FAMILY_MEMBER_ID to parent link; audit and active state preserved separately. Resolve whether direct target is parent identity or root by reproducing existing tree. LEGAL_ENTITIES: identity fields stay, relation fields move; preserve LIMITS references. Never merge on name alone. Conflicting identifiers or divergent identity attributes require review; map every active and inactive row. Retain original audit JSON and source IDs; add lookup through mapping rather than rewriting history. Preserve all old report snapshots byte-for-byte.

## 4. Remaining tables — target decisions

Unless explicitly stated, all columns and types in baseline appendix remain unchanged. No speculative drops.

| Table | Target decision and verification |
|---|---|
| CAPITALS | Preserve history and filtered active uniqueness; validate date ordering; confirm overlap and negative capital rules with Finance before enforcing. |
| LIMITS | Preserve legal entity and capital FK, nullable capital fallback and decimal values; distinguish stored capital from as-of capital in LimitService. Confirm duplicate limit type and negative values before constraints. |
| REPORTS | Preserve snapshot, source, date, totals and active state; validate JSON only after inspecting historical payloads; no regeneration of old snapshots. |
| APP_USERS | Preserve Keycloak subject, username/email uniqueness and lifecycle triggers; do not cascade delete historical records. |
| ROLES | Preserve name uniqueness; inspect nvarchar(max) audit actors before narrowing. |
| PERMISSIONS | Preserve unique CODE and MODULE; no new role semantics. |
| USER_ROLES | Existing unique USER_ID/ROLE_ID and FK sufficient; retain active flag and lifecycle triggers. |
| ROLE_PERMISSIONS | Existing unique pair and FK sufficient. |
| ROLE_REQUESTS | Preserve request idempotency, version, requester snapshot and decision fields; verify filtered subject uniqueness and workflow transitions. |
| REQUESTED_ROLE | Optional rename REQUESTED_ROLES only in coordinated migration; preserve unique pair and FKs. |
| PERIOD_LOCKS | Preserve unique year/month; candidate CHECK month 1–12; validate existing rows first. |
| UNLOCK_REQUESTS | Candidate self FK PARENT_REQUEST_ID and period FK (YEAR,MONTH) only if all historical requests have matching records and lifecycle permits. Preserve actor snapshots. |
| NOTIFICATIONS | Preserve recipient subject and event-key idempotency; optional app user reference must not prevent account deletion or delivery. |
| NOTIFICATION_DELIVERIES | Preserve one delivery per notification, leasing, retries and delivery state; validate attempts >= 0 and lease pair consistency after preflight. |
| USER_NOTICE_EVENTS | Preserve SQL-triggered lifecycle events, including deleted user snapshots; no FK that blocks deletion. |
| USER_NOTICE_APP_RECEIPTS | Preserve transaction/user/kind deduplication. |
| USER_NOTICE_ROLE_STATE | Preserve role-state snapshot and trigger semantics; verify cleanup after hard deletion. |
| CODELIST_DEFINITIONS | Preserve all 20 slot definitions and existing system-required rules. |
| CODELIST_VALUES | Preserve typed ID1–ID20 slots, definition FK, language catalogs and CSV contracts. No redesign without separate scope. |
| AUDIT_LOGS | Preserve action, actor, table, old/new values, timestamp; do not retrofit mandatory user FK; review PII access and retention. |
| TRACKED_RELEASES | Preserve environment/version uniqueness, commit snapshot and datetimeoffset. |
| __EFMigrationsHistory | EF-owned; never manually alter. |

## 5. Application impact and acceptance

- RelatedPersonService: Page/GetById/Create/Update/Delete/Verify, duplicate identity, family CRUD, tree traversal, export and import. Replace single-parent assumptions with link-aware projection; preserve legacy DTO semantics until new UI/API is approved. Deleting a link must not delete an identity used elsewhere. Target HARD DELETE must detach dependent children without deleting unrelated persons.
- LegalEntityService and Import: preserve DataHub lookup, tax number validation, GCC requirement, row-specific errors and hard-delete rules. Check legal identity and link updates in one transaction.
- PhysicalPersons.razor: currently uses person.Id, RelatedToPersonId, IsIdentifiedStaff, status and dates directly; preserve row/action semantics during compatibility phase. Add multiple-link editing only after business approval. Searchable tree selector must remain.
- LegalEntities.razor: preserve form, import/export, pagination, permissions and verification. Distinguish identity ID and link ID in new contracts.
- Reports: ReportService, ReportService.Fba, ReportService.Finrep, FinanceMonthlySource. Compare same date, source and scope; deduplicate by authoritative customer key, not display name or link ID. Preserve no-party rows and totals. Validate daily/monthly, FINREP, FBA, historic downloads and limits.
- Capital/Limit services: preserve historical capital lookup and stored versus as-of behavior; do not remap legal IDs.
- Authorization: FL/PL active role and edit permission, no self-verification; validate server-side. Period lock must apply to all mutation paths including import.
- Notifications: NotificationDeliveryWorker invokes dbo.StageUserLifecycleNotices; preserve four SQL triggers, direct SQL mutation behavior, deduplication and retry leases. Test account create, role add/remove/rename, deletion, rollback and retry.
- Localization: keep runtime catalog, language packs, codebook import/export and existing message keys; no hardcoded new UI labels.
- Audit: preserve actor, source IDs, before/after values and historical search. Review access to identifiers and snapshots.

## 6. Migration gates

1. Run existing ERD-PREFLIGHT.sql and collect aggregate results on approved copies of all environments. Inventory FK, triggers, procedures, views, sequences, defaults, indexes, EF migrations, external SQL consumers and permissions. Compare deployed schema against this baseline. No personal identifiers in logs.
2. Resolve business decisions: multiple simultaneous bases vs multiple related people, overlap rules, family graph direction, declaration scope, verification after identity changes, historical inactive identity uniqueness, legal status/nullable flags, report inclusion as-of. Confirm legacy family-only row treatment.
3. Write additive EF migration and SQL review script with XACT_ABORT, transactional backfill, explicit conflict abort, deterministic mapping, sequence reseeding above max, and repeatability tests. Keep old tables and code usable until cutover. No dual-write unless consistency and rollback are designed; prefer controlled maintenance window or verified synchronization.
4. Test on restored copy: every source row mapped, no orphan FKs, no lost historical rows, no unintended duplicates, no changed report snapshots, same financial outputs, all legacy tree edges reproduced. Validate concurrency and permissions. Benchmark representative queries before adding/removing indexes.
5. Deploy coordinated backend/frontend only after compatibility tests. Freeze writes or reconcile changes since backfill. Document rollback including writes after cutover; a simple code rollback is insufficient after new-only writes.
6. Retire legacy tables only in separate approved migration after reconciliation, retention and backup checks. Update ERD, SQL baseline, migration snapshot and documentation.

## 7. Test matrix

Identity: resident/nonresident, duplicate and conflicting identifiers, same name different people, inactive history, null legacy fields. Relationships: multiple owners/links, self/cycle, concurrent edges, overlapping periods, parent deletion, family declaration, link deletion without identity loss. Workflow: author/verifier separation, wrong role, locked period, concurrent updates, import rollback. Finance: same-day totals, multiple links one exposure, no-party rows, historical report byte equality, capital as-of. Security: unauthorized API, direct SQL permissions, PII redaction, hard-delete notifications. Operations: migration failure rollback, rerun, sequence collision, old/new deployment compatibility, performance and localization.

## Appendix A — exact baseline column inventory

This appendix is generated from the checked-in SQL CREATE TABLE declarations; it is not a claim about deployed database state. Constraints, defaults, indexes and procedures remain authoritative in rprdb.sql and must be checked during implementation.

### __EFMigrationsHistory

| Column | SQL definition |
|---|---|
| MigrationId | `[nvarchar](150) NOT NULL` |
| ProductVersion | `[nvarchar](32) NOT NULL` |

### APP_USERS

| Column | SQL definition |
|---|---|
| ID | `[bigint] NOT NULL` |
| KEYCLOAK_ID | `[nvarchar](100) NOT NULL` |
| USERNAME | `[nvarchar](100) NOT NULL` |
| FIRST_NAME | `[nvarchar](100) NOT NULL` |
| LAST_NAME | `[nvarchar](100) NOT NULL` |
| EMAIL | `[nvarchar](200) NOT NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| LOGIN_CONFIRMED | `[bit] NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |

### AUDIT_LOGS

| Column | SQL definition |
|---|---|
| ID | `[bigint] IDENTITY(1,1) NOT NULL` |
| ACTION | `[nvarchar](50) NOT NULL` |
| USER | `[nvarchar](100) NOT NULL` |
| TABLE_NAME | `[nvarchar](100) NOT NULL` |
| OLD_VALUES | `[nvarchar](max) NULL` |
| NEW_VALUES | `[nvarchar](max) NULL` |
| TIMESTAMP | `[datetime2](7) NOT NULL` |

### CAPITALS

| Column | SQL definition |
|---|---|
| ID | `[bigint] IDENTITY(1,1) NOT NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| VALID_TILL | `[date] NOT NULL` |
| REGULATORY_CAPITAL | `[decimal](18, 2) NOT NULL` |
| CORE_CAPITAL | `[decimal](18, 2) NOT NULL` |
| SUPPLEMENTARY_CAPITAL | `[decimal](18, 2) NOT NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |
| VALID_FROM | `[date] NOT NULL` |

### CODELIST_DEFINITIONS

| Column | SQL definition |
|---|---|
| ID | `[bigint] IDENTITY(1,1) NOT NULL` |
| NAME | `[varchar](100) NOT NULL` |
| DESCRIPTION | `[nvarchar](500) NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| IS_SYSTEM_REQUIRED | `[bit] NOT NULL` |
| COLUMN_NAME_1 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_1 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_1 | `[int] NULL` |
| COLUMN_NAME_2 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_2 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_2 | `[int] NULL` |
| COLUMN_NAME_3 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_3 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_3 | `[int] NULL` |
| COLUMN_NAME_4 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_4 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_4 | `[int] NULL` |
| COLUMN_NAME_5 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_5 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_5 | `[int] NULL` |
| COLUMN_NAME_6 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_6 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_6 | `[int] NULL` |
| COLUMN_NAME_7 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_7 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_7 | `[int] NULL` |
| COLUMN_NAME_8 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_8 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_8 | `[int] NULL` |
| COLUMN_NAME_9 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_9 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_9 | `[int] NULL` |
| COLUMN_NAME_10 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_10 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_10 | `[int] NULL` |
| COLUMN_NAME_11 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_11 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_11 | `[int] NULL` |
| COLUMN_NAME_12 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_12 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_12 | `[int] NULL` |
| COLUMN_NAME_13 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_13 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_13 | `[int] NULL` |
| COLUMN_NAME_14 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_14 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_14 | `[int] NULL` |
| COLUMN_NAME_15 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_15 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_15 | `[int] NULL` |
| COLUMN_NAME_16 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_16 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_16 | `[int] NULL` |
| COLUMN_NAME_17 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_17 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_17 | `[int] NULL` |
| COLUMN_NAME_18 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_18 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_18 | `[int] NULL` |
| COLUMN_NAME_19 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_19 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_19 | `[int] NULL` |
| COLUMN_NAME_20 | `[nvarchar](128) NULL` |
| COLUMN_DESCRIPTION_20 | `[nvarchar](4000) NULL` |
| COLUMN_POSITION_20 | `[int] NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |

### CODELIST_VALUES

| Column | SQL definition |
|---|---|
| ID | `[int] IDENTITY(1,1) NOT NULL` |
| DEFINITION_ID | `[bigint] NOT NULL` |
| ID1 | `[bit] NULL` |
| ID2 | `[bit] NULL` |
| ID3 | `[int] NULL` |
| ID4 | `[int] NULL` |
| ID5 | `[int] NULL` |
| ID6 | `[decimal](18, 2) NULL` |
| ID7 | `[decimal](18, 2) NULL` |
| ID8 | `[decimal](19, 6) NULL` |
| ID9 | `[date] NULL` |
| ID10 | `[date] NULL` |
| ID11 | `[datetime2](7) NULL` |
| ID12 | `[nvarchar](10) NULL` |
| ID13 | `[nvarchar](200) NULL` |
| ID14 | `[nvarchar](100) NULL` |
| ID15 | `[nvarchar](100) NULL` |
| ID16 | `[nvarchar](4000) NULL` |
| ID17 | `[nvarchar](4000) NULL` |
| ID18 | `[nvarchar](4000) NULL` |
| ID19 | `[nvarchar](4000) NULL` |
| ID20 | `[nvarchar](4000) NULL` |
| CREATED_BY | `[varchar](100) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| MODIFIED_BY | `[varchar](100) NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |

### FAMILY_MEMBERS

| Column | SQL definition |
|---|---|
| FIRST_NAME | `[nvarchar](100) NOT NULL` |
| LAST_NAME | `[nvarchar](100) NOT NULL` |
| RESIDENCY | `[nvarchar](20) NOT NULL` |
| JMBG | `[nvarchar](13) NULL` |
| PASSPORT_NUMBER | `[nvarchar](50) NULL` |
| FBA_ID | `[nvarchar](50) NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |
| ID | `[bigint] NOT NULL` |
| PARENT_FAMILY_MEMBER_ID | `[bigint] NULL` |
| RELATED_PERSON_ID | `[bigint] NOT NULL` |

### LEGAL_ENTITIES

| Column | SQL definition |
|---|---|
| IS_RESIDENT | `[bit] NOT NULL` |
| TAX_NUMBER | `[nvarchar](13) NULL` |
| REGISTRATION_NUMBER | `[nvarchar](50) NULL` |
| FBA_ID | `[nvarchar](50) NULL` |
| NAME | `[nvarchar](200) NOT NULL` |
| BANK_CUSTOMER_NUMBER | `[nvarchar](50) NULL` |
| BASIS_OF_CONNECTION | `[nvarchar](100) NOT NULL` |
| CONNECTED_WITH_BANK | `[bit] NULL` |
| DATE_FROM | `[datetime2](7) NULL` |
| DATE_TO | `[datetime2](7) NULL` |
| STATUS | `[nvarchar](50) NOT NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |
| VERIFIED_BY | `[nvarchar](100) NULL` |
| VERIFIED_AT | `[datetime2](7) NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| GCC_NAME | `[nvarchar](200) NULL` |
| GCC_NUMBER | `[nvarchar](50) NULL` |
| IS_LARGE_EXPOSURE | `[bit] NULL` |
| ID | `[bigint] NOT NULL` |

### LIMITS

| Column | SQL definition |
|---|---|
| ID | `[int] IDENTITY(1,1) NOT NULL` |
| LIMIT_TYPE | `[nvarchar](100) NOT NULL` |
| APPROVED_LIMIT | `[decimal](18, 2) NULL` |
| CAPITAL_ID | `[bigint] NULL` |
| LEGAL_ENTITY_ID | `[bigint] NOT NULL` |
| EXPECTED_UTILIZATION_DATE | `[datetime2](7) NULL` |
| MAXIMUM_EXPECTED_UTILIZATION | `[decimal](18, 2) NULL` |
| COMMENT | `[nvarchar](1000) NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |

### NOTIFICATION_DELIVERIES

| Column | SQL definition |
|---|---|
| ATTEMPTS | `[int] NOT NULL` |
| NEXT_ATTEMPT_AT | `[datetime2](7) NOT NULL` |
| LEASE_ID | `[uniqueidentifier] NULL` |
| LEASE_UNTIL | `[datetime2](7) NULL` |
| DELIVERED_AT | `[datetime2](7) NULL` |
| FAILURE_CODE | `[nvarchar](100) NULL` |
| ID | `[bigint] IDENTITY(1,1) NOT NULL` |
| NOTIFICATION_ID | `[bigint] NOT NULL` |

### NOTIFICATIONS

| Column | SQL definition |
|---|---|
| RECIPIENT_SUBJECT | `[nvarchar](100) NOT NULL` |
| RECIPIENT_EMAIL | `[nvarchar](200) NOT NULL` |
| EVENT_KEY | `[nvarchar](200) NOT NULL` |
| TITLE_KEY | `[nvarchar](200) NOT NULL` |
| BODY_KEY | `[nvarchar](200) NOT NULL` |
| PARAMETERS_JSON | `[nvarchar](max) NOT NULL` |
| ROUTE | `[nvarchar](200) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| READ_AT | `[datetime2](7) NULL` |
| ID | `[bigint] NOT NULL` |
| RECIPIENT_APP_USER_ID | `[bigint] NULL` |

### PERIOD_LOCKS

| Column | SQL definition |
|---|---|
| YEAR | `[int] NOT NULL` |
| MONTH | `[int] NOT NULL` |
| IS_LOCKED | `[bit] NOT NULL` |
| LOCKED_BY | `[nvarchar](100) NULL` |
| LOCKED_AT | `[datetime2](7) NULL` |
| UNLOCKED_BY | `[nvarchar](100) NULL` |
| UNLOCKED_AT | `[datetime2](7) NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| ID | `[bigint] IDENTITY(1,1) NOT NULL` |

### PERMISSIONS

| Column | SQL definition |
|---|---|
| ID | `[bigint] NOT NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| MODULE | `[nvarchar](50) NOT NULL` |
| CODE | `[nvarchar](100) NOT NULL` |

### RELATED_PERSONS

| Column | SQL definition |
|---|---|
| FIRST_NAME | `[nvarchar](100) NOT NULL` |
| LAST_NAME | `[nvarchar](100) NOT NULL` |
| RESIDENCY | `[nvarchar](20) NOT NULL` |
| JMBG | `[nvarchar](13) NULL` |
| PASSPORT_NUMBER | `[nvarchar](50) NULL` |
| FBA_ID | `[nvarchar](50) NULL` |
| RELATION_BASIS | `[nvarchar](500) NULL` |
| SPECIAL_RELATION_BASIS | `[nvarchar](500) NULL` |
| DATE_FROM | `[datetime2](7) NULL` |
| DATE_TO | `[datetime2](7) NULL` |
| IS_IDENTIFIED_STAFF | `[bit] NOT NULL` |
| CONNECTED_WITH_BANK | `[bit] NOT NULL` |
| SPECIAL_RELATIONSHIP_WITH_BANK | `[bit] NOT NULL` |
| SPECIAL_CONTRACT | `[bit] NOT NULL` |
| MALUS_CLAWBACK | `[bit] NOT NULL` |
| DECLARATION_NO_FAMILY_MEMBERS | `[bit] NOT NULL` |
| STATUS | `[nvarchar](20) NOT NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |
| VERIFIED_BY | `[nvarchar](100) NULL` |
| VERIFIED_AT | `[datetime2](7) NULL` |
| ID | `[bigint] NOT NULL` |
| RELATED_TO_PERSON_ID | `[bigint] NULL` |
| HR_EXPIRY_NOTIFIED_FOR | `[datetime2](7) NULL` |

### REPORTS

| Column | SQL definition |
|---|---|
| REPORT_TYPE | `[nvarchar](10) NOT NULL` |
| REPORT_DATE | `[datetime2](7) NOT NULL` |
| TOTAL_CLIENTS | `[int] NOT NULL` |
| CLIENTS_WITH_BREACHED_LIMIT | `[int] NOT NULL` |
| TOTAL_EXPOSURE | `[decimal](18, 2) NOT NULL` |
| DATA_SNAPSHOT | `[nvarchar](max) NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| DATA_SOURCE | `[nvarchar](100) NULL` |
| ID | `[bigint] NOT NULL` |

### REQUESTED_ROLE

| Column | SQL definition |
|---|---|
| ID | `[bigint] IDENTITY(1,1) NOT NULL` |
| REQUEST_ID | `[bigint] NOT NULL` |
| ROLE_ID | `[bigint] NOT NULL` |

### ROLE_PERMISSIONS

| Column | SQL definition |
|---|---|
| ID | `[bigint] IDENTITY(1,1) NOT NULL` |
| ROLE_ID | `[bigint] NOT NULL` |
| PERMISSION_ID | `[bigint] NOT NULL` |

### ROLE_REQUESTS

| Column | SQL definition |
|---|---|
| CLIENT_REQUEST_ID | `[uniqueidentifier] NOT NULL` |
| REQUESTER_SUBJECT | `[nvarchar](100) NOT NULL` |
| USERNAME | `[nvarchar](100) NOT NULL` |
| FIRST_NAME | `[nvarchar](100) NOT NULL` |
| LAST_NAME | `[nvarchar](100) NOT NULL` |
| EMAIL | `[nvarchar](200) NOT NULL` |
| PURPOSE | `[nvarchar](16) NOT NULL` |
| STATUS | `[nvarchar](16) NOT NULL` |
| NOTE | `[nvarchar](1000) NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| PROCESSED_AT | `[datetime2](7) NULL` |
| PROCESSED_BY | `[nvarchar](100) NULL` |
| DECISION_NOTE | `[nvarchar](1000) NULL` |
| DECISION_ID | `[uniqueidentifier] NULL` |
| VERSION | `[int] NOT NULL` |
| ID | `[bigint] NOT NULL` |

### ROLES

| Column | SQL definition |
|---|---|
| ID | `[bigint] NOT NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| NAME | `[nvarchar](100) NOT NULL` |
| CREATED_BY | `[nvarchar](max) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| MODIFIED_BY | `[nvarchar](max) NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |

### TRACKED_RELEASES

| Column | SQL definition |
|---|---|
| ID | `[bigint] IDENTITY(1,1) NOT NULL` |
| ENVIRONMENT | `[nvarchar](4) NOT NULL` |
| VERSION | `[nvarchar](50) NOT NULL` |
| HEAD | `[nvarchar](40) NOT NULL` |
| PREVIOUS_HEAD | `[nvarchar](40) NULL` |
| COMMITS_JSON | `[nvarchar](max) NOT NULL` |
| COMMIT_COUNT | `[int] NOT NULL` |
| COMMENT | `[nvarchar](max) NOT NULL` |
| CREATED_AT | `[datetimeoffset](7) NOT NULL` |
| MODIFIED_AT | `[datetimeoffset](7) NULL` |
| MODIFIED_BY | `[nvarchar](200) NULL` |

### UNLOCK_REQUESTS

| Column | SQL definition |
|---|---|
| REQUESTED_BY | `[nvarchar](100) NOT NULL` |
| REQUESTED_BY_EMAIL | `[nvarchar](200) NOT NULL` |
| YEAR | `[int] NOT NULL` |
| MONTH | `[int] NOT NULL` |
| REASON | `[nvarchar](500) NOT NULL` |
| STATUS | `[nvarchar](20) NOT NULL` |
| PROCESSED_BY | `[nvarchar](100) NULL` |
| PROCESSED_AT | `[datetime2](7) NULL` |
| ADMIN_NOTE | `[nvarchar](1000) NULL` |
| CREATED_BY | `[nvarchar](100) NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |
| IS_ACTIVE | `[bit] NOT NULL` |
| REQUESTED_BY_SUBJECT | `[nvarchar](100) NULL` |
| ID | `[bigint] NOT NULL` |
| PARENT_REQUEST_ID | `[bigint] NULL` |

### USER_NOTICE_APP_RECEIPTS

| Column | SQL definition |
|---|---|
| TRANSACTION_ID | `[bigint] NOT NULL` |
| USER_ID | `[bigint] NOT NULL` |
| KIND | `[nvarchar](20) NOT NULL` |

### USER_NOTICE_EVENTS

| Column | SQL definition |
|---|---|
| ID | `[bigint] IDENTITY(1,1) NOT NULL` |
| TRANSACTION_ID | `[bigint] NOT NULL` |
| USER_ID | `[bigint] NOT NULL` |
| KIND | `[nvarchar](20) NOT NULL` |
| EMAIL | `[nvarchar](200) NOT NULL` |
| FULL_NAME | `[nvarchar](100) NOT NULL` |
| BEFORE_ROLES | `[nvarchar](max) NULL` |
| AFTER_ROLES | `[nvarchar](max) NULL` |
| ROLE_NAMES | `[nvarchar](max) NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |

### USER_NOTICE_ROLE_STATE

| Column | SQL definition |
|---|---|
| USER_ID | `[bigint] NOT NULL` |
| ROLE_JSON | `[nvarchar](max) NOT NULL` |

### USER_ROLES

| Column | SQL definition |
|---|---|
| IS_ACTIVE | `[bit] NOT NULL` |
| CREATED_AT | `[datetime2](7) NOT NULL` |
| CREATED_BY | `[nvarchar](max) NOT NULL` |
| MODIFIED_AT | `[datetime2](7) NULL` |
| MODIFIED_BY | `[nvarchar](100) NULL` |
| ID | `[bigint] NOT NULL` |
| USER_ID | `[bigint] NOT NULL` |
| ROLE_ID | `[bigint] NOT NULL` |


## Approved target requirements — 2026-12-15

- FL and PL register deletion must be HARD DELETE, not soft delete. Preserve audit history, existing historical report snapshots and unrelated persons. Explicitly detach/reconcile dependent links transactionally; preserve existing limit protection for PL. Do not physically remove shared identities still required by other records. Legacy family endpoint dependency rules must be reconciled before implementation.
- FBA_ID for FL, PL and migrated family identities: nullable NVARCHAR(10), maximum ten ASCII digits, preserve leading zeroes. Apply consistent database constraints, EF mappings, DTO/server validators, frontend and Excel import validation. Preflight existing values; block migration on invalid values, never truncate or silently repair. Existing finance keys are distinct from FBA_ID and must not be narrowed automatically.
- Historical schema inventory and observed current behavior above describe the source, not the approved target. These requirements supersede conflicting earlier recommendations. No runtime changes yet.
