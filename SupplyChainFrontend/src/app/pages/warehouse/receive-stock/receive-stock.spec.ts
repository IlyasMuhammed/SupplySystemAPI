import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { NoopAnimationsModule } from '@angular/platform-browser/animations';
import { of, throwError } from 'rxjs';
import { ReceiveStockComponent } from './receive-stock.component';
import { expiryText, matchesBill, newRow, parseExpiry, piecesPerPack, rowProblems, totals } from './receive-lines';
import { ReceiveItem, ReceiveOrder, ReceiveStockService, SavedReceipt } from '../../../services/receive-stock.service';
import { SupplierService } from '../../../services/supplier.service';
import { InventoryService } from '../../../services/inventory.service';
import { MoneyService } from '../../../services/money.service';
import { AuthService } from '../../service/auth.service';
import { TenantService } from '../../service/tenant.service';
import { AttachmentService } from '../../../services/attachment.service';
import { AttachmentPolicyService } from '../../../services/attachment-policy.service';

const item = (id: string, over: Partial<ReceiveItem> = {}): ReceiveItem => ({
  variantUuid: id, productUuid: 'p' + id, name: 'Medicine ' + id, sku: 'SKU-' + id, barcode: '89600' + id, unit: 'PACK', packSize: "10 x 10's", batchRequired: true, toReview: false,
  lastPrice: 100, salePrice: 130, mrp: 150, ...over
});
const ORDER: ReceiveOrder = {
  uuid: 'po1', poNumber: 'PO-1', status: 'SENT', orderDate: '2026-12-20', total: 5000, qtyWaiting: 50, warehouseUuid: 'w2',
  lines: [
    { poLineUuid: 'l1', description: 'Medicine 1', unit: 'PACK', waiting: 40, price: 100, requiresInspection: false, item: item('1') },
    { poLineUuid: 'l2', description: 'Medicine 2', unit: 'PACK', waiting: 10, price: 100, requiresInspection: false, item: item('2') }
  ]
};
const TODAY = new Date(2026, 11, 25);

const DRAFT: SavedReceipt = {
  uuid: 'g1', finish: false, grnNumber: 'GRN-7', status: 'DRAFT', supplierId: 's1', supplierName: 'Example Distributor', billNumber: 'INV-7', billTotal: 500, poUuid: 'po1', warehouseUuid: 'w1',
      receivedAt: '2026-12-25T08:00:00', vehicleNo: 'LES-7', items: [item('3')],
      lines: [{ poLineUuid: 'l1', variantUuid: '1', description: 'Medicine 1', quantity: 5, free: 0, rejected: 0, price: 90, batchNumber: 'B', expiryDate: '2028-08-31T00:00:00' }, { variantUuid: '3', description: 'x', quantity: 1, free: 1, rejected: 0, price: 50 }]
    };

describe('Receive stock lines', () => {
  it('reads an expiry the way it is printed', () => {
    for (const t of ['8/28', '08/2028', '0828', '082028', '08-2028']) expect(expiryText(parseExpiry(t)!)).toBe('08/2028');
    expect(parseExpiry('08/2028')!.getDate()).toBe(31);
    expect(expiryText(parseExpiry('15/08/2028')!)).toBe('15/08/2028');
    for (const t of ['13/2028', '8', 'abc', '31/02/2028']) expect(parseExpiry(t)).toBeNull();
  });

  it('counts the pieces only where the pack size is a count', () => {
    expect([piecesPerPack("10 x 10's"), piecesPerPack('20 tablets'), piecesPerPack("14's"), piecesPerPack('60 ml'), piecesPerPack(null)]).toEqual([100, 20, 14, null, null]);
  });

  it('adds up with free and rejected goods apart, and lets a rounded rupee pass', () => {
    const t = totals([newRow({ quantity: 40, free: 4, rejected: 2, price: 620 }), newRow({ quantity: 3, price: 33.335 })]);
    expect(t).toEqual({ quantity: 43, free: 4, accepted: 41, rejected: 2, amount: 24900.01 });
    expect([matchesBill(100.4, 100), matchesBill(101, 100), matchesBill(0, null)]).toEqual([true, false, false]);
  });

  it('says what is wrong with each box', () => {
    const bad = newRow({ item: item('1'), quantity: 10, rejected: 1, expiry: '11/2026', salePrice: 151, price: null });
    expect(Object.keys(rowProblems(bad, [bad], TODAY)).sort()).toEqual(['batch', 'expiry', 'price', 'reason', 'salePrice']);
    const a = newRow({ poLineUuid: 'l', waiting: 10, item: item('1'), batch: 'A', expiry: '01/2028', quantity: 6, price: 1 });
    const b = newRow({ ...a, quantity: 5 });
    expect(rowProblems(a, [a, b], TODAY).quantity).toEqual({ key: 'receive.overOrder', n: 10 });
    expect(rowProblems(newRow({ item: item('1'), waiting: 5 }), [], TODAY)).toEqual({});
    expect(rowProblems(newRow({ item: item('1') }), [], TODAY)).toEqual({ quantity: { key: 'receive.needQuantity' } });
  });
});

describe('ReceiveStockComponent', () => {
  let fixture: ComponentFixture<ReceiveStockComponent>;
  let page: ReceiveStockComponent;
  let api: jasmine.SpyObj<ReceiveStockService>;
  let router: jasmine.SpyObj<Router>;

  async function setup(o: { orders?: ReceiveOrder[]; audit?: boolean; permissions?: string[]; pharmacy?: boolean; draft?: string } = {}) {
    api = jasmine.createSpyObj('ReceiveStockService', ['auditOn', 'setAudit', 'orders', 'search', 'byBarcode', 'linkBarcode', 'saved', 'save']);
    api.auditOn.and.returnValue(of(!!o.audit));
    api.orders.and.returnValue(of(o.orders ?? []));
    api.byBarcode.and.callFake((c: string) => of(c === '896003' ? [item('3')] : []));
    api.save.and.callFake((r) => of({ uuid: r.uuid, grnNumber: 'GRN-1', status: r.finish ? 'APPROVED' : 'DRAFT' }));
    api.saved.and.returnValue(of(DRAFT));
    router = jasmine.createSpyObj('Router', ['navigate']);
    const permissions = o.permissions ?? ['STOCK_MANAGE'];
    TestBed.configureTestingModule({
      imports: [ReceiveStockComponent, NoopAnimationsModule],
      providers: [
        { provide: ReceiveStockService, useValue: api }, { provide: Router, useValue: router },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(o.draft ? { draft: o.draft } : {}) } } },
        { provide: SupplierService, useValue: { getSuppliers: () => of({ result: { data: [{ uuid: 's1', supplierName: 'Example Distributor' }] } }) } },
        { provide: InventoryService, useValue: {
          getWarehouses: () => of({ result: [{ uuid: 'w1', name: 'Main shop', code: 'WH-01', isActive: true }, { uuid: 'w2', name: 'Store', code: 'WH-02', isActive: true }] }),
          getCategories: () => of({ result: [] }), createProduct: jasmine.createSpy('createProduct').and.returnValue(of({ result: { id: 1, sku: 'NEW-1' } }))
        } },
        { provide: MoneyService, useValue: { ensureLoaded: () => {}, currencies: signal([{ code: 'PKR', baseFor: ['PURCHASE'] }]) } },
        { provide: AuthService, useValue: { hasPermission: (c: string) => permissions.includes(c), hasAnyPermission: () => false } },
        { provide: TenantService, useValue: { tenant: signal({ enabledFeatureCodes: o.pharmacy === false ? [] : ['MODULE_PHARMACY'] }), hasFeature: () => o.pharmacy !== false } },
        { provide: AttachmentService, useValue: { getAttachments: () => of({ result: [] }) } }, { provide: AttachmentPolicyService, useValue: { ruleFor: () => of(null) } }
      ]
    });
    fixture = TestBed.createComponent(ReceiveStockComponent);
    page = fixture.componentInstance;
    fixture.detectChanges();
    await settle();
  }
  const settle = async () => { fixture.detectChanges(); await new Promise((r) => setTimeout(r)); fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges(); };
  const el = () => fixture.nativeElement as HTMLElement;
  const q = <T extends HTMLElement = HTMLElement>(id: string) => el().querySelector<T>(`[data-testid="${id}"]`);
  const text = (id: string) => q(id)?.textContent!.replace(/\s+/g, ' ').trim() ?? '';
  const pick = async () => { page.supplier = { uuid: 's1', name: 'Example Distributor' }; page.supplierChanged(page.supplier); await settle(); };
  const box = (n: number, f: string) => el().querySelector<HTMLInputElement>(`[data-f="${page.rows[n].id}-${f}"]`)!;

  it('offers every open order of the supplier, fills its lines, and starts at the first batch', async () => {
    await setup({ orders: [ORDER, { ...ORDER, uuid: 'po2', poNumber: 'PO-2' }] });
    await pick();
    expect(text('ask')).toContain('PO-1');
    expect(text('ask')).toContain('PO-2');
    q('use-PO-1')!.querySelector('button')!.click();
    await settle();
    expect(q('ask')).toBeNull();
    expect(text('order-strip')).toContain('50 packs waiting');
    expect(page.rows.map((r) => [r.name, r.quantity, r.price])).toEqual([['Medicine 1', 40, 100], ['Medicine 2', 10, 100]]);
    expect(page.warehouseUuid).toBe('w2');
    expect(document.activeElement).toBe(box(0, 'batch'));
  });

  it('must be told whether the goods are for an order before receiving', async () => {
    await setup({ orders: [ORDER] });
    await pick();
    expect(page.missing().map((m) => m.text)).toContain('Say whether these goods came for an order');
    q('no-order')!.querySelector('button')!.click();
    await settle();
    expect(page.missing().map((m) => m.text)).not.toContain('Say whether these goods came for an order');
  });

  it('goes box by box, then to the next medicine, then to the delivery details', async () => {
    await setup({ orders: [ORDER] });
    await pick();
    page.choose('po1');
    await settle();
    // What Tab stops at, in order: everything focusable from the first batch on.
    const stops = [...el().querySelectorAll<HTMLElement>('input, select, button')].filter((e) => e.tabIndex >= 0 && !(e as HTMLInputElement).disabled);
    const from = stops.indexOf(box(0, 'batch'));
    const names = stops.slice(from, from + 15).map((e) => e.dataset['f']?.replace(/^\d+-/, '') ?? e.dataset['testid']);
    const row = ['batch', 'expiry', 'quantity', 'free', 'rejected', 'price', 'salePrice'];
    expect(names).toEqual([...row, ...row, 'into']);
    box(0, 'salePrice').focus();
    box(0, 'salePrice').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    expect(document.activeElement).toBe(box(1, 'batch'));
  });

  it('jumps to a scanned item on the bill, adds one that is not, and asks about an unknown barcode', async () => {
    await setup();
    await pick();
    page.scanned('896003');
    await settle();
    page.scanned('896003');
    await settle();
    expect(page.rows.length).toBe(1);
    page.scanned('8964000999');
    await settle();
    expect(text('quick-item')).toContain('This barcode is not in your medicines');
    q<HTMLInputElement>('quick-name')!.value = 'Newmed'; q('quick-name')!.dispatchEvent(new Event('input'));
    q('quick-add')!.querySelector('button')!.click();
    await settle();
    expect(text('quick-error')).toBe('Enter how many are in a pack');
    q<HTMLInputElement>('quick-pack')!.value = '20'; q('quick-pack')!.dispatchEvent(new Event('input'));
    api.byBarcode.and.returnValue(of([item('9', { toReview: true, lastPrice: null, salePrice: null })]));
    q('quick-add')!.querySelector('button')!.click();
    await settle();
    const sent = (TestBed.inject(InventoryService).createProduct as jasmine.Spy).calls.mostRecent().args[0];
    expect(sent).toEqual(jasmine.objectContaining({ name: 'Newmed', needsReview: true, isBatchTracked: true, medicine: { packSize: "20's" } }));
    expect(sent.variants[0].barcode).toBe('8964000999');
    expect(page.rows.length).toBe(2);
    expect(el().textContent).toContain('New, to review');
  });

  it('lists what matches a typed name, and Enter takes the highlighted one', async () => {
    await setup();
    api.search.and.returnValue(of([item('5'), item('6')]));
    const input = q<HTMLInputElement>('item-search')!;
    const type = async () => { input.focus(); input.value = 'med'; input.dispatchEvent(new Event('input')); await new Promise((r) => setTimeout(r, 250)); fixture.detectChanges(); };
    const press = (key: string) => input.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true }));
    await type();
    expect(el().querySelectorAll('[role=option]').length).toBe(2);
    press('Enter');
    await type();
    press('ArrowDown');
    press('Enter');
    await settle();
    expect(page.rows.map((r) => r.name)).toEqual(['Medicine 5', 'Medicine 6']);
    expect(api.byBarcode).not.toHaveBeenCalled();
  });

  it('does not offer a new item to someone who may not create one', async () => {
    await setup({ permissions: [] });
    page.scanned('8964000999');
    await settle();
    expect(q('quick-add')).toBeNull();
    expect(text('quick-item')).toContain('You cannot add new medicines');
  });

  it('receives everything that was typed', async () => {
    await setup();
    await pick();
    page.add(item('1'));
    await settle();
    Object.assign(page.rows[0], { batch: ' P4471 ', expiry: '08/2028', quantity: 40, free: 4, rejected: 1, reason: 'Damaged', price: 120, salePrice: 140 });
    Object.assign(page, { billNumber: 'INV-1', billTotal: 4800, deliveryNoteNo: 'DN-1', vehicleNo: 'LES-1', driverName: 'Aslam', notes: 'wet' });
    await settle();
    expect(text('sum-quantity')).toBe('40 + 4 free');
    expect(text('match')).toBe('Matches the supplier bill');
    expect(el().textContent).toContain('Last time 100');
    page.save(true);
    expect(api.save.calls.mostRecent().args[0]).toEqual(jasmine.objectContaining({
      finish: true, supplierId: 's1', billNumber: 'INV-1', billTotal: 4800, poUuid: null, warehouseUuid: 'w1', deliveryNoteNo: 'DN-1', vehicleNo: 'LES-1', driverName: 'Aslam', notes: 'wet',
      lines: [jasmine.objectContaining({ variantUuid: '1', batchNumber: 'P4471', expiryDate: '2028-08-31', quantity: 40, free: 4, rejected: 1, rejectionReason: 'Damaged', price: 120, salePrice: 140 })]
    }));
  });

  it('sends nothing while something is missing, and marks it', async () => {
    await setup();
    await pick();
    page.add(item('1'));
    page.rows[0].quantity = 5;
    page.save(true);
    await settle();
    expect(api.save).not.toHaveBeenCalled();
    expect(el().textContent).toContain('Batch needed');
    page.save(false);
    expect(api.save).toHaveBeenCalledTimes(1);
  });

  it('keeps what was typed when saving fails', async () => {
    await setup();
    await pick();
    page.add(item('1'));
    api.save.and.returnValue(throwError(() => ({ status: 0 })));
    page.save(false);
    await settle();
    expect(page.rows.length).toBe(1);
    expect(page.saving()).toBeNull();
  });

  it('opens a receipt saved for later as it was left', async () => {
    await setup({ orders: [ORDER], draft: 'g1' });
    expect(page.uuid).toBe('g1');
    expect(page.vehicleNo).toBe('LES-7');
    expect(page.rows.map((r) => [r.poLineUuid, r.waiting, r.batch, r.expiry, r.quantity, r.price, r.salePrice])).toEqual([['l1', 40, 'B', '08/2028', 5, 90, 130], [null, null, '', '', 1, 50, 130]]);
  });

  it('says the stock waits when an audit is on, and uses plain words for another business', async () => {
    await setup({ audit: true, pharmacy: false });
    expect(text('finish')).toBe('Receive and send for audit');
    expect(el().textContent).toContain('Stock is added after the audit is approved');
    expect(el().querySelector('.find')!.textContent).toContain('Add an item');
    expect(el().querySelector('thead')!.textContent).toContain('Purchase price');
  });
});
