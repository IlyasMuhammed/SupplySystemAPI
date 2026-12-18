# Pharmacy + POS — end-to-end test cases (Playwright)

Tenant under test: `PHARMACY-PK` (Pharmacy Demo PK), store `PHARM-01`, terminal `T1`, warehouse `WH-MAIN`.
Goal: confirm the till and the pharmacy back office behave like a real pharmacy before go-live.
Priority: **P0** = go-live blocker, **P1** = must work, **P2** = should work.
Type: UI = browser, API = checked through the API/database after a UI step, OFF = needs the browser set offline.

## 0. Test data (seeded by the `setup` spec, never reused between runs)

| Ref | Item | Purpose |
|---|---|---|
| D1 | Panadol 500 mg tablet, 3 batches: B-OLD expired 20 days ago (10), B-NEAR expires in 30 days (20), B-FAR expires in 400 days (50) | expiry, FEFO, near-expiry |
| D2 | Brufen 400 mg, only an expired batch (15) | fully expired = unsellable |
| D3 | Augmentin 625 mg, one batch far expiry (40) | normal sale, discount |
| D4 | Calpol syrup, no batch ever received | "not tracked" item still sells |
| D5 | Disprin, stock 0 | out of stock |
| D6 | Three makes of paracetamol 500 mg tablet at different prices (Panadol, Calpol 500, Abidol), two in stock | alternatives, cheapest first |
| D7 | Salbutamol inhaler (stored as "albuterol" in the medicine data) | British/US salt alias search |
| D8 | Non-medicine item (toothbrush) with barcode | mixed basket, barcode scan |
| D9 | Customers: Ali Khan `0300-1234567`, Sara Ahmed `+92 321 7654321` (credit allowed), no customer for `0345-0000000` | phone lookup, quick-add |
| D10 | Users: Cashier (PIN), Supervisor (PIN), a user with no POS role | roles |

---
## A. Access, device and sign-in

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| A-01 | P0 | Admin signs in to the portal | Open the portal, log in as pharmacy admin | Dashboard loads; menu shows pharmacy modules (Inventory, Warehouse, Procurement, POS), no manufacturing/HR items |
| A-02 | P0 | POS is licensed and visible | Open `/pos` | Start screen shows store PHARM-01 and terminal T1, not "POS not enabled" |
| A-03 | P0 | Device bound to terminal | Open `/pos` on a fresh browser profile, pick T1 | Terminal binds; next load goes straight to PIN pad |
| A-04 | P1 | Terminal already bound elsewhere | Bind T1 from a second profile | Refused with "Unbind first" message; first device unaffected |
| A-05 | P0 | Cashier PIN sign-in | Enter valid cashier PIN | Lands on shift/sell; topbar shows cashier name |
| A-06 | P0 | Wrong PIN | Enter 4 wrong digits | Error shown, no sign-in, dots cleared |
| A-07 | P1 | PIN lockout | 5 wrong PINs in a row | "Terminal locked until HH:mm"; correct PIN refused during lock; supervisor can unlock |
| A-08 | P1 | PIN length limits | Try 3 digits and 7 digits | Not accepted |
| A-09 | P1 | Lock / switch cashier | Press Lock, sign in as Supervisor | Previous session ended; new cashier name shown; open shift is kept |
| A-10 | P0 | User without POS role | Sign in as D10 no-role user | Cannot reach `/pos/sell`; redirected with no data leak |
| A-11 | P1 | Direct URL without sign-in | Open `/pos/sell` signed out | Redirect to start/PIN |
| A-12 | P2 | Session after refresh | Reload `/pos/sell` mid-sale | Still signed in, cart kept |

## B. Shift

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| B-01 | P0 | Cannot sell without a shift | Sign in with no open shift, go to `/pos/sell` | Redirected to shift screen |
| B-02 | P0 | Open shift with float | Enter float 5,000 and open | Shift OPEN, pill shows shift number |
| B-03 | P1 | Second shift on same terminal | Try to open another | "Terminal already has an active shift." |
| B-04 | P1 | Negative / blank float | Enter -1 or blank | Rejected |
| B-05 | P1 | Cash in (float top-up) | Cash in 1,000 reason FLOAT_TOP_UP | Appears in movements; expected cash increases by 1,000 |
| B-06 | P1 | Cash out (safe drop) | Cash out 2,000 reason SAFE_DROP | Appears in movements; expected cash drops |
| B-07 | P1 | Cash out above drawer cash | Cash out more than expected | Refused or clearly warned |
| B-08 | P0 | Close shift, exact count | Sell cash items, start close, count = expected | Variance 0, status RECONCILED |
| B-09 | P0 | Close shift, short count over threshold | Count lower than expected by more than threshold | Variance shown, needs note, status DISPUTED |
| B-10 | P1 | Cancel close and resume | Start close, then resume | Back to OPEN, selling allowed |
| B-11 | P1 | Cashier without SHIFT_CLOSE | Cashier opens close page | Blocked |
| B-12 | P1 | Sales blocked while closing | Shift CLOSING, try to sell | Sell page refuses |
| B-13 | P1 | Shift totals per tender | Sell cash, card, credit; view shift | Tiles show cash, card, credit and order count that match the sales |

## C. Finding products

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| C-01 | P0 | Search by brand | Type "Panadol" | Tile shows Panadol with price and salt line "Paracetamol 500 mg · Tablet" |
| C-02 | P0 | Search by salt | Type "paracetamol" | All paracetamol makes listed (D6) |
| C-03 | P1 | Salt alias | Type "salbutamol" and "albuterol" | Both find D7 |
| C-04 | P1 | Strength in search | Type "paracetamol 500" | Only 500 mg products |
| C-05 | P1 | Partial / mistyped text | "parace", "PANADOL" | Case-insensitive, partial matches work |
| C-06 | P0 | Barcode scan (hardware style) | Type D8 barcode quickly + Enter | Item added to cart once |
| C-07 | P1 | Unknown barcode | Scan `0000000000` | Clear "not found" message, cart unchanged |
| C-08 | P1 | Camera/Code128 barcode box | Use barcode dialog with valid and invalid code | Valid adds, invalid rejected |
| C-09 | P1 | Clear search | Press clear | Full list returns |
| C-10 | P2 | Large catalogue | Catalogue with 5,000+ medicines | Search returns in under 1 s, no UI freeze |
| C-11 | P1 | Inactive product | Deactivate a product in back office, sync | Not offered on the till |
| C-12 | P2 | Category/quick tiles | Use category filter if present | Only that category shown |

## D. Pharmacy shelf: batches and expiry

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| D-01 | P0 | Normal in-stock item | Open D3 | No expiry or stock warning; add to cart |
| D-02 | P0 | Near-expiry notice | Open D1 | "Near expiry" note shows the B-NEAR date (e.g. `31 Jan 2027` format); item still sellable |
| D-03 | P0 | Expired stock blocks sale | D2 (all expired): add to cart | Refused: "cannot be sold: the stock here is expired"; cart unchanged |
| D-04 | P0 | Partly expired, quantity within good stock | D1, quantity 70 (sellable = 20 + 50) | Allowed |
| D-05 | P0 | Quantity beyond sellable | D1, quantity 71 | Refused: "only 70 can be sold. The rest of the stock is expired." |
| D-06 | P0 | FEFO on server | Sell 25 of D1, then check batches in back office | 20 from B-NEAR, 5 from B-FAR; B-OLD untouched |
| D-07 | P1 | Expiry date boundary | Batch expiring today | Sellable today; blocked tomorrow |
| D-08 | P1 | Pending unsynced sales reduce shelf | Offline: sell 20 D1 (B-NEAR), then try 1 more | Next sale draws from B-FAR; sellable figure drops by 20 |
| D-09 | P1 | Never-received item sells | D4 | "Not tracked" badge; sale allowed; server books it below zero and flags NEGATIVE_STOCK |
| D-10 | P0 | Out-of-stock tile | D5 (stock 0) | Tile has red top edge, `data-stock="out"`, red "Out of stock" badge |
| D-10a | P0 | Out-of-stock item is refused (rule: pharmacy never sells below zero) | Tap D5 | Error toast "… is out of stock."; cart stays empty; Alternatives dialog opens if the item has same-salt makes |
| D-10b | P0 | Refused by every route | D5 via barcode scan, search+Enter, quantity edit, exchange cart | Same refusal each time; nothing added |
| D-10c | P0 | Never-received item is refused | D4 (no stock row) | "Calpol … is out of stock."; no sale, nothing sent to the server |
| D-10d | P0 | Quantity above what is left | D3 with 5 left: add 5 OK, plus once more / set quantity 8 | Refused "only 5 in stock."; line stays 5 |
| D-10e | P0 | Last unit sold flips the tile | D3 with 1 left: sell it, return to grid | Tile shows "Out of stock"; tapping it is refused |
| D-10f | P1 | Offline sales count against stock | Offline: sell 4 of 5, then try 2 | Second refused "only 1 in stock." |
| D-10g | P1 | Out-of-stock differs from expired | D2 vs D5 | D2 "Expired" badge + "stock here is expired"; D5 "Out of stock"; both blocked, different wording |
| D-10h | P1 | Item that holds no stock still sells | Service/consultation item (not stock-tracked) | "Not stock-tracked" badge; sells at zero stock |
| D-10i | P1 | Mixed basket | Cart has in-stock items, then add D5 | Only D5 refused; existing lines untouched; payment still works |
| D-10j | P1 | Payment-time recheck | Add item, reduce stock elsewhere (another sale), pay | Sale refused with the same message, cart kept |
| D-10k | P1 | Alternatives path | From the refusal, pick an in-stock alternative | Added at its own price; out-of-stock makes hidden until "show all", and disabled when shown |
| D-10l | P1 | Not a pharmacy | Euro Store till (no medicine data) | Out-of-stock items are NOT blocked there (unchanged behaviour) |
| D-10m | P1 | Server still safe | Replay an over-stock order via API | Server accepts and flags NEGATIVE_STOCK (offline/stale-snapshot safety net); no data lost |
| D-11 | P1 | Stock updates after sale | Sell 2 D3, refresh till | Available count drops by 2 |
| D-12 | P1 | Non-pharmacy item | D8 | No batch/expiry UI at all |
| D-13 | P1 | Weight / pack item | Item sold by weight or pack if configured | Quantity entry and price correct |
| D-14 | P0 | Server also refuses expired | Replay an order for D2 directly through the API | Server rejects or flags; no expired batch is consumed |

## E. Alternatives (generic substitution)

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| E-01 | P0 | Alternatives for out-of-stock brand | Open D5/Panadol-out case, tap Alternatives | Same salt + strength + form listed, in-stock first, then cheapest |
| E-02 | P1 | Default list is in stock only | Open Alternatives | Out-of-stock makes hidden; "show all" reveals them |
| E-03 | P1 | Pick alternative | Choose a make | Added to cart at its own price |
| E-04 | P1 | No alternatives | Medicine with a unique salt | "No alternatives" message, no crash |
| E-05 | P1 | Different strength never offered | Paracetamol 500 vs 650 | 650 not offered for 500 |
| E-06 | P2 | Alternatives for item with no salt data | Non-medicine | Control not shown |

## F. Cart, prices and discounts

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| F-01 | P0 | Add, plus, minus | Add D3, plus ×2, minus ×1 | Qty 2; line total = 2 × price |
| F-02 | P0 | Minus to zero removes line | Minus on qty 1 | Line removed, totals reset |
| F-03 | P1 | Same item added twice | Tap tile twice | One line, qty 2 |
| F-04 | P0 | Line discount percent | 10% on a line | Net, tax and total recalculated, 2 dp, rounded half away from zero |
| F-05 | P1 | Line discount amount larger than line | Amount > gross | Capped at gross |
| F-06 | P0 | Order discount percent | 5% order discount | Allocated across lines; grand total correct |
| F-07 | P1 | Discount above cashier limit | Cashier applies big discount | Manager authorisation prompt; wrong PIN refused; supervisor PIN accepted |
| F-08 | P1 | Tax exclusive store | Store with 17% exclusive tax | Tax added on top; total = subtotal + tax |
| F-09 | P1 | Tax inclusive store | Inclusive config | Total equals shelf price; tax shown informational |
| F-10 | P1 | No sales tax code (current demo) | Default store | Tax 0, totals = subtotals |
| F-11 | P1 | Clear cart | Press clear, confirm | Cart empty |
| F-12 | P1 | Cart survives refresh | Reload | Cart restored |
| F-13 | P1 | Totals match server | Complete sale; compare till total to server order | Identical to the cent |
| F-14 | P2 | Price changed at server | Change price in back office, sync, sell | New price used; stale price flagged PRICE_CHANGED if sold offline |
| F-15 | P2 | Very large quantity / 999 | Enter | Handled, no overflow |

## G. Customer: phone lookup and quick add (new, uncommitted)

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| G-01 | P0 | Walk-in sale | Complete a sale without choosing a customer | Order has no customer |
| G-02 | P0 | Find by phone, local format | Customer dialog, type `03001234567` | Ali Khan found |
| G-03 | P0 | Find by phone, with dashes/spaces | `0300-1234567`, `0300 123 4567` | Same customer |
| G-04 | P0 | Find by phone, international | `+923001234567`, `00923001234567`, `923001234567` | Same customer for all |
| G-05 | P1 | Find by name, code, email | Type "Ali", customer code, email | Found |
| G-06 | P0 | Unknown phone offers add | Type `0345-0000000` | "No customer has …" + name box + "Add customer and use on this sale" |
| G-07 | P0 | Quick-add saves and attaches | Enter name, add | Customer created, attached to sale; appears in back office with phone stored normalised |
| G-08 | P0 | Quick-added customer is searchable again | Search the same phone | Found, no add prompt |
| G-09 | P1 | Duplicate protection | Quick-add same phone in another format | No duplicate; existing customer returned |
| G-10 | P1 | Blank name | Leave name empty | Add button disabled |
| G-11 | P1 | Overlong name (>200) | Paste 250 chars | Capped/refused |
| G-12 | P1 | Offline add | Go offline, unknown phone | Add disabled with "connect to the internet" note; walk-in still works |
| G-13 | P1 | Server error on add | Force API 500 | Error shown in dialog, dialog stays, sale unaffected |
| G-14 | P1 | Partial phone | Type 4–5 digits | Name/code matching only, no wrong add prompt for short text |
| G-15 | P1 | Non-phone text with no match | "zzzz" | "No matching customers on this device", no add prompt |
| G-16 | P1 | Customer with credit | Pick Sara Ahmed | "Credit" pill; ON_ACCOUNT available at payment |
| G-17 | P2 | Change/remove customer | Re-open dialog, choose Walk-in | Customer cleared |
| G-18 | P1 | Quick-add permission | Cashier without customer-create right | Refused with message (or hidden) |

## H. Payment

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| H-01 | P0 | Quick cash, exact | Quick cash with exact tender | Order completes, receipt shown |
| H-02 | P0 | Cash with change | Total 850, tender 1,000 | Change 150 shown and on receipt |
| H-03 | P0 | Cash short | Tender below total | Pay disabled / error; balance due shown |
| H-04 | P0 | Card | Card for full amount, reference entered | Completes; card tile on shift +total |
| H-05 | P1 | Card above balance | Card amount > due | Refused (no change on card) |
| H-06 | P1 | Mixed tender | 500 cash + remainder card | Sum equals total; both recorded |
| H-07 | P1 | Mobile / bank transfer / cheque | One each | Recorded with reference |
| H-08 | P1 | Credit sale on account | Customer with credit, ON_ACCOUNT | PAID_CREDIT status; AR created |
| H-09 | P1 | On account without customer | Walk-in selects on account | Refused |
| H-10 | P1 | Credit over limit | Sale above credit limit | Flagged CREDIT_OVER_LIMIT or refused per policy |
| H-11 | P1 | Pay with store credit | Enter credit note number | Balance applied; credit note balance reduced |
| H-12 | P1 | Invalid / used store credit | Wrong number, fully used note | Clear error |
| H-13 | P1 | Double tap Confirm | Click confirm twice rapidly | One order only |
| H-14 | P1 | Back from payment | Return to sell | Cart intact |
| H-15 | P0 | Stock and finance posting | Complete sale, check back office | Stock reduced, `stockPosted` and `financePosted` true, no postingError |

## I. Receipt

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| I-01 | P0 | Receipt content | After sale | Store header/footer, receipt number, lines, qty, price, total, tender, change, cashier, date/time in local time |
| I-02 | P1 | Pharmacy receipt detail | Sale of D1 | Medicine name/strength shown as configured |
| I-03 | P1 | Print | Press print | Print dialog/paper layout without nav chrome |
| I-04 | P1 | Email receipt | Customer with email | Sends, success message; invalid email refused |
| I-05 | P1 | New sale from receipt | Press New | Empty cart |
| I-06 | P1 | Sync indicator | Offline sale | Shows "not synced", later "synced" |
| I-07 | P1 | Time zone | Receipt time vs wall clock | Same (UTC bug fixed earlier) |

## J. Returns, exchanges, store credit, void

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| J-01 | P0 | Return full sale, cash refund | Find by receipt no., select all, refund cash | Refund amount correct; stock restored; shift cash reduced |
| J-02 | P0 | Partial return | Return 1 of 3 | Remaining returnable qty = 2; order PARTIALLY_RETURNED |
| J-03 | P0 | Cannot return more than sold | Try qty above remaining | Blocked |
| J-04 | P1 | Return window | Order older than policy | Blocked or manager approval |
| J-05 | P1 | Reason required | Skip reason | Cannot continue |
| J-06 | P1 | Refund to store credit | Choose store credit | Credit note issued, printable, balance correct |
| J-07 | P1 | Restocking fee | Fee configured | Deducted from refund |
| J-08 | P0 | Returned medicine and batch | Return item sold from B-FAR | Goes back to that batch (or per policy); expired return not resold |
| J-09 | P1 | Exchange | Return item, take another | Net to pay/refund correct |
| J-10 | P1 | Customer-based lookup | Find orders by customer | Lists their orders |
| J-11 | P1 | Cross-store return | Receipt from other store | Allowed/blocked per policy with message |
| J-12 | P1 | Return needs manager | Cashier over limit | Manager auth prompt |
| J-13 | P1 | Void sale (same shift) | Void with reason | Status VOIDED; stock and finance reversed |
| J-14 | P1 | Void after shift closed | Try | Blocked |
| J-15 | P1 | Double refund | Refund same lines twice | Second blocked |

## K. History

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| K-01 | P1 | Today's orders listed | Open history | Sales from this shift, newest first, totals match |
| K-02 | P1 | Local vs server | Offline sale | Shown as local until synced |
| K-03 | P1 | Open order detail | Click an order | Lines, tenders, status and badges (return/exchange) |
| K-04 | P1 | Reprint from history | Reprint | Same receipt |

## L. Offline and sync

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| L-01 | P0 | Sell while offline | Go offline, complete cash sale | Order saved locally, queue count shows 1, receipt printable |
| L-02 | P0 | Back online syncs | Go online | Queue drains to 0; order on server; stock reduced |
| L-03 | P0 | Reload while offline | Reload page offline | App loads from cache with catalogue |
| L-04 | P1 | Sync is idempotent | Force resend | No duplicate orders |
| L-05 | P1 | Offline credit sale | On account offline | Allowed within tolerance, flagged OFFLINE_CREDIT; refused beyond |
| L-06 | P1 | Failed sync items | Break one order | Listed in settings; retry works |
| L-07 | P1 | Full resync | Settings → full sync | Catalogue/stock/customers refreshed |
| L-08 | P1 | Stale catalogue banner | Long offline | Stale indicator shows |
| L-09 | P1 | Server expired-stock refusal on sync | Offline sale made against stock that expired meanwhile | Handled with a visible error, not silent loss |
| L-10 | P2 | App update prompt | New build deployed | Update banner appears |

## M. Back office — pharmacy stock flow

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| M-01 | P0 | Medicine catalogue sync | System → catalogue sync to pharmacy | Medicines with salt, strength, form appear in inventory catalogue of the tenant |
| M-02 | P1 | Product details | Open a medicine in inventory catalogue | Generic name, strength, dosage form shown/editable |
| M-03 | P0 | Create purchase order (product search) | New PO, search product by name | Searchable picker finds medicines; PO saved |
| M-04 | P0 | GRN with batch and expiry | Receive against PO, enter batch no. and expiry | Saved; expiry required for medicines |
| M-05 | P0 | GRN goes through QC | Submit GRN | Cannot skip QC; stock only appears after QC accept |
| M-06 | P1 | QC reject | Reject a line | Stock not added; reason kept |
| M-07 | P1 | Past expiry on GRN | Enter expired date | Refused or warned |
| M-08 | P0 | Received stock sellable on till | After M-05, sync till | Batch visible with right expiry, sells FEFO |
| M-09 | P1 | Opening stock with batch | Load opening stock with batches | Shelf figures match on till |
| M-10 | P0 | Stock adjustment with batch | Adjust down D1 B-FAR by 5 | Batch quantity reduced; adjustment picker searchable |
| M-11 | P1 | Adjustment up needs batch/expiry | Increase stock | Batch + expiry required |
| M-12 | P1 | Transfer between warehouses | Transfer D3 | Source down, target up, batch preserved |
| M-13 | P1 | Supplier return | Return stock to supplier | Stock reduced even when otherwise empty rules apply; batch chosen |
| M-14 | P1 | Expiry stock report | Open inventory/expiry-stock | Lists D1 B-OLD as expired, B-NEAR as near expiry; values correct; filters work |
| M-15 | P1 | Batch lookup permission | User without inventory view calls shelf batches | 403 |
| M-16 | P1 | Stock report vs till | Compare stock-reports with till availability | Equal |
| M-17 | P1 | Customer appears in back office | After G-07 | Customer visible in partner list with phone |
| M-18 | P1 | Sales appear in finance | After H-15 | Journal/AR/cash entries exist and balance |

## N. Security and permissions

| ID | P | Scenario | Steps | Expected |
|---|---|---|---|---|
| N-01 | P0 | Tenant isolation | Org B user requests PHARMACY-PK orders/customers/stock via API | 403/empty |
| N-02 | P0 | Pharmacy data not sent to non-pharmacy | Euro Store catalogue request | No batches/medicine details |
| N-03 | P0 | API without token | Call `api/pos/*` | 401 |
| N-04 | P1 | Cashier cannot manage stores/terminals | Call manage endpoints | 403 |
| N-05 | P1 | Customer lookup/add endpoint requires POS permission | Call as plain user | 403 |
| N-06 | P1 | PIN never in responses/logs | Inspect network | No PIN or hash returned |
| N-07 | P1 | Input safety | Names/phones with `<script>`, quotes | Stored escaped, no script runs |
| N-08 | P1 | Token expiry | Expire access token mid-sale | Silent refresh, sale not lost |

## O. Real-day scenarios (scripts that chain the above)

| ID | P | Scenario |
|---|---|---|
| O-01 | P0 | **Morning to close.** Cashier signs in, opens shift (float 5,000), sells 10 mixed baskets (cash, card, one credit, one with phone-lookup customer), does one return and one void, cash drop, closes shift with exact count. Reports reconcile with finance. |
| O-02 | P0 | **Stock-out and substitute.** Customer asks for a brand with no stock; cashier uses Alternatives, sells cheapest in-stock generic. |
| O-03 | P0 | **Expired shelf trap.** Shelf has expired and good batches of one medicine; cashier tries big quantity, system stops at sellable. |
| O-04 | P0 | **New regular customer.** Unknown phone, quick-add, sale attached; next day same phone found instantly, return attached to same customer. |
| O-05 | P0 | **Delivery arrives.** Purchase order → GRN with batches and expiry → QC → till can sell it the same day, FEFO. |
| O-06 | P1 | **Internet drops for 20 minutes.** Keep selling offline including a near-expiry item, restore, everything syncs with no duplicates. |
| O-07 | P1 | **Shift change.** Cashier 1 locks, Cashier 2 signs in on the same shift, each one's sales credited correctly. |
| O-08 | P1 | **Month-end expiry clean-out.** Expiry report → adjustment to write off expired batches → report empty → till shows no expired stock. |

## P. Non-functional

| ID | P | Scenario | Expected |
|---|---|---|---|
| P-01 | P1 | Tablet viewport 1024×768 and 768×1024 | Till fully usable, no clipped buttons |
| P-02 | P2 | Phone viewport 390×844 | Usable or clear message |
| P-03 | P1 | Keyboard use | Search focus on load; Enter in barcode adds; Tab order sane |
| P-04 | P1 | No console errors | Zero uncaught errors across O-01 |
| P-05 | P2 | Performance | Add-to-cart < 100 ms; payment complete < 2 s online |
| P-06 | P2 | Large basket | 60 lines sells and totals correctly |

---
Counts (D has 27 with the out-of-stock rule, total 194): A 12 · B 13 · C 12 · D 24 · E 6 · F 15 · G 18 · H 15 · I 7 · J 15 · K 4 · L 10 · M 18 · N 8 · O 8 · P 6 = **181 cases** (P0 ≈ 50).

## How the run will be organised
1. `setup` spec seeds D1–D10 (via API) and signs in; one file per section (A–P) under `SupplyChainFrontend/e2e/pharmacy/`.
2. Run order: A → B → C–F → G–I → J–L → M → N → O → P, one worker (shared till and shift).
3. Each failure is logged with screenshot + trace, root-caused, fixed, and the failing case plus its neighbours re-run.
4. Results go to `docs/pharmacy-e2e/RESULTS.md`.

## Open items to confirm before running
- Which URL/environment to test (local `ng serve` + local API, or the deployed one) and whether the SMSGlobal Azure DB may be written to (API startup migrates it; test data would land in `PHARMACY-PK`).
- Decided: the till refuses out-of-stock sales for a pharmacy (D-10 group). A stale stock snapshot can still let one through; the server then books negative stock and flags it.
- Expected discount limit for a cashier (F-07) and the return window (J-04).
