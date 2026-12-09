---
id: evidence-harden-frontend-source-guard-tests
spec: ./spec.md
status: pass
created: 2026-12-09
revision: 025d226
---

# Evidence Pack: Harden FrontendSourceGuardTests against its known blind spots

## Verdict

**Overall:** pass — 2 of 6 checks available ran and passed (this is a test-only, frontend-only
change; the other checks don't apply to it). 2 lanes (coverage threshold, secret scan) are not
wired into this project and are listed under Not verified.

## Checks that ran

| Check | Tool | Result | Detail |
|-------|------|--------|--------|
| Build | `dotnet build` | pass | `tests/Web.Blazor.Tests` builds with 0 errors, 0 warnings (fixed 4 `xUnit2008` analyzer warnings on the first draft of the new regression tests by switching to `Assert.Matches`/`Assert.DoesNotMatch`). |
| Tests — Frontend unit (`Web.Blazor.Tests`) | `dotnet test` | pass | 282/283 passed. The 1 failure (`LocalizationCompletionTests.AllThreeBusinessCatalogsHaveIdenticalKeysAndPlaceholders`) is the same pre-existing, unrelated date-format-placeholder mismatch documented in both sibling stories' evidence packs. All 9 `FrontendSourceGuardTests` facts (4 existing + 2 new + 3 regression tests for the fix itself) pass against the real `Frontend/Components` tree with zero findings — confirms no false positives were introduced. |

## Not verified

| Lane | Why | Where it would be caught instead |
|------|-----|--------------------------------|
| Lint (dedicated linter) | No standalone lint tool configured | CI's own build step |
| Coverage threshold | No threshold enforced locally | CI |
| Dependency CVE scan | No dependency changes in this PR (test-only, no new packages) | n/a |
| Secret scan | Not wired locally | CI's full-history credential scanner at publication |
| Backend / integration suites | This story touches only `tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs` and `docs/ONBOARDING.md` — no backend or integration code path is affected, so those suites were not re-run for this PR. | n/a |

## For the reviewer

- `CSharpSourceContainsNoLiteralDisplayText`'s regex only flags a variable/parameter/property whose
  **name** suggests display text (ends in `Label`, `Title`, `Description`, `Eyebrow`, `Text`, or
  `Message`). It would **not** have caught the exact `AuditChange.cs` bug the sibling story fixed —
  those parameters were named `yes`, `no`, `unavailable`, none of which match the heuristic. The
  spec's own example (`string label = "..."`) already signals this is the general-purpose,
  name-based version of that bug, not a literal reproduction; catching bare non-suggestive names
  without a type/usage signal would risk flagging ordinary non-text string parameters (a
  `comment`, a `code`, a `value`) too aggressively. Flagging this limitation explicitly rather than
  claiming broader coverage than the implementation has.
- Both new checks explicitly exclude values shaped like a resource key (`^[a-z][a-z0-9]*(?:[.-][a-z][a-z0-9]*)+$`)
  assigned to a variable — found during implementation that `Reports.razor` already has exactly
  this pattern (`_periodsMessage = "reports.periods-empty"`, later resolved via `T[_periodsMessage]`),
  which would otherwise have been a false positive on an already-correct pattern.
- No production code in `Frontend/Components` changed — confirmed by running all 9 facts (not just
  the 2 new ones) against the real tree with zero findings, both before and after this change.
