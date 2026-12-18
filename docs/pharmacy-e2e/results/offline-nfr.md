# Offline / sync (section L) and non-functional (section P) - terminal T5

Specs: `SupplyChainFrontend/e2e/tests/offline-nfr/` (`00-setup`, `10-offline-sync`, `20-nfr`, `30-topbar`, helpers `data.ts`, `helpers.ts`, `fixture.ts`).
Run: `E2E_TERMINAL=T5 npx playwright test tests/offline-nfr/<file> --reporter=list --output=test-results-of`.
Own data: products `OF Panadol Test`, `OF Brufen Test`, `OF Expiring/Count/Credit/Fefo <run>`, 60 service items `OF Svc 01..60`, customer `E2E OF Credit Customer` (03999500001, limit 3,000). No seeded D1..D9 stock touched.

## Results

| ID | Result | Notes |
|---|---|---|
| L-01 sell while offline | PASS | `context.setOffline(true)`; order in Dexie (`pending`, `isOffline`), top bar "1 queued", receipt shows total 236.00, print button works (window.print called), server has no order yet and stock unchanged |
| L-02 back online syncs | PASS | queue pill disappears, order has a server number, exactly 1 server order, stock down by the quantity sold |
| L-03 reload while offline | BLOCKED (cannot be tested on `ng serve`) | The service worker is registered only in production builds (`src/app.config.ts`: `enabled: !isDevMode()`), so under `ng serve` a browser-offline reload gives `net::ERR_INTERNET_DISCONNECTED`. Needs a production build served over HTTP (`ng build` + static server) - not done (rules: no rebuilds). |
| L-03b substitute: reload with the API unreachable | PASS | API requests aborted, page loads from dev server: PIN pad accepts the cashier PIN from cached hashes, shell shows Offline, catalogue and prices come from Dexie, an offline sale completes and syncs when the API returns. This covers the device-data half of L-03, not the app-shell cache. |
| L-04 idempotent resend | PASS | a synced order put back to `pending` and re-pushed returns the same order number; 1 server order, stock not deducted twice. L-04b: reconnect plus a simultaneous "Sync now" gives 1 order |
| L-05 offline credit | PASS | within limit (708 of 3,000) allowed offline, payload `offlineCredit=true`, synced order carries flag `OFFLINE_CREDIT`; 14,160 refused with "Credit limit exceeded (offline)..." and no Complete button |
| L-06 failed sync items + retry | PASS | order with an unknown variant: server refuses ("Product variant ... was not found."), top bar "1 queued · 1 failed", listed in Settings > failed table with offline number and error; after healing, "Retry failed" syncs it and the table disappears |
| L-07 full resync | PASS | customer created on the server after boot appears after "Full sync" (found offline by phone); lastPullAt / lastStockAt change; sync log shows the full sync |
| L-08 stale banner | PASS | lastPullAt set 50 h back, API blocked, reload: banner "Prices, stock and customers were last refreshed 2 days ago..." shown, selling still possible |
| L-09 expired meanwhile, on sync | PASS with OBSERVATION (OF-1) | offline sale of 2 against a batch that was back-dated to yesterday before reconnect: server accepted it, order carries flags `OFFLINE` and `EXPIRED_STOCK` (shown as pills on receipt/history). Not refused, not silently lost, but there is no error/toast - cashier sees only a small flag pill. See OF-1 |
| D-08 (offline) | PASS | OF Fefo: near batch 20 + far batch 50. Offline sale of 20 removes the "Exp" near-expiry badge (next unit is from the far batch); one more sells; after sync server batches `OF-NEAR` 0, `OF-FAR` 49 |
| D-10f (offline) | PASS | stock 5: offline sale of 4, then quantity 2 refused "only 1 in stock", 1 sells, then tile refused "out of stock"; after sync server available = 0 (not negative) |
| L-10 update prompt | SKIPPED | needs a new production build and a service worker (see L-03) |
| P-01 1024x768 and 768x1024 | PASS for sell/pay/receipt screens; FAIL OF-2 for the top bar | complete sale at both sizes, no horizontal overflow, cart/pay/total visible; screenshots in `tests/offline-nfr/shots/`. Top bar clips (see OF-2) |
| P-02 390x844 | PASS (top bar item under OF-2) | bottom nav Products/Cart/Pay/More, sale completes, no horizontal overflow. Settings and Lock icons sit off-screen at 390 in the top bar (scroll only) |
| P-03 keyboard | PASS | search box has focus after unlock; scanner-style barcode + Enter adds, second scan makes qty 2; F8 opens payment; Enter in amount adds tender; confirm reachable and works with Enter; Tab walks products > cart > Pay > top bar > search with no hidden stops |
| P-04 zero console errors | PASS | online + offline + reconnect flow (search, add, qty, customer, card sale, history, offline sale, sync, lock): no uncaught errors, no 4xx/5xx. Only 3 browser-level `net::ERR_INTERNET_DISCONNECTED` lines, produced by requests made while the context was offline (expected) |
| P-05 add-to-cart < 100 ms | PASS | median 2 ms, max 3 ms over 12 products |
| P-05 payment complete: offline | PASS | 113-138 ms |
| P-05b payment complete online < 2 s | FAIL (environment/perf, OF-3) | 8.6-15.3 s; the sale call `POST pos/orders/sync` is awaited before the receipt shows and every API call is 4-6 s here with 7 agents running |
| P-06 60 lines | PASS | 60 distinct lines, item count 60, total 2,796.60 (2,370 + 18%) on screen and receipt, server order has 60 lines and the same total (about 3 min including slow API) |

Counts: PASS 21 (incl. substitute), FAIL 2 (OF-2 top bar clipped, P-05b online speed - env), BLOCKED 1 (L-03), SKIPPED 1 (L-10).

## Findings

**OF-2 (Low/Medium, P-01/P-02) top bar clips controls at 768 to 899 px and on phones.**
`pos.scss` hides the nav labels (`.hide-sm`) only below 768 px, but the top bar already overflows at 768 (portrait tablet) and 820: the Lock button's right edge is at x=833 in a 768 wide viewport (with a "N queued" pill it is worse); at 390 Settings and Lock are off-screen. The bar scrolls (`overflow-x:auto`) so nothing is lost, but Lock and Settings are not visible and nothing hints at scrolling. Proposed patch, `SupplyChainFrontend/src/app/pos/ui/pos.scss`:
```diff
-    @media (max-width: 767.98px) {
-        .pos-top .hide-sm { display: none; }
+    @media (max-width: 899.98px) { .pos-top .hide-sm { display: none; } }
+    @media (max-width: 767.98px) {
         .pos-bottom {
```
(and for 390 px also drop `.t-sub` / the Online text, or move Lock/Settings into the "More" tab). Test `30-topbar.spec.ts` (P-01b) fails until fixed.

**OF-1 (observation, L-09).** The server accepts an offline sale whose stock expired in the meantime (flags `OFFLINE`, `EXPIRED_STOCK`) and books it; there is no failure list entry, toast or notice to the cashier. The brief says "visible error, not silent loss": data is not lost and the flag is visible in history/receipt, so I marked it PASS, but the lead should confirm that a flag pill is enough (no back-office alert was checked).

**OF-3 (environment/perf).** Online payment completion 8-15 s vs target 2 s: the till waits for `pos/orders/sync` (timeout 15 s) before showing the receipt. With this API every call costs 4-6 s, so the target cannot be judged here; re-measure on the production host. Add-to-cart (2 ms) and offline completion (about 0.13 s) are fine.

**Observation, first boot (not logged as bug).** On a freshly bound device the till opens before the first pull finishes: every medicine shows "Out of stock" and the banner says "last refreshed never". An early cashier can be told "out of stock" for everything for the first 1-2 minutes (slow API). Specs wait for the banner to disappear. Consider disabling tiles / showing "loading stock" until the first stock snapshot arrives.

## Shared-file issues (for the lead; I did not edit them)
1. `e2e/tests/till.ts` `prepareDevice`: the picker regex `new RegExp(\`\\b${TERMINAL}\\b\`)` never matches the button name "Till 5T5 · E2E Pharmacy" (no word boundary between "5" and "T"), so the shared `test` fixture hangs on the terminal picker for every terminal. Fix: use `new RegExp(\`${TERMINAL} ·\`)`. My own copy with the fix is `tests/offline-nfr/fixture.ts`.
2. `playwright.config.ts` json reporter writes the shared `results.json` and failures write to the shared `test-results/`; I ran with `--reporter=list --output=test-results-of` to avoid clobbering other agents.
3. Run all my files with `E2E_TERMINAL=T5`; `00-setup.spec.ts` must run first (creates `of-seed.json`, about 2.5 min).

## Timings
PIN sign-in / first boot of a device 1-4 min under load; login API call 14 s; offline sale to receipt 0.13 s; reconnect to queue drained 10-30 s; 60-line basket test 3 min end to end.
