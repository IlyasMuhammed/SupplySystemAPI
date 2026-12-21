# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: loose-units\dbg.spec.ts >> till >> LU-03 the tile offers one strip at 5.00 and the cart line says strips
- Location: tests\loose-units\dbg.spec.ts:50:5

# Error details

```
Error: expect(locator).toContainText(expected) failed

Locator: getByTestId('pos-loose-PRD-2026-00001-1')
Expected substring: "strip"
Timeout: 60000ms
Error: element(s) not found

Call log:
  - Expect "toContainText" getByTestId('pos-loose-PRD-2026-00001-1') with timeout 60000ms
  - waiting for getByTestId('pos-loose-PRD-2026-00001-1')

```

```yaml
- banner:
  - text:  E2E Pharmacy Till 7 Shift open  Online  E2E Admin
  - navigation:
    - link "Sell":
      - /url: /pos/sell
      - text:  Sell
    - link "Shift":
      - /url: /pos/shift
      - text:  Shift
    - link "History":
      - /url: /pos/history
      - text:  History
    - link "Settings":
      - /url: /pos/settings
      - text: 
    - button "Lock":  Lock
- main:
  - region "Products":
    - textbox "Search products":
      - /placeholder: Search name, SKU or scan a barcode  (F2)
      - text: Panadol 500 mg Tablet
    - button "Clear search": 
    - tablist:
      - tab " Favourites"
      - tab "All"
      - tab "Finished Goods"
      - tab "Medicine"
    - button "Panadol 500 mg Tablet 50.00 Paracetamol 500 mg · Tablet Exp 16 Jan 2027 66.7 in stock"
  - complementary "Cart":
    - button " Walk-in customer"
    - text:  Tap a product or scan a barcode. Subtotal 0.00 Tax 18% 0.00 Total PKR 0.00
    - button " Discount" [disabled]
    - button " Note"
    - button " Return"
    - button " Cash exact" [disabled]
    - button " Card" [disabled]
    - button "PAY PKR 0.00" [disabled]
```

# Test source

```ts
  1  | // Loose-unit sales (a strip / tablet out of a pack). Run on terminal T7:  E2E_TERMINAL=T7 npx playwright test tests/loose-units
  2  | // Needs the API restarted with the Pharmacy_LooseUnits migration. Product D1 (Panadol, pack price 50.00) is set to 10 strips a pack.
  3  | import { call, login } from '../api';
  4  | import { ADMIN, expect, fresh, search, seed, test } from '../till';
  5  | 
  6  | const s = seed();
  7  | const D1 = s.products.D1;
  8  | const D2 = s.products.D2;
  9  | let token = '';
  10 | 
  11 | async function setLoose(productUuid: string, units: number | null, label = 'strip', price: number | null = null) {
  12 |     const r = await call('PUT', `pos/products/${productUuid}/settings`, {
  13 |         isWeighable: false, isFavorite: false, sortOrder: 0, isPosActive: true,
  14 |         looseUnitsPerPack: units, looseUnitLabel: units ? label : null, loosePrice: price
  15 |     }, token);
  16 |     expect(r.status).toBe(200);
  17 | }
  18 | async function packsOnShelf(productUuid: string): Promise<number> {
  19 |     const r = await call('GET', `pharmacy/batches?productUuid=${productUuid}&warehouseUuid=${s.warehouse.uuid}`, undefined, token);
  20 |     return (r.body.result?.batches ?? []).reduce((a: number, b: any) => a + b.quantity, 0);
  21 | }
  22 | async function tillSale(units: number | null, qty: number, unitPrice: number) {
  23 |     const pin = await call('POST', 'pos/auth/pin', { terminalUuid: s.terminals.T7, pin: s.users.admin.pin }, token);
  24 |     const tok = pin.body.result.accessToken;
  25 |     const shift = (await call('GET', `pos/terminals/${s.terminals.T7}/shifts/current`, undefined, tok)).body.result;
  26 |     const subtotal = qty * unitPrice;
  27 |     const total = Math.round(subtotal * 1.18 * 100) / 100;
  28 |     const localId = `LU-${Date.now()}-${Math.random().toString(16).slice(2, 6)}`;
  29 |     return call('POST', 'pos/orders/sync', {
  30 |         localId, terminalUuid: s.terminals.T7, shiftUuid: shift.uuid, isOffline: false, createdAtLocal: new Date().toISOString(),
  31 |         lines: [{ localLineId: `${localId}-1`, variantUuid: D1.variantUuid, quantity: qty, ...(units ? { unitsPerPack: units } : {}), unitPrice, discountType: 'NONE', discountValue: 0 }],
  32 |         orderDiscountType: 'NONE', orderDiscountValue: 0,
  33 |         payments: [{ localId: `${localId}-p`, method: 'CASH', amount: total, changeGiven: 0 }], offlineCredit: false,
  34 |         clientTotals: { subtotal, discountAmount: 0, taxTotal: Math.round(subtotal * 0.18 * 100) / 100, grandTotal: total }
  35 |     }, tok);
  36 | }
  37 | 
  38 | test.beforeAll(async () => {
  39 |     token = await login(ADMIN.email, ADMIN.password);
  40 |     await setLoose(D1.productUuid, 10, 'strip');
  41 | });
  42 | test.afterAll(async () => {
  43 |     await setLoose(D1.productUuid, null);
  44 | });
  45 | 
  46 | test.beforeEach(async ({ page }) => fresh(page)); // opens the shift on the terminal
  47 | 
  48 | 
  49 | test.describe('till', () => {
  50 |     test('LU-03 the tile offers one strip at 5.00 and the cart line says strips', async ({ page }) => {
  51 |         // a till that has not synced the setting yet cannot show the button
  52 |         await page.getByRole('link', { name: 'Settings' }).click();
  53 |         await page.getByTestId('settings-full-sync').click();
  54 |         await page.waitForTimeout(1500);
  55 |         await expect(page.getByTestId('settings-full-sync')).toBeEnabled({ timeout: 120_000 });
  56 |         await page.getByRole('link', { name: 'Sell' }).click();
  57 |         await search(page, D1.name);
  58 |         const dump = await page.evaluate(async (sku) => { const dbs = await indexedDB.databases(); const out: any[] = []; for (const d of dbs) { if (!d.name) continue; const db: IDBDatabase = await new Promise((res) => { const r = indexedDB.open(d.name!); r.onsuccess = () => res(r.result); }); if (!db.objectStoreNames.contains('catalog')) { out.push([d.name, 'nocat']); continue; } const all: any[] = await new Promise((res) => { const r = db.transaction('catalog').objectStore('catalog').getAll(); r.onsuccess = () => res(r.result); }); out.push([d.name, all.length, JSON.stringify(all.find((x) => x.sku === sku))]); } return out; }, D1.sku); console.log('DUMP', JSON.stringify(dump));
  59 |         const loose = page.getByTestId(`pos-loose-${D1.sku}`);
> 60 |         await expect(loose).toContainText('strip');
     |                             ^ Error: expect(locator).toContainText(expected) failed
  61 |         await expect(loose).toContainText('5.00');
  62 |         await loose.click();
  63 |         await loose.click();
  64 |         const line = page.getByTestId(`pos-line-${D1.sku}`);
  65 |         await expect(line).toContainText('strips');
  66 |         await expect(line).toContainText('5.00');
  67 |         await expect(line.getByRole('button', { name: 'Quantity' })).toHaveText('2');
  68 |         // a whole pack is its own line, at the pack price
  69 |         await page.getByTestId(`pos-tile-${D1.sku}`).click({ position: { x: 20, y: 20 } });
  70 |         await expect(page.getByTestId(`pos-line-${D1.sku}`)).toHaveCount(2);
  71 |     });
  72 | });
  73 | 
```