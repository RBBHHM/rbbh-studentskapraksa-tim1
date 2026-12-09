---
id: spec-harden-frontend-source-guard-tests
status: in-progress
created: 2026-12-09
---

# Specification: Harden FrontendSourceGuardTests against its known blind spots

## Context

Follow-up to RBBHDT-569, from the same full-project hardcoded-text audit as
`localize-backend-literal-fallbacks` and `localize-excel-export-content` (independent of both —
no ordering dependency, can be built in any order or in parallel).

The audit's architecture trace of `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs` (the
build-time guard documented in `docs/ONBOARDING.md:21-22` as enforcing "No hardcoded text") found
that it currently has **zero actual violations** to fix in `Frontend/Components/**` — every file
is already clean. But the guard itself has structural blind spots that would let a *future*
regression slip through silently, undetected by CI, exactly the kind of gap this project has
spent several stories (including RBBHDT-569 itself) closing for other guards. This story closes
those gaps in the test, with no corresponding production-code change needed (nothing currently
exploits them).

Three gaps were found, all in `MarkupContainsNoLiteralVisibleText` (`FrontendSourceGuardTests.cs:36-49`):

1. Its attribute regex (`:40`) only matches attribute names that are *exactly* one of
   `title|placeholder|aria-label|alt|AccessibleLabel|Label|Title|Description|Eyebrow|Text|Message`
   (due to `\b` word-boundary anchoring on the whole name). Compound attribute names actually used
   in this codebase — `CancelLabel`, `ConfirmLabel`, `LoadingLabel`, `NextLabel`, `PreviousLabel`,
   `DarkLabel`, `LightLabel`, `SystemLabel`, `NextAccessibleLabel`, `PreviousAccessibleLabel`,
   `PageAccessibleLabel` (all confirmed present and currently correctly localized, per the audit)
   — are invisible to it; a future hardcoded value on one of these would not fail the build.
2. `Markup(razor)` (`:27-34`) strips everything from `@code` onward before any check runs, so a
   literal string assigned to a field/variable inside an `@code` block — even one later rendered
   into markup — is never scanned by `MarkupContainsNoLiteralVisibleText`.
3. No test in this file scans plain `.cs` files under `Frontend/Components` (e.g.
   `Frontend/Components/Registry/AuditChange.cs`) for hardcoded display text the way
   `MarkupContainsNoLiteralVisibleText` scans `.razor` markup — `AuditChange.cs`'s now-removed
   (see `localize-backend-literal-fallbacks`) English default parameter values was a real example
   of exactly this kind of gap.

(`EveryLiteralResourceKeyExistsInAllThreeCatalogs` already scans both `*.razor` and `*.cs` for key
*usage* — its blind spot, on dynamic/non-literal `T[...]` keys and `T.Role`/`T.Resolve` call
variants, is a separate, lower-value gap not addressed here: closing it would require either
whitelisting dynamic-key patterns or flagging every dynamic key for manual review, which risks
false positives on legitimately dynamic lookups like `T.Role(role, displayName)`
(`Frontend/Components/AppText.cs:26-38`) more than it prevents real regressions. Left as a
documented, deliberate exemption — see Out of Scope.)

## Architecture Approach

Extend the existing regex-based static-analysis approach already used by this test file — no new
tooling, no new dependency, no Roslyn analyzer. Each gap gets a narrowly-targeted fix:

1. Broaden the attribute regex to match attribute names *ending in* one of the existing tracked
   words (`...Label`, `...AccessibleLabel`, etc.) in addition to the exact names already matched,
   using a suffix-anchored alternation instead of the current exact-word list.
2. Add a second, `@code`-block-only text-literal scan to `MarkupContainsNoLiteralVisibleText` (or
   a new sibling test) that flags a string literal assigned to a field/property/local variable
   when that variable is also referenced from the markup portion of the same file (to avoid
   flagging genuinely internal-only strings, e.g. a log message or a non-rendered constant).
3. Add a new test, `CSharpSourceContainsNoLiteralDisplayText`, scanning `Sources("*.cs")` for
   multi-word literal strings assigned to method parameters with default values, fields, or
   properties whose name suggests display text (`Label`, `Text`, `Message`, `Title`,
   `Description`, `Name` suffix/prefix heuristics, matching the same word list already used by
   the markup attribute check) — this is the general-purpose version of the exact bug already
   fixed in `AuditChange.cs` by the sibling story.

All three changes are defense-in-depth for a codebase that is already clean — correctness matters
more than cleverness; a few false negatives are acceptable, false positives on legitimate
non-UI `.cs` strings are not (they would make the guard noisy and get it disabled/ignored over
time, defeating its purpose).

## Files to Modify

| File Path | Change Description | Target Function/Component |
|-----------|-------------------|---------------------------|
| `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs` | 1) Broaden the `attribute` regex at line 40 from an exact-word alternation to also match any attribute name ending in one of the existing tracked words (e.g. `\b(\w*Label\|\w*AccessibleLabel\|title\|placeholder\|aria-label\|alt\|Title\|Description\|Eyebrow\|Text\|Message)="..."` — exact pattern left to implementation, but it must continue to match every currently-passing attribute name and additionally match `CancelLabel`, `ConfirmLabel`, `LoadingLabel`, `NextLabel`, `PreviousLabel`, `DarkLabel`, `LightLabel`, `SystemLabel`, `NextAccessibleLabel`, `PreviousAccessibleLabel`, `PageAccessibleLabel`). 2) Add a new `[Fact] CodeBlockContainsNoLiteralDisplayText` that scans the portion of each `.razor` file from `@code` onward (the inverse of what `Markup(razor)` keeps) for string-literal field/property initializers and default parameter values whose containing declaration's name matches the same tracked-word pattern as (1), flagging any hit as a build failure. 3) Add a new `[Fact] CSharpSourceContainsNoLiteralDisplayText` that runs the same literal-display-text check as (2) over `Sources("*.cs")` (plain C# files, not `.razor`). | New `[Fact]` methods alongside the existing four; the existing `Sources`/`Markup` helpers are reused, not replaced |
| `docs/ONBOARDING.md` | Update the `FrontendSourceGuardTests` rule description (around line 21-22) to mention that the guard also covers `@code` blocks, plain `.cs` files, and the broader attribute-name set — keep the doc in sync with what CI actually enforces (the audit found the doc already lags reality once, for the DE-catalog requirement; don't repeat that gap here). | n/a (documentation) |

## Key Patterns to Follow

| Pattern | Reference Implementation |
|---------|------------------------|
| Regex-based source scan over `Frontend/Components/**` | `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs:23-25` (`Sources`) |
| Splitting a `.razor` file into "markup portion" vs "everything else" | `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs:27-34` (`Markup`) — the new `@code`-block test inverts this: keep everything `Markup` currently discards, instead of what it keeps |
| Allow-list pattern for narrow, deliberate exceptions | `KnownHardcodedBusinessLists` (`FrontendSourceGuardTests.cs:14`) — reuse the same allow-list shape (a `HashSet<string>` of `"path\|identifier"` entries) if the new checks need one for a legitimate non-UI string that would otherwise false-positive |

## Existing Code to Reuse

| Existing Asset | Location | How to Reuse | Why Not Create New |
|---------------|----------|--------------|-------------------|
| `Sources(pattern)` | `FrontendSourceGuardTests.cs:23-25` | Call directly for both new tests (`Sources("*.razor")` for the `@code` test, `Sources("*.cs")` for the plain-`.cs` test) | Already the exact file-enumeration helper every other test in this file uses; no reason to duplicate it |
| `Markup(razor)` | `FrontendSourceGuardTests.cs:27-34` | The new `@code`-block test needs the *complement* of what this returns — compute it as `razor[Markup(razor).Length..]` (or equivalent) rather than re-implementing the comment/script-stripping logic | Reuses the already-correct comment/`<script>`/`<style>` stripping instead of risking a second, slightly different implementation drifting out of sync |

## Verification Criteria

### Component Tests (CT)
| Test Name | ITPF Test Type | What it verifies | Risk mitigated | BAC |
|-----------|----------------|------------------|----------------|-----|
| `AttributeRegex_MatchesCompoundLabelAttributeNames` | Functional | A deliberately-introduced temporary fixture (or an inline string sample, not a real source file) containing `CancelLabel="Some literal text"` is flagged by the broadened regex, where the old regex would have missed it | The exact blind spot this story closes for attribute names — proves the fix, not just that it compiles | BAC-1 |
| `CodeBlockContainsNoLiteralDisplayText_FlagsLiteralInCodeBlock` | Functional | A fixture `.razor` file with a literal display-text string assigned inside `@code` (and referenced from markup) fails the new test; an internal-only, non-rendered literal of the same shape does not | Confirms the new test catches the real case without false-positiving on legitimate internal `.cs`-style logic inside `@code` | BAC-1 |
| `CSharpSourceContainsNoLiteralDisplayText_FlagsLiteralDefaultParameter` | Functional | A fixture plain `.cs` file with a method default parameter like `string label = "Some literal text"` fails the new test | Directly reproduces (as a regression test) the exact shape of bug found and fixed in `AuditChange.cs` by the sibling story | BAC-1 |
| `ExistingFrontendComponentsTree_PassesAllFourOriginalAndThreeNewGuards` | Functional | Running all seven `FrontendSourceGuardTests` facts (4 existing + 3 new) against the real, current `Frontend/Components/**` tree passes with zero findings | The hardening doesn't introduce false positives against the actual, already-clean codebase — this is the test that proves the story is safe to merge | BAC-1, BAC-2 |

Manual verification: none needed — this is a pure test-infrastructure change with fully automatable verification.

## Blast Radius

- **Files directly modified:** `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs`, `docs/ONBOARDING.md`.
- **Dependent systems affected:** none — this is test-only; no production code path changes.
- **Regression risk:** the only real risk is false positives against the current, clean codebase breaking the build for everyone. Mitigated directly by `ExistingFrontendComponentsTree_PassesAllFourOriginalAndThreeNewGuards` above — if any genuine false positive is found while writing that test (e.g. a legitimate internal `.cs` string that happens to match the display-text name heuristic), extend the existing `KnownHardcodedBusinessLists`-style allow-list rather than loosening the regex broadly.

## Test Data Requirements

- **Fixtures needed:** small, purpose-built fixture files (not real production `Frontend/` files) exercising each new regex's positive and negative cases — place them under the test project itself (e.g. `tests/Web.Blazor.Tests/Fixtures/SourceGuard/`), not under `Frontend/Components`, so they don't themselves get caught by the very guard they're testing against the real tree.
- **Seed data:** none.
- **Edge case data:** an attribute name that legitimately ends in "Label" but isn't display text (if one exists in the codebase — grep for `\w+Label=` broadly before finalizing the regex, to confirm no non-text attribute like a CSS class or data attribute happens to share that suffix).

## Out of Scope

- `EveryLiteralResourceKeyExistsInAllThreeCatalogs`'s dynamic-key blind spot (`T[variableKey]`, `T.Role(...)`, `T.Resolve(...)`, `T.Format(...)` variants) — deliberately left open per the Context section's rationale (false-positive risk on legitimately dynamic lookups outweighs the benefit).
- Any actual production hardcoded-text fix — this story's audit found none needed in `Frontend/Components/**`; see `localize-backend-literal-fallbacks` for the one real frontend fix found (`AuditChange.cs`, in a plain `.cs` file this story's new `CSharpSourceContainsNoLiteralDisplayText` test would have caught had it existed first).
- Extending the guard's scope beyond `Frontend/Components/**` (e.g. to `Frontend/Platform`, `Frontend/Api`) — the audit found developer-facing English exception messages there (`RbiApiTransport.cs`, `RBI.Authentication/*`) that don't appear to leak into the UI; bringing that directory under this guard is a separate, larger decision (would need to distinguish developer-diagnostic text from user-facing text in shared platform code) and was not asked for.
