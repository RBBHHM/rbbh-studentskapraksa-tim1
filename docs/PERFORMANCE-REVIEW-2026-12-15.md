# Performance and maintainability pass — 2026-12-15

Scope: runtime application code, not a database release. No new indexes, tables,
stored procedures, migrations, connection/timeout changes or changes to report
formulas, application authorization, audit transactions or workbook columns.

## Changes

- Legal workbook import: candidate-scoped SQL identifier query, including inactive
  history. Retain the existing .NET duplicate comparison and original full query
  for nonstandard candidate identifiers/non-SQL providers. Cache only successful
  validated GCC lookups and successful DataHub customer reads within one import; customer-specific tax and name checks still run for every row.
- Physical registry: one duplicate check for all supplied identities, retaining
  JMBG/passport/FBA precedence and excluded-record handling. Propagate request
  cancellation in tree/parent lookups and share the family-list query.
- Split the physical workbook schema/import and report workbook creation into
  partial services, keeping the original public interfaces and transaction context.
- Finance: bound the second registry query by the remaining total row budget and
  remove synthetic allocation of exposure rows for the internal total. Keep
  decimal range/scale checks and calculation order.
- Excel: record date-column types while writing cells rather than scanning the
  populated cells again.
- Localization: obtain fallback-language availability with the existing metadata
  query. Reuse a persisted default-language pack within one notification delivery
  batch; failed loads or missing templates are not treated as successful notices.
  No external/local translation provider is introduced.
- Codebook read methods avoid tracking persistent entities (identity resolution
  remains for the administrative list).
- Blazor family selector uses already-deduplicated paged choices and avoids
  rebuilding them during rendering/keyboard events; recheck selection after async fetch.

## Verification and remaining work

Regression tests were added for SQL identifier filtering including inactive history,
GCC lookup reuse and scope, the original duplicate-field priority, and signed
decimal totals/precision/overflow. Existing SQL, HTTP, browser, workbook and
financial parity checks are still required. The existing hierarchy traversal stays
level-batched with cycle guards; replacing it with a recursive SQL query is a
separate proposal requiring parity against both legacy and normalized storage.
No wider cross-request DataHub cache is introduced. Lookup keys distinguish registration-number searches from tax-number searches; failures are not cached.

Measure baseline and changed releases on the same disposable or restored test data:
record elapsed time, SQL statement counts/logical reads, returned row counts,
allocations, and unchanged import/export and report results. Include a large import
with repeated GCC values, inactive identifier matches, a large/deep family tree,
a warm and cold localization request, notification backlog, and daily/monthly/FBA
outputs. Do not infer a percentage speedup without measurements.

The previous development run 49640369080 passed 406 backend unit and 295 Blazor
unit tests; 24 integration tests failed and browser and historical secret scanning
checks also failed. Do not treat the performance changes as release approval.
The normalized database cutover remains independent and requires EXECUTE permission,
successful rehearsal and full parity.
