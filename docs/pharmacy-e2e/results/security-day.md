# Security (N) and real-day (O) results - terminal T8

Status: COMPLETE (last run 2026-12-18). Specs: `SupplyChainFrontend/e2e/tests/security-day/`. Logs: `se-day-run1.log`, `se-day-run2.log` in this folder.

## Section N (run with E2E_ROOT_EMAIL/PASSWORD for cross-tenant probes, read-only)
| Case | Result |
|---|---|
| N-01a stores/terminals/sync of another org | PASS (after test fix: root sees all orgs, so "foreign" is now only the known other-org stores; cashier gets 403 on store list, accepted) |
| N-01b orders/customers/stock/product detail | PASS (test fix: foreign product must not be visible to the E2EPHARMA user) |
| N-01c void foreign order / sync foreign terminal | PASS |
| N-02 pharmacy payload only for pharmacy org | PASS (44,084 non-pharmacy rows inspected, none with batches/medicine; 1.7 min) |
| N-03 api/pos/* without token | PASS (401, also for garbage token) |
| N-04 cashier cannot manage stores/terminals/staff | PASS (403) |
| N-05 customer lookup/add need POS permission | PASS |
| N-06a/b PIN never in responses or traffic | PASS |
| N-07a hostile names stored as plain text | PASS |
| N-07b hostile name shown as text on till | PASS |
| N-08 token expiry | not in this slice's specs (SKIPPED, not requested) |

## Section O (day) - all through the real till UI, money/stock/receipt asserted at each step
| Case | Result |
|---|---|
| O-01 morning to close (10 baskets, return, void, cash drop, exact count, reconcile) | PASS (11.9 min) |
| O-02 stock-out + Alternatives, cheapest in-stock generic | PASS |
| O-03 expired + good batch, big qty stops at sellable | PASS |
| O-04 new customer quick-add, next-day phone lookup, return to same customer | PASS |
| O-05 PO -> GRN -> QC -> approve -> till sells same day, FEFO | PASS (3.7 min) |
| O-06 offline selling incl. near-expiry, sync, no duplicates, FEFO | PASS |
| O-07 shift change, each cashier credited | PARTIAL: order-level credit (cashierName, totals) PASS; shift-summary byCashier FAIL, see SE-1 |
| O-08 month-end expiry write-off, report empty, till clean | PASS |

## App findings
- SE-1 (medium, reporting): GET pos/shifts/{uuid}/summary byCashier is built from till SESSIONS. Orders made after an offline-style PIN sign-in (client 12 s PIN timeout falls back to an offline session while the till shows Online) have sessionUuid=null, so the cashier's sales are missing and the whole shift shows under the supervisor (observed: byCashier = [E2E Admin only], cashier 0, although orders carry cashierName=E2E Cashier and shift totals are right). Suggested fix: group byCashier by order.CashierUserId (fallback to session), not by session. Also the underlying slow-PIN fallback (an offline session that says Online and fails 'The server could not be reached' on open-shift and order detail) is a UX gap: the till should say Offline or retry the PIN.
- Test-harness notes (not app bugs): stock-adjustments quantity is signed (decrease = negative qtyAdjusted; adjType is only a label); a batch number keeps its first expiry (422 otherwise); expired batches can be written off by a negative adjustment.
- No app source patches proposed beyond SE-1.


## Test fixes made (all in own dir)
- 10-security: foreign store/product selection (see above); cashier 403 on store list.
- 00-setup: restores SE5-GOOD batch if a prior run consumed it.
- se.ts: a batch number keeps its original expiry (app returns 422 "already in stock with expiry"): reuse it.
- ui.ts openShiftAndSell: open-shift can fail with "The server could not be reached" when the till holds an offline-style PIN session (client PIN timeout 12 s falls back to offline); now locks, re-PINs and retries.
- 20-day O-03: depleted batch is absent from the list (treat as 0).

## Perf
API ~5 s per call, PIN sign-in 15-25 s; O-01 takes 3-7 min, O-04 3 min.
