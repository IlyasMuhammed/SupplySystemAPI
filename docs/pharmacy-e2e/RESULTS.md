# Pharmacy + POS end-to-end results (2026-12-17/19)

Tenant: throwaway org `E2EPHARMA` (Pharmacy, PK, store PHARM-E2E, 18% GST exclusive), local API on LocalDB `SMS_Dev`. Per-area detail: `results/*.md`. Specs: `SupplyChainFrontend/e2e/tests/`.
Caveats: the API answers in 4-7 s per call on this machine (PIN sign-in 15-25 s), so the online-speed targets could not be judged here. Most areas were run in several partial runs, not one green end-to-end run.

## Summary by area

| Area | Cases | Pass | Fail | Blocked / skipped | Notes |
|---|---|---|---|---|---|
| Search, shelf, out-of-stock, alternatives, cart (C D E F) | 64 | 54 | 0 | 7 skipped/fixme, 3 unreconciled | C-04 now fixed and passing |
| Customers, payments, receipts (G H I) | 38 | 38 | 0 | I-04 skipped (Email button disabled) | server totals and posting verified on every sale |
| Returns, exchange, void, history (J K) | 25 | 24 | 0 | K-04 fixme (no reprint of a synced sale) | |
| Offline, sync, viewports, performance (L P) | 25 | 21 | 2 | L-03 blocked, L-10 skipped | P-01b fixed at 3 of 4 sizes; P-05b is machine speed |
| Access, PIN, shifts, cash (A B) | 27 | 23 | 3 (A-12, B-07, + 1 spec fixed) | | B-07 server fix needs an API restart |
| Back office stock flow (M) | 18 | 14 | 1 (M-06 reason) | M-12 blocked (Logistics not licensed), M-18 partial, M-01 org side only | |
| Security + full-day scenarios (N O) | 21 | 19 | 1 (O-07 per-cashier summary) | N-08 not run | O-01..O-06, O-08 pass through the real UI |

## App bugs and gaps - status after the fix round

| # | Sev | Finding | Status |
|---|---|---|---|
| 1 | P1 | Till search ignored strength/form | **Fixed**, C-04 passes (search spec 12 of 12) |
| 2 | P1 | Cash out above the drawer accepted | **Fixed and verified live** after the API restart: a 9,999,999 cash-out against a 5,000 drawer returns 400 |
| 3 | P1 | Cart lost on reload | **Fixed** (kept in the tab session for the same cashier, cleared for another): F-12 and A-12 now pass |
| 4 | P2 | PIN sign-in fell back to an offline session while showing "Online" | **Fixed**: timeout 12 s -> 30 s, a visible "Offline sign-in" pill, and an unreachable server with no cached PINs no longer counts as a wrong PIN |
| 5 | P2 | Top bar clipped | **Fixed** at 1024, 768, 820 and 390 px (P-01b 4 of 4) |
| 6 | P2 | GRN create wiped typed batch/expiry | **Fixed** |
| 7 | P2 | QC reject reason not stored | **Fixed and verified live**: M-06 passes, the reason is saved on the GRN |
| 8 | P2 | Shift summary dropped sessionless cashier orders | **Fixed and verified live**: cashier orders without a till session are credited to the cashier |
| 9 | P2 | Stock adjustment ignored the type's direction | **Fixed and verified live**: Damage +1 returns 400 "A Damage reduces stock: enter a negative quantity." |
| 10 | P1 | First sync: every medicine "Out of stock" for 1-2 min | **Fixed**: tiles are not flagged and sales say "Stock is still loading..." until the first stock download |
| 11 | P3 | Pharmacy receipt only showed the product name | **Fixed** for strength and form; batch/expiry cannot be printed (batches are chosen by the server after the sale) |
| 12 | P3 | Back-office product search could not find by salt | **Fixed and verified live**: "Paracetamol" finds products by generic name |
| 13 | P3 | No reprint of a synced sale from History | **Fixed** for sales this device still holds ("Reprint receipt" button); sales from other devices need a server-side receipt, not built |
| 14 | P3 | Draft GRN accepted a past expiry silently | **Fixed**: "Already expired" shows under the date |
| 15 | P3 | Manager-PIN override for large discounts | **Not built, needs a decision**: cashiers have no discount right at all today; what limit, and who approves? |
| 16 | P3 | Receipt email disabled ("Coming soon") | **Not built**: needs the email sender wired for receipts |
| 17 | info | Device PIN lockout is device-local; supervisor unlock does not clear it | **By design**, document for the pharmacy (clear by waiting 5 minutes or from Settings) |

Tests after the fixes: till unit tests 191 of 191; Pos 124, Warehouse 69, Inventory 663 backend tests pass.

## Pharmacy-specific behaviour confirmed
Expired stock blocked; earliest-expiry batch sold first; returns restore the same batches; out-of-stock sales blocked at the till (the server still accepts and flags `NEGATIVE_STOCK` for stale/offline cases); quick-add customer with duplicate protection across phone formats; stock and finance posting verified after every sale; tenant isolation and role checks hold.

## Go-live setup notes (from the back-office run)
PO and GRN submit need users in PROCUREMENT_MANAGER and role id 5 (called QC_INSPECTOR in the workflow, WAREHOUSE_OPERATOR in the role list); new suppliers are PENDING until approved; a PO must be Sent before a GRN; a cashier cannot open a shift; POS PINs are unique per store; Logistics must be licensed to transfer stock between warehouses; the GL setup must be completed before journals can be read.

## Left in E2EPHARMA (safe to delete the org)
Products/customers prefixed SC, PY, RT, OF, AC, BO, SE; users cashier/norole/bo-* @e2epharmacy.test; terminals T1-T8.
