# PY: customer phone lookup (G), payments (H), receipt (I) - terminal T3

Specs: `SupplyChainFrontend/e2e/tests/pay-customer/` (`00-setup`, `10-pay`, `20-customer`, `30-credit-receipt`, helpers, own `mytill.ts` fixture).
Run: `E2E_TERMINAL=T3 npx playwright test tests/pay-customer --reporter=list --output=test-results-py --timeout=420000`
Data: products `PY Alpha 100` (100), `PY Beta 500`, `PY Gamma 250`, `PY Delta 1000` (3000 each, batch expiry +500d); customers `E2E PY Credit Cust` 03999700001 (credit), `E2E PY Plain Cust` 03999700002, `E2E PY Mail Cust` 03999700003; quick-add tests use random 039997xxxxx phones.
Every sale test also checks, via the API: server order total == till total, `stockPosted` and `financePosted` true, no `postingError` (polled up to 2 min).

## Results (each case passed in a green run; see notes for caveats)

| ID | Result | Note |
|---|---|---|
| G-01 walk-in | PASS | order `isWalkIn` true |
| G-02/03/04 phone formats | PASS | 03999700002, dashes, spaces, +92, 0092, 92 all find the same customer |
| G-05 name/email/code | PASS | name + email + case-insensitive (code not asserted separately) |
| G-06 unknown phone prompt | PASS | |
| G-07 / G-07b quick-add attaches | PASS | customer on the server order, in back office, phone stored |
| G-08 searchable again | PASS | |
| G-09 duplicate (+92 format via API) | PASS | `created=false`, same uuid, no duplicate in back office |
| G-10 blank name | PASS | button disabled (also whitespace only) |
| G-11 250-char name | PASS | input capped at 200 |
| G-12 offline add | PASS | note shown, name box hidden, walk-in still sellable |
| G-13 server 500 on add | PASS | error in dialog, dialog stays, sale intact |
| G-13b lookup 500 | PASS | falls back to add form |
| G-14 short digits | PASS | 4-6 digits: text search only, no add prompt |
| G-15 no match text | PASS | "No matching customers on this device." |
| G-16 credit pill | PASS | also when found only via server lookup (G-16b) |
| G-17 change/remove | PASS | |
| G-18 / N-05 permissions | PASS | no-role user 401/403 on both endpoints, no token 401, empty name / 5 digits / 300-char name = 400 |
| N-07 hostile name | PASS | stored as text, no script ran |
| H-01 quick cash exact, H-15 posting | PASS | stock reduced by exact qty, stockPosted/financePosted true |
| H-02 change | PASS | 1000 vs 590 -> 410, on receipt and `changeAmount` |
| H-03 short / zero / negative / blank | PASS | Complete not offered, due shown |
| H-04 card + reference | PASS | also quick Card |
| H-05 card above balance | PASS | refused |
| H-06 mixed cash+card | PASS | sum equals total |
| H-07 mobile/bank/cheque | PASS | method + reference recorded |
| H-08 on account | PASS | status is `CREDIT_SALE` (TEST-CASES says PAID_CREDIT: wording only), customer balance +590 |
| H-09 on account, walk-in / customer without credit | PASS | button disabled |
| H-10 over limit | PASS | refused online: "Credit limit exceeded. Limit: 2370.00. Balance: 1770.00. This order: 1180.00." |
| H-11 store credit | PASS | return to store credit -> pay 295 by note + 295 cash |
| H-12 invalid / used note | PASS (see issue 2) | used: "This credit note has no balance left." |
| H-13 double tap | PASS | one order |
| H-14 back from payment | PASS | cart intact |
| I-01 receipt content | PASS | header, number, lines, tax, total, tender, change, cashier |
| I-02 pharmacy detail | PASS with gap | receipt shows product name only, no generic/strength line (see issue 4) |
| I-03 print | PASS | `window.print` called; nav bar hidden in print media |
| I-04 email | SKIPPED (feature absent) | Email button is permanently disabled "Coming soon" |
| I-05 New sale | PASS | |
| I-06 sync indicator | PASS | "Waiting to sync" + offline number, then "Synced" + server number, posted true |
| I-07 time zone | PASS | receipt time within 6 min of Asia/Karachi wall clock |

## App issues found (none blocks the happy path; no source edited)

1. **P2 - PIN sign-in timing out gives a silent offline session.** `pos-api.service.ts:64` `pinSignIn` has `timeoutMs: 12000`; on a slow API (15-25 s here) `pos-auth.service.ts:~100` falls through to `verifyOffline` and calls `setCashier(null)`. The cashier is "signed in" and the pill says Online, but every `auth:'cashier'` call (credit-note lookup, returns) then fails with "Your session has expired. Sign in with your PIN again." and the return is silently queued as an offline return with an offline credit note number (`CN-...-OFF-...`). Also when offline verification fails the till says "Wrong PIN" although the PIN was right (cached staff PIN list empty after an incomplete first sync), counting towards the 5-attempt lockout. Suggest: show a visible "offline session" banner while online and retry the online sign-in in the background; raise the PIN timeout (e.g. 30 s) or do not count timeout fallbacks as wrong PINs.
2. **P3 - misleading message for an unknown credit note** when the session has no cashier token (see 1): says "session expired" instead of "not found". With a valid token the message is "Credit note X was not found."
3. **P3 - first device sync can leave the till half-configured.** After a slow first sync ("Downloading Stock..." > 60 s) the till opens with banner "last refreshed never" and only Cash + Store credit (no Card/Mobile/On account) until a Full sync is run in Settings. The banner is visible, but a cashier could take cash-only for a card customer. Suggest: block selling (or at least list "Payment methods not loaded") until the first sync has finished.
4. **P3 - pharmacy receipt has no medicine detail** (generic name/strength/form, batch, expiry) - I-02 "as configured".
5. **P3 - email receipt not implemented** (I-04).
6. Minor: TEST-CASES wording H-08 "PAID_CREDIT"; the system status is `CREDIT_SALE`.

## Shared-file notes for the lead (`till.ts`, not edited)

- `prepareDevice` matches the terminal button with `/\bT3\b/`, but its accessible name is `Till 3T3 · E2E Pharmacy Use`, so there is no word boundary before `T3` and the picker click always times out (T1 included). I use my own fixture `tests/pay-customer/mytill.ts` (regex `T3\b`). Fix in `till.ts`: `new RegExp(`${TERMINAL}\\b`)`.
- `fresh()` cannot start from the receipt/payment page; my `freshTill` leaves those first.
- Playwright's shared `test-results` dir is wiped by concurrent runs (ENOENT noise): run with `--output=test-results-py`.
- The shared JSON reporter (`results.json`) is overwritten by every agent; use `--reporter=list`.

## Performance / environment

- API very slow under 7 agents: device sign-in + terminal bind up to 3 min, PIN sign-in 15-25 s (> the 12 s till timeout, issue 1), first terminal sync > 60 s, `api.ts` fetch header timeouts (my helpers retry 4 times), sale push + posting normally < 30 s but occasionally > 60 s (the test polls up to 2 min for `stockPosted/financePosted`; they always became true).
- One full pass of the 4 files takes about 40-60 minutes in this environment, almost all waiting on the API.
