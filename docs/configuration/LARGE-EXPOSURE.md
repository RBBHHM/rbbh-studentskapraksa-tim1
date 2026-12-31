# Velika izloženost — FINREP integration

## Business rule

For a reporting month use FINREP 40009 and the effective APP core capital on the same month-end date. Individual percentage = 40009 / core capital * 100. GCC percentage = sum of 40009 for **all legal members** / core capital * 100. A legal entity is flagged if either individual or GCC exposure strictly exceeds 10%; no rounding before classification. Member share = individual net / GCC net * 100 (undefined for zero GCC net). Display numbers to two decimals. 40007 and 40008 are supplied independently for transparency, not used to derive 40009.

The list/detail/export computes on demand for the latest published closed reporting month. No user input or manual override. Legacy boolean DB column is deliberately retained for deployment compatibility but reads ignore it; create/update/import cannot set it. The monthly report computes its explicit selected month and stores an immutable calculation snapshot in the existing report JSON, including all active legal registry entities with a valid relationship on month end, even without a limit. Its separate worksheet shows gross, adjustments, net, core capital, both percentages, GCC total and share. Old report snapshots are still readable. Existing daily/limit reporting is not redefined.

## Required approved view (not provisioned)

The bank source owner must publish an approved, SELECT-only FINREP view for completed monthly data. No actual FINREP DB/table name or rules for customer type/group joins were provided; the adapter does **not** guess those. The canonical view contract is:

| Column | Required contract |
| --- | --- |
| Report_Date | SQL date, month end, only complete and published periods |
| Maticni_broj | nvarchar(50), exact numeric bank MB, preserving leading zeros |
| Naziv_klijenta | nvarchar, customer name |
| GccNumber | nvarchar(50), group number as of Report_Date, null for ungrouped |
| 40007 | decimal, RWA Total Balance and Off Balance Exposure |
| 40008 | decimal, RWA Total IV Balance and IV Off Balance Exposure |
| 40009 | decimal, RWA Total Net Balance and Off Balance Exposure |

The view must exclude physical persons, return exactly one row per MB/date, include **every legal member** of every GCC including members outside the registry, and supply actual zero rows when there is no exposure. All amounts must be BAM and same units as APP core capital. If raw FINREP is multiple rows per MB, the owner must confirm the aggregation and mapping in the view. Ensure indexes on Report_Date + MB/GCC; periods must be published atomically and not edited during reporting. Registry MB/GCC mappings must match the period; a mismatch is not taken as zero. Historical relationship changes/deactivations require source-owner reconciliation before historical report generation (registry does not provide full point-in-time membership history).

Configure via protected deployment settings, not committed credentials:

- LargeExposure__Enabled=true only after matching and UAT verification.
- LargeExposure__View=dbo.<approved_view>
- LargeExposure__Currency=BAM
- LargeExposure__ConnectionString=<secret-backed SELECT-only FINREP connection>

The feature defaults to disabled. When unavailable, legal registry stays usable and shows calculation unavailable; an enabled monthly report fails rather than finalize an incomplete calculation. No daily scheduled job is necessary for calculation on read; monthly publication and requesting a monthly report trigger the calculation.

## Acceptance checks

- Below, exactly, and just above 10% with the same displayed rounding.
- GCC totals above 10% with individual members below 10%, including members outside registry.
- Group share and zero group exposure; no divide by zero.
- Missing/duplicate MB, mismatched GCC, zero/missing capital and insufficient source access.
- Verify live FINREP totals against a bank-approved reference month before enabling.
- Confirm authorized legal registry readers may view these financial amounts.
