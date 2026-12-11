# Hardcoded business values — inventory

Source: RBBHDT-569 ("Ukloniti hardkodirane poslovne vrijednosti i uvesti centralizovane
šifrarnike"). Full codebase sweep for hardcoded roles, permissions, statuses, limit types,
DA/NE values, dropdown values, validation messages and business classifications.

Status: FIXED (converted to a code list by this story), COMPLIANT (already centralized,
no change needed), EXEMPT (reviewed and intentionally kept as code, with rationale).

| Area | Item | Status | Notes |
|---|---|---|---|
| Statuses | Period unlock-request status filter (`Period.razor` `Statuses`) | FIXED | Now sourced from the `UNLOCK_REQUEST_STATUS` code list (`IsSystemRequired`) |
| Statuses | Guide record-status legend (`Guide.razor` `States`) | FIXED | Now sourced from the `RECORD_STATUS_LEGEND` code list (`IsSystemRequired`) |
| Roles | `ApplicationAccessRoles` constants | COMPLIANT | Role assignment is DB data (`Roles`/`UserRoles`); constants are technical invariants, not a hardcoded allow-list. No `[Authorize(Roles=...)]` literals found. |
| Permissions | `ApplicationPermissions` constants | COMPLIANT | Permissions are granted per user via the database; constants only name them. |
| Limit types | `Limits.razor` | COMPLIANT | Already sourced from the `VRSTE_LIMITA` code list. |
| Connection basis | `LegalEntities.razor`, `PhysicalPersons.razor` | COMPLIANT | Already sourced from `OSNOV_POVEZANOSTI` / `OSNOV_POSEBNOG_ODNOSA` code lists. |
| Validation messages | `Backend/Helpers/Validators/*` | COMPLIANT | Already routed through `BackendMessages.Message("validation....")` resource keys, not raw literals. |
| Dropdown `<option>` literals | `Frontend/Components/**/*.razor` | COMPLIANT | None found beyond the two items fixed above (`FrontendSourceGuardTests` guard, verified by direct grep). |
| Authorization policy | `Backend/Helpers/Constants/RolePermissionMatrix.cs` (role → permission grants) | EXEMPT | This is the application's authorization policy, not business configuration. Making it code-list-editable would let a business administrator grant arbitrary permissions to a role through data — a security-model change, not a hardcoded-value cleanup. Raise as a separate, security-reviewed initiative if the business wants role→permission grants to be runtime-editable. |
| Business classification | "Rezident"/"Nerezident" label, duplicated in `LegalEntityController.cs`, `LimitController.cs`, `ReportService.cs`, `LegalEntityService.Import.cs`, `RelatedPersonService.cs`, and the Yes/No radios in `PhysicalPersonForm.razor`/`LegalEntityForm.razor` | EXEMPT (follow-up candidate) | Real duplication (8 files), but it is label/string duplication, not a missing code list — `IsResident`/`ResidencyType` is a bounded binary classification driving different required-field rules in code, not an admin-editable option set. Recommended follow-up: consolidate behind one shared constant/resource-key pair. Out of scope for this story to keep it focused and low-risk. |
| UI vocabulary | `Indicator.razor` icon/tone switch | EXEMPT (permanent) | Icons are inherently code (an `AppIconName` enum value), not business data; cannot be sourced from a code list without a larger redesign. |
| Admin UI gap | Code Lists admin page has no control to mark a newly-added row as system-required | EXEMPT (known limitation) | Only a migration can create an `IsSystemRequired` category/row today. Documented in `docs/ONBOARDING.md`; no current category needs this after deploy. |

## Build-time enforcement

`tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs`'s
`MarkupHasNoLiteralSelectOptionsAndNoNewHardcodedBusinessLists` test already fails the build on
any new literal `<option>` or new static business list in `Frontend/Components`. Its
`KnownHardcodedBusinessLists` allowlist is empty as of this story — any future hardcoded
business list must be fixed, not re-added to the allowlist, unless it is reviewed and recorded
here with the same EXEMPT reasoning as the items above.
