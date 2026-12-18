# Back office (BO) - section M results

Agent BO, terminal T7, org E2EPHARMA. Specs: `SupplyChainFrontend/e2e/tests/backoffice/` (`m03`, `m04`, `m10`, `m14`, `m18` (till, run with `E2E_TERMINAL=T7`), `mmisc`). Data: BO-prefixed products P1..P6, supplier "BO Supplier Ltd", warehouse BO-WH2, customer "E2E BO Customer".
Helper scripts (own dir): `setup.mjs` (supplier/products/2nd warehouse), `mkusers.mjs` (extra users, see Setup findings), `staff.mjs` (POS PIN for the BO cashier).
Several specs keep state in `bo-state-*.json` so a re-run resumes instead of recreating POs/GRNs; delete those files for a clean run.

## Results

| Case | Result | Evidence |
|---|---|---|
| M-01 catalogue sync | PASS (org side) / BLOCKED (platform side) | Org admin sees PHARMACY "Medicine" catalogue, 22,032 products; 23 of 25 sampled rows have salt+strength+form (2 Urografin rows have no strength/form, catalogue data). Imported one (Serenace) into E2EPHARMA: lands in inventory with genericName/strength/dosageForm identical to the catalogue. Super-admin "sync from source" NOT run: it pulls from an external source into the platform catalogue (affects all orgs). |
| M-02 product details | PASS | Detail page shows salt/strength/form; Edit dialog saves pack size + DRAP no.; API confirms. |
| M-03 PO with searchable picker | PASS | Picker finds medicine by brand name, PO saved. GAP BO-G1: picker does NOT find a medicine by salt (`Cetirizine` finds nothing; `products?search=` ignores generic name). |
| M-04 GRN batch+expiry | PASS (see BO-1) | UI GRN with batch BO-M4 + expiry saved. A draft GRN can be saved with no batch/expiry (UI only shows "Required"), but Submit is refused: "Medicines cannot be received: ... needs a batch number and an expiry date." |
| M-05 QC gate | PASS | Submit -> PENDING_QC: stock 0. QC confirm (UI, user in role 5) -> PENDING_APPROVAL: stock still 0. Inventory-manager "Approve & Post Stock" -> APPROVED: batch BO-M4 qty 100 with expiry 2027-12-30. Cannot submit without receiving check (PASS/FAIL per line) nor QC-confirm without saved inspection. |
| M-06 QC reject | PASS stock / FAIL reason kept (BO-2) | GRN REJECTED, nothing stocked. The reason typed in the dialog is not stored on the GRN (rejectionReason/qcNotes null). |
| M-07 past expiry on GRN | PASS (late) | Draft with expiry 2026-01-01 is accepted at create (no warning); Submit refused: "Medicines cannot be received: ... batch BO-EXP-1 expired on 01 Jan 2026." No stock. |
| M-08 received stock sells on till | PASS | Till T7: 2 x BO Amoxil sold, FEFO took the earlier-expiring batch BO-A1 (2027-10) not BO-M4 (2027-12); stock fell by 2 on BO-A1 only. |
| M-09 opening stock with batches | PASS | Two batches loaded (25 @ +200d, 15 @ +500d); `pharmacy/batches` and till `pos/sync/stock` both show 40 with the same two batches and expiries. (Loaded through the adjustment screen's API; no separate opening-stock import was tested.) |
| M-10 adjust down with batch | PASS | UI: picker searched "BO Flagyl", batch BO-ADJ1 -5: 20 -> 15. |
| M-11 increase needs batch+expiry | PASS | UI: no batch / batch only: nothing recorded, no stock; batch + expiry: +10 recorded with expiry. |
| M-12 transfer between warehouses | BLOCKED | Only transfer path is Logistics delivery of type TRANSFER; `MODULE_LOGISTICS` is not licensed for the pharmacy org (403 MODULE_NOT_LICENSED) and no transfer screen is in the pharmacy menu. Created 2nd warehouse BO-WH2 but nothing to drive. |
| M-13 supplier return | PASS | UI form: batch dropdown picks BO-RET1; stock untouched until dispatch; after approve+dispatch 30 -> 20. A return of 500 from a batch holding 20 is refused ("batch BO-RET1: 20 in this warehouse, 500 to return"). |
| M-14 expiry report | PASS | API + page: BO-OLD expired (5 x 10 = 50.00), BO-NEAR 8 x 10 = 80 with ~20 days; D1 B-OLD expired, B-NEAR listed, B-FAR (400d) not; "Expired only" / "Next 30 days" filters work; expired total = sum of rows. |
| M-15 batch lookup permission | PASS | `pharmacy/batches` and `pharmacy/expiry-stock`: no-role user 403, anonymous 401, admin 200. |
| M-16 stock report vs till | PASS | `reports/stock-levels` = batches = till availability for P1,P2,P4,P5. P6: report 13 includes 5 expired, till 8 (expired excluded) - by design, worth knowing when reading the report. |
| M-17 customer in back office | PASS | Customer with phone 039997001 shown in the customers list. |
| M-18 finance after sale | PARTIAL | Sale on T7: order stockPosted=true, financePosted=true, postingError null. Journal entries/GL dashboard return 403 FINANCE_SETUP_REQUIRED (E2E org GL setup is at "DefaultsSet", step 5 opening balances not done), so journal/AR balance could not be inspected; no sales-invoice/customer-payment rows exist for the sale (POS posts via the gateway, not as invoices). Not changed: completing GL setup is org-wide and would affect other agents. Lead: `POST finance/setup/complete` (after opening balances) then re-run `m18`. |

## App bugs / gaps

**BO-1 (medium) - GRN create screen wipes what the clerk types.** Selecting a PO fires `GET purchase-orders/{uuid}` twice (two `onSelect` events); the second response resets `lineInputs` (grn-create.component.ts `loadPoLines`: `this.lineInputs = []` then refill) after the user has started typing, so qty/batch/expiry disappear. Hidden on a fast network, certain on a slow one (observed with the 5 s API). Smallest patch in `onPoSelect`:
```ts
const po = event.value ?? event;
if (po && typeof po === 'object') {
+  if (this.selectedPo?.uuid === po.uuid) return;   // onSelect can fire twice
   this.selectedPo = po;
```
(`onPoClear` already sets `selectedPo = null`, so re-selecting after clearing still works.) Test works around it by waiting for both responses.

**BO-2 (low/medium) - QC reject reason is not kept on the GRN.** `GrnService.QcRejectAsync` passes `req.Reason` only to `_workflow.RejectByDocumentAsync`; `GrnQcStatusHandler` "REJECTED" case sets status only. GRN `rejectionReason`/`qcNotes` stay null, so the GRN page cannot show why. Patch: after the workflow call in `QcRejectAsync`, load the GRN and set `grn.RejectionReason = req.Reason` (or pass the reason through the status handler). Spec: `m04` M-06 (`expect.soft`).

**BO-G1 (gap, low) - back-office product picker cannot search by salt/generic name** (till can). Suggest adding `Pharma.GenericName` to the `products?search=` predicate.

**BO-G2 (observation) - drafts accept a past expiry and missing batch;** refusal happens only at Submit (clear message). Acceptable, but a warning at entry would help.

## Setup findings for a real pharmacy go-live (not code bugs)
- PO Submit fails with "role 2 (PROCUREMENT_MANAGER) has no active users assigned" and GRN Submit with "role 5 (QC_INSPECTOR) has no active users assigned": the approval workflows need a user in each role. The E2E org had none; I created `bo-proc@` (PROCUREMENT_MANAGER), `bo-wh@` (WAREHOUSE_OPERATOR = role 5, also holds GRN_QC_CONFIRM), `bo-inv@` (INVENTORY_MANAGER, GRN_APPROVE), `bo-pos@` (POS_CASHIER), all password `E2e@Pharma2026`. The workflow labels role 5 "QC_INSPECTOR" while the role list calls id 5 WAREHOUSE_OPERATOR - confusing to configure.
- A supplier is created PENDING and is absent from the PO supplier picker until approved (`POST suppliers/{uuid}/approve`).
- PO must be Sent (not just Approved) before a GRN can be created.
- A POS cashier cannot open a shift ("A supervisor has to open the shift"); my API helper opens T7's shift as the admin supervisor.
- Different POS staff may not share a PIN ("This PIN is already used by another staff member"); BO cashier PIN is 2469.
- GL setup of the E2E org is unfinished (see M-18).
- Till "Your session has expired. Sign in with your PIN again." appeared on shift-open on T7 while another run of mine had done a PIN sign-in with the same admin user (API `pos/auth/pin`); other agents' logs show the same message. Suggest the lead check whether a PIN sign-in of a user on one terminal invalidates that user's session on another (matters for a pharmacy with 2 tills and one supervisor).

## Performance / environment
- API logins 12-20 s under 7-agent load, with stretches of minutes where login and list calls timed out (HeadersTimeout); several of my runs failed only for that and passed on retry (M-18 needed `--retries`).
- Test-results dir is shared: other agents' runs deleted my artifacts mid-run; I used `--output=test-results-bo*` and removed them.

## Run notes
Final state of runs: m03, m04 (M-04,M-05 ok; M-06 soft-fail BO-2; M-07 ok), m10 (M-10, M-11, M-09 ok), m14 ok, mmisc (M-02, M-13, M-15, M-16, M-17, M-01 ok), m18 ok on retry (journal check = PARTIAL, see M-18). Full single-pass re-run of every file was not possible in one go because of the API stalls; each spec was run to green individually. Re-run `m04` from scratch (delete `bo-state-m04.json`) to re-prove M-04/M-05 stage by stage (M-05 stage assertions passed on the first full run; later runs resume from the approved GRN).
