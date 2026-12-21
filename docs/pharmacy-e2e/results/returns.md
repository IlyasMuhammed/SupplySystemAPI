# RT: returns (J) and history (K) - terminal T4

Specs: `SupplyChainFrontend/e2e/tests/returns/` (`10-returns-api`, `20-returns-ui`, `30-returns-shiftclose`, `rt.ts`, `rt-cache.json`).
Run: `E2E_TERMINAL=T4 npx playwright test tests/returns/<file> --reporter=list --output=test-results-rt --timeout=900000` (API spec ~17 min, UI spec ~33 min; logs `rt-run*.log` beside this file).
Data: own products `RT Paracetamol / Batchmed / Swapmed`, `UiMed / UiSwap` (cached in rt-cache.json), second store RT-BR (terminal RB1) for cross-store, seeded customers ali/sara used read-only for notes/lookup.
API specs run against the server rules (return/void/exchange/authorize endpoints); UI specs drive the till.

| ID | Result | Note |
|---|---|---|
| J-01 | PASS (API + UI) | refund 236, stock restored, shift cash expected -236, order RETURNED, return stock/finance posted, sales credit note number set |
| J-02 | PASS (API + UI) | 1 of 3: PARTIALLY_RETURNED, returnable 2 |
| J-03 | PASS | "Only 2 returnable"; UI qty capped |
| J-04 | PASS (API) | 40-day-old sale: 400 requiresManager reason WINDOW; cashier PIN cannot authorise, supervisor 4321 can; authorizedByUserId recorded |
| J-05 | PASS (API + UI) | reason required; reasons needing a note enforce it; empty line list refused |
| J-06 | PASS (API + UI) | credit note ACTIVE, balance = refund, listed under customer, shift storeCreditIssued +118, no cash out, redeemed later in a sale -> balance 0 |
| J-07 | PASS (API + UI) | 10% fee: 11.80 deducted, refund 106.20; DEFECTIVE reason waives fee |
| J-08 | PASS | NEAR 5 + FAR 50: sold NEAR 5 + 2 FAR, return puts 5 back to NEAR and 2 back to FAR (each batch gets back what it gave) |
| J-09 | PASS (API + UI) | dearer exchange customer pays 177; cheaper exchange refunds 177 cash; underpayment refused |
| J-10 | PASS (API + UI) | customer orders listed in till and API |
| J-11 | PASS (API) | cross-store allowed by default; refused when store policy forbids ("does not accept returns from other..."); manager (CROSS_STORE) required then supervisor token works, `isCrossStore` true |
| J-12 | PASS (API + UI) | over no-auth limit: manager prompt, wrong PIN rejected, cashier PIN not accepted, supervisor 4321 accepted. See finding RT-2 |
| J-12b | PASS | cashier role: 403 on return, lookup, void, order list; no Return/Void in till |
| J-13 | PASS (API + UI) | void same shift: VOIDED, stock back, cash sales -236, reason required, cashier 403, cannot void twice, cannot return a voided sale; returned order cannot be voided |
| J-14 | PASS | void after close refused ("within the same shift"); return on closed shift refused "The shift is not open."; works again after reopening |
| J-15 | PASS | second return of same lines: "already been returned" |
| K-01 | PASS (UI) | history lists this shift newest first with matching totals |
| K-02 | PASS with observation | offline sale shows under "not synced yet" and leaves it after sync; after sync the server list stayed "No orders yet" even after Refresh (see RT-3) |
| K-03 | PASS (UI) | detail lines/tender/status; return badge with original/reason; cashier cannot void |
| K-04 reprint | FIXME / feature gap | History detail offers only Void/Return/Exchange; receipt reopens only for not-yet-synced local sales and local returns. RT-1 |

## Findings

- **RT-1 (P2, feature gap, K-04).** No reprint of a past (synced) sale from History. A pharmacy cannot reprint yesterday's receipt. `pos-history.component.ts` only has `openReceipt(LocalOrder)` for unsynced orders.
- **RT-2 (observation, J-12).** A supervisor session returning above `maxReturnNoAuth` still gets "Manager authorization required" (400, reason AMOUNT) - the supervisor must enter their own PIN in the prompt; no bypass. The cashier role cannot do returns at all (403), so "cashier over limit -> manager prompt" only ever applies to supervisor/manager sessions. Confirm that is intended.
- **RT-3 (P2/uncertain, K-02).** After an offline sale synced, `history-server` showed "No orders yet." for the terminal/shift though the local list cleared. `pos-history.component.ts:fetch` filters by `state.shift()` and needs `canView() && conn.online()`; likely the PY issue 1 (PIN sign-in timeout leaving an offline session without cashier token). Not isolated further.
- **RT-4 (known PY issue 1).** Slow PIN sign-in fell back to an offline session: return lookups answered "Receipt ... was not found" / "No sales found" (J-07, J-12, J-10, J-13 failed first time). Test helpers now reload and re-PIN (logged `NOTE RT-REPIN`) and J-12 needed one retry. Not an RT bug but makes returns unusable for a cashier until re-PIN.
- Test bugs fixed: doReturn's helper reopened the shift (J-14); K-02 offline pill needs an explicit `offline`/`online` window event in headless Chrome.

## Perf
Return API call ~5 s, sale via sync ~5 s, UI return flow 1-2 min end to end under load; PIN sign-in 15-25 s.
