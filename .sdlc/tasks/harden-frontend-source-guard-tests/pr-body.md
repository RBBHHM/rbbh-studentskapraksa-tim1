## Source of truth

- **Ticket:** none — spec is the source of truth
- **Spec:** `.sdlc/tasks/harden-frontend-source-guard-tests/spec.md`

## Changes

- `FrontendSourceGuardTests.MarkupContainsNoLiteralVisibleText`'s attribute regex now matches attribute names *ending in* a tracked word (`Label`, `Title`, `Text`, `Message`, `Description`, `Eyebrow`, `AccessibleLabel`), not just an exact match — covers `CancelLabel`, `ConfirmLabel`, `NextAccessibleLabel`, and every other compound name already used in this codebase.
- New fact `CodeBlockContainsNoLiteralDisplayText` scans the portion of a `.razor` file *after* `@code` (which the existing `Markup()` helper strips before any check runs) for a literal string assigned to a field/property whose name suggests display text, when that field is also referenced from the markup.
- New fact `CSharpSourceContainsNoLiteralDisplayText` runs the same check over plain `.cs` files under `Frontend/Components` — the general-purpose version of the exact bug (`AuditChange.cs`'s hardcoded English defaults) fixed by the sibling `localize-backend-literal-fallbacks` story.
- Both new checks exclude values shaped like a resource key (e.g. `"reports.periods-empty"`) assigned to a variable for later `T[...]` lookup — a legitimate, already-used pattern, not a violation.
- `docs/ONBOARDING.md` updated to describe what the guard actually covers (DE-catalog parity, `@code` blocks, plain `.cs` files, the broader attribute-name set).

No production code changed — `Frontend/Components` was already clean; this is defense-in-depth against a future regression the old guard would have missed silently.

## Verification

**Evidence pack:** `.sdlc/tasks/harden-frontend-source-guard-tests/evidence.md` (revision `025d226`)

| Check | Result |
|---|---|
| Build | pass |
| Tests — Frontend unit | 282/283 passed (1 pre-existing failure, confirmed unrelated); all 9 `FrontendSourceGuardTests` facts pass against the real tree with zero findings |
| Coverage | no local threshold enforced |
| Dependency CVE scan | n/a — no dependency changes |
| Secret scan | not wired locally — gated by CI |

**Not verified:** backend/integration suites weren't re-run (this PR touches only one frontend test file and one doc — no backend/integration code path is affected).

## Review notes

- `CSharpSourceContainsNoLiteralDisplayText` would **not** have caught the exact `AuditChange.cs` bug as originally written — its parameters were named `yes`/`no`/`unavailable`, none of which match the name-based heuristic (`...Label`/`...Title`/etc.). This is a deliberate, spec-acknowledged limitation (the spec's own example parameter is named `label`) to avoid false-positiving on ordinary non-display string parameters. See evidence pack for the full reasoning.
