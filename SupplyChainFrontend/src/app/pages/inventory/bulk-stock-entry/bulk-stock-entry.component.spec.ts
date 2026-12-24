import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { BulkGridRow, BulkLine } from '../../../services/bulk-stock-entry.service';
import { InventoryService } from '../../../services/inventory.service';
import { AuthService } from '../../service/auth.service';
import { TenantService } from '../../service/tenant.service';
import { BulkStockEntryComponent } from './bulk-stock-entry.component';
import { of } from 'rxjs';
import { checkLines, emptyLine } from './bulk-stock-entry.logic';

const row: BulkGridRow = {
  variantUuid: 'v1', productUuid: 'p1', sku: 'PAN500', name: 'Panadol 500mg', isMedicine: true, batchRequired: true,
  expiryRequired: true, onHand: 0, purchasePrice: 10, sellingPrice: 15, mrp: 20
};
const stored = (batchNumber: string, quantity: number): BulkLine =>
  ({ variantUuid: 'v1', quantity, batchNumber, expiryDate: '2099-01-31T00:00:00', unitCost: 10 });

describe('Stock & price entry: several batches of one product', () => {
  let fixture: ComponentFixture<BulkStockEntryComponent>;
  let http: HttpTestingController;
  const ok = (result: unknown) => ({ isSuccess: true, result });
  const el = (id: string) => fixture.nativeElement.querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const type = (id: string, value: string) => {
    const input = el(id) as HTMLInputElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  };

  async function open(lines: BulkLine[] = [], issues: unknown[] = [], o: { rows?: BulkGridRow[]; mine?: boolean; pharmacy?: boolean } = {}) {
    await TestBed.configureTestingModule({
      imports: [BulkStockEntryComponent],
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideNoopAnimations(), provideRouter([]),
        { provide: InventoryService, useValue: { getWarehouses: () => of(ok([{ uuid: 'w1', name: 'Main', code: 'WH1' }])) } },
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: TenantService, useValue: { hasFeature: () => o.pharmacy ?? true, tenant: () => null } }
      ]
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(BulkStockEntryComponent);
    fixture.detectChanges();
    http.expectOne(r => r.url.endsWith('/filters')).flush(ok({}));
    http.expectOne(r => r.url.endsWith('/bulk-stock-entries')).flush(ok(lines.length ? [{ uuid: 'd1', isMine: o.mine ?? true }] : []));
    if (lines.length && (o.mine ?? true))
      http.expectOne(r => r.url.endsWith('/d1')).flush(ok({ uuid: 'd1', warehouseUuid: 'w1', lines, issues, version: 4 }));
    http.expectOne(r => r.url.endsWith('/grid')).flush(ok({ items: o.rows ?? [row], total: 1 }));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it('reopens a draft with both batches and saves both again', async () => {
    await open([stored('A1', 20), stored('B2', 30)]);
    expect((el('bs-batch-PAN500') as HTMLInputElement).value).toBe('A1');
    expect((el('bs-batch-PAN500-1') as HTMLInputElement).value).toBe('B2');
    fixture.componentInstance.saveDraft();
    const put = http.expectOne(r => r.method === 'PUT');
    expect(put.request.body.lines.map((l: BulkLine) => [l.batchNumber, l.quantity])).toEqual([['A1', 20], ['B2', 30]]);
  });

  it('adds a second batch by hand, sends both, and can remove one', async () => {
    await open();
    type('bs-qty-PAN500', '5'); type('bs-batch-PAN500', 'A1'); type('bs-exp-PAN500', '2099-01-31'); type('bs-cost-PAN500', '10');
    el('bs-add-batch-PAN500')!.click(); fixture.detectChanges();
    await fixture.whenStable();   // ngModel writes a new row's empty values a tick later
    type('bs-qty-PAN500-1', '7'); type('bs-batch-PAN500-1', 'B2'); type('bs-exp-PAN500-1', '2099-02-28'); type('bs-cost-PAN500-1', '11');
    expect(fixture.componentInstance.problems).toEqual([]);
    expect(fixture.componentInstance.changed).toBe(2);
    fixture.componentInstance.saveDraft();
    expect(http.expectOne(r => r.method === 'POST').request.body.lines.map((l: BulkLine) => l.batchNumber)).toEqual(['A1', 'B2']);
    el('bs-del-batch-PAN500')!.click(); fixture.detectChanges();
    await fixture.whenStable(); fixture.detectChanges();
    expect(fixture.componentInstance.changed).toBe(1);
    expect((el('bs-batch-PAN500') as HTMLInputElement).value).toBe('B2');
  });

  it('shows a server problem on the batch it is about', async () => {
    await open([stored('A1', 20), stored('B2', 30)], [{ row: 2, field: 'expiryDate', code: 'EXPIRY_MISMATCH', message: 'Check the date' }]);
    expect(el('bs-row-PAN500')!.textContent).not.toContain('Check the date');
    expect(el('bs-batch-row-PAN500-1')!.textContent).toContain('Check the date');
  });

  it('does not open another user\'s draft by itself, but lists it', async () => {
    await open([stored('A1', 20)], [], { mine: false });
    expect(fixture.componentInstance.changed).toBe(0);
    expect(fixture.componentInstance.drafts.map(d => d.value)).toEqual(['d1']);
    fixture.componentInstance.chooseDraft('d1');
    http.expectOne(r => r.url.endsWith('/d1')).flush(ok({ uuid: 'd1', warehouseUuid: 'w1', lines: [stored('A1', 20)], issues: [], version: 4 }));
    expect(fixture.componentInstance.changed).toBe(1);
  });

  it('sends the version it opened, so a save over someone else\'s change can be refused', async () => {
    await open([stored('A1', 20)]);
    fixture.componentInstance.saveDraft();
    expect(http.expectOne(r => r.method === 'PUT').request.body.version).toBe(4);
  });

  it('lists a problem on a product that is not on the page, and brings it up', async () => {
    const line = { ...stored('A1', 20), sku: 'PAN500', productName: 'Panadol 500mg', isMedicine: true };
    await open([line], [{ row: 1, field: 'expiryDate', code: 'EXPIRY_MISMATCH', message: 'Check the date' }], { rows: [] });
    expect(el('bs-problem-list')!.textContent).toContain('Panadol 500mg');
    el('bs-show-PAN500')!.click();
    expect(http.expectOne(r => r.url.endsWith('/grid')).request.params.get('search')).toBe('PAN500');
  });

  it('gives a batch-tracked product its batch box without the Pharmacy module', async () => {
    await open([], [], { pharmacy: false, rows: [{ ...row, isMedicine: false, expiryRequired: false }] });
    expect((el('bs-batch-PAN500') as HTMLInputElement).disabled).toBeFalse();
  });

  it('uses the reader\'s own calendar day', async () => {
    await open();
    const d = new Date(), p = (n: number) => String(n).padStart(2, '0');
    expect(fixture.componentInstance.day).toBe(`${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`);
  });

  it('shows what the stock will be, and marks stock at its reorder level', async () => {
    await open([], [], { rows: [{ ...row, onHand: 42, reorderLevel: 20 }] });
    expect(fixture.nativeElement.querySelector('.bs-onhand.zero')).toBeNull();
    expect(fixture.nativeElement.querySelector('.bs-after')).toBeNull();
    type('bs-qty-PAN500', '20');
    expect(fixture.nativeElement.querySelector('.bs-after').textContent).toContain('will be 62');
    const c = fixture.componentInstance;
    expect([20, 21, 6].map(onHand => c.isLow({ ...row, onHand, reorderLevel: 20 }))).toEqual([true, false, true]);
    expect([0, 1].map(onHand => c.isLow({ ...row, onHand, reorderLevel: null }))).toEqual([true, false]);
  });

  it('keeps every filter: brand, salt and form open with More filters, and F2 goes to the search', async () => {
    await open();
    const labels = () => [...fixture.nativeElement.querySelectorAll('.bs-filters label')].map((l: any) => l.textContent.replace('*', '').trim());
    expect(labels()).toEqual(['Add stock into', 'Search', 'Supplier', 'Category', 'No stock only']);
    el('bs-more')!.click(); fixture.detectChanges();
    expect(labels()).toEqual(['Add stock into', 'Search', 'Supplier', 'Category', 'No stock only', 'Brand', 'Salt', 'Form']);
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'F2', bubbles: true, cancelable: true }));
    expect(document.activeElement).toBe(el('bs-search'));
  });

  it('refuses the same batch twice and two prices for one product', () => {
    const l = (batchNumber: string, sellingPrice: number | null) =>
      ({ ...emptyLine(), quantity: 1, batchNumber, expiryDate: '2099-01-31', unitCost: 1, sellingPrice });
    expect(checkLines(row, [l('a1', 15), l('A1 ', null)], '2026-12-22').map(e => e.length)).toEqual([0, 1]);
    expect(checkLines(row, [l('A1', 15), l('B2', 16)], '2026-12-22').map(e => e.length)).toEqual([0, 1]);
    expect(checkLines(row, [l('A1', 15), l('B2', null)], '2026-12-22').map(e => e.length)).toEqual([0, 0]);
  });
});
