import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, Router, provideRouter } from '@angular/router';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { of } from 'rxjs';
import { PoCreateComponent } from './po-create.component';
import { CreatePoRequest, DemandService, OrderItem } from '../../../../services/demand.service';
import { SupplierService } from '../../../../services/supplier.service';
import { InventoryService } from '../../../../services/inventory.service';
import { RateCardService } from '../../../../services/rate-card.service';
import { AttachmentService } from '../../../../services/attachment.service';
import { AttachmentPolicyService } from '../../../../services/attachment-policy.service';
import { AuthService } from '../../../service/auth.service';
import { TenantService } from '../../../service/tenant.service';
import { PurchasePricingService } from '../../../../services/purchase-pricing.service';
import { TEST_PKR, provideTestOrgCurrencies } from '../../../../shared/doc-currency/doc-currency.testing';

const ok = (result: unknown) => of({ success: true, message: '', result } as any);
const item = (id: string, over: Partial<OrderItem> = {}): OrderItem => ({
  variantUuid: id, productUuid: 'p' + id, name: 'Medicine ' + id, sku: 'S' + id, unit: 'PKT', specification: 'Salt 500 mg', onHand: 2, reorderPoint: 10, reorderQty: 20, lastPrice: 100, ...over
});

/** One row per item: search or scan, what is filled in, the place to receive, and what is sent. */
describe('PoCreateComponent, one row per item', () => {
  let fixture: ComponentFixture<PoCreateComponent>;
  let page: PoCreateComponent;
  let demand: jasmine.SpyObj<DemandService>;
  let router: Router;

  async function setup(low: OrderItem[] = [], queryParams: Record<string, string> = {}) {
    demand = jasmine.createSpyObj<DemandService>('DemandService', ['createPo', 'findOrderItems', 'lowStockOf', 'getPrs', 'getPrById', 'getQuotations', 'getQuotationById', 'getQuotationComparison']);
    demand.createPo.and.returnValue(ok('po-new'));
    demand.getPrs.and.returnValue(ok({ data: [] }));
    demand.getQuotations.and.returnValue(ok({ data: [] }));
    demand.lowStockOf.and.returnValue(ok(low));
    demand.findOrderItems.and.callFake((by) => ok(by.barcode === '8964' || by.barcode === 'P1' ? [item('1')] : by.ids ? by.ids.map((i) => item(i)) : []));
    TestBed.configureTestingModule({
      imports: [PoCreateComponent],
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]), provideNoopAnimations(), provideTestOrgCurrencies([TEST_PKR]),
        { provide: DemandService, useValue: demand },
        { provide: SupplierService, useValue: { getSuppliers: () => ok({ data: [{ id: 7, uuid: 's-1', supplierName: 'Acme' }] }), getSupplierById: () => ok({}), getScoreSummary: () => of({ success: false }) } },
        { provide: InventoryService, useValue: { getProducts: () => ok({ data: [{ uuid: 'p1', sku: 'P1' }] }), getWarehouses: () => ok([{ uuid: 'w1', code: 'WH-01', name: 'Main', isActive: true }, { uuid: 'w2', code: 'WH-02', name: 'Back', isActive: true }]) } },
        { provide: RateCardService, useValue: { getActiveRate: () => of({ success: false }) } },
        { provide: AttachmentService, useValue: { getAttachments: () => ok([]) } }, { provide: AttachmentPolicyService, useValue: { ruleFor: () => of(null) } },
        { provide: PurchasePricingService, useValue: { resolvePrice: () => of(null) } },
        { provide: AuthService, useValue: { hasRole: () => false, hasPermission: () => true, getUserData: () => null } },
        { provide: TenantService, useValue: { tenant: signal({ id: 'org-1', enabledFeatureCodes: ['MODULE_PHARMACY'] }), hasFeature: () => true } },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParams } } }
      ]
    });
    fixture = TestBed.createComponent(PoCreateComponent);
    page = fixture.componentInstance;
    router = TestBed.inject(Router);
    spyOn(router, 'navigate').and.resolveTo(true);
    await settle();
  }
  const settle = async () => { fixture.detectChanges(); await new Promise((r) => setTimeout(r)); fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges(); };
  const rows = () => [...fixture.nativeElement.querySelectorAll('[data-testid="po-line"]')] as HTMLElement[];
  const click = (id: string) => ((fixture.nativeElement.querySelector(`[data-testid="${id}"] button`) ?? fixture.nativeElement.querySelector(`[data-testid="${id}"]`)) as HTMLElement).click();
  const supplier = async () => { page.form.patchValue({ supplierId: 's-1' }); page.onSupplierChange({ value: 's-1' }); await settle(); };
  const sent = () => demand.createPo.calls.mostRecent().args[0] as CreatePoRequest;

  it('starts empty, and a scan fills a row with what is known and puts the cursor on the quantity', async () => {
    await setup();
    expect(rows().length).toBe(0);
    page.scanned('8964');
    await settle();
    const text = rows()[0].textContent!;
    expect(text).toContain('Medicine 1');
    expect(text).toContain('Reorder at 10');
    expect(page.lines.at(0).value).toEqual(jasmine.objectContaining({ itemDescription: 'Medicine 1', specification: 'Salt 500 mg', unitOfMeasure: 'PKT', unitPrice: 100, requiresInspection: false }));
    expect(rows()[0].querySelector('[data-cell="0:quantity"] input')).toBe(document.activeElement as HTMLElement);
    page.scanned('8964');
    await settle();
    expect(rows().length).toBe(1);
  });

  it('offers what this supplier delivers and runs low, with the usual quantity', async () => {
    await setup([item('1'), item('2', { reorderQty: null, onHand: 4 })]);
    await supplier();
    expect(demand.lowStockOf).toHaveBeenCalledWith('s-1', 7);
    click('low-add');
    await settle();
    expect(page.lines.value.map((l: any) => [l.itemDescription, l.quantity])).toEqual([['Medicine 1', 20], ['Medicine 2', 6]]);
    expect(fixture.nativeElement.querySelector('[data-testid="low-stock"]')).toBeNull();
  });

  it('receives every row where the order says, except a row that says otherwise', async () => {
    await setup();
    await supplier();
    page.addItem(item('1'));
    page.addItem(item('2'));
    await settle();
    expect(page.form.value.deliveryWarehouseId).toBe('w1');
    expect((rows()[0].querySelector('[data-testid="line-into"]') as HTMLSelectElement).selectedOptions[0].textContent).toBe('Main');
    page.lines.at(1).patchValue({ warehouseId: 'w2' });
    page.onLineWarehouseChange(1, { value: 'w2' });
    page.onSubmit();
    expect(sent().deliveryWarehouseName).toBe('Main');
    expect(sent().lines!.map((l) => [l.warehouseId, l.warehouseName])).toEqual([[undefined, undefined], ['w2', 'Back']]);
  });

  it('asks for a supplier and at least one item, and sends no blank row', async () => {
    await setup();
    page.onSubmit();
    await supplier();
    page.onSubmit();
    expect(demand.createPo).not.toHaveBeenCalled();
    page.addText('Cotton roll');
    page.addLine();
    page.onSubmit();
    expect(sent().lines!.length).toBe(1);
    expect(sent().lines![0]).toEqual(jasmine.objectContaining({ itemDescription: 'Cotton roll', variantUuid: undefined }));
  });

  it('keeps the link to the requisition its lines came from', async () => {
    await setup();
    await supplier();
    demand.getPrById.and.returnValue(ok({ lines: [{ uuid: 'pr-line', productUuid: 'p2', productId: '2', itemDescription: 'Medicine 2', quantity: 5, estimatedUnitPrice: 90 }] }));
    page.onPrSelect('pr-1');
    await settle();
    expect(rows()[0].textContent).toContain('Reorder at 10');
    page.onSubmit();
    expect(sent().lines![0].sourcePrLineUuid).toBe('pr-line');
  });

  it('goes with Enter from quantity to price and back to the search, and never sends the order', async () => {
    await setup();
    page.addItem(item('1'));
    await settle();
    const enter = (cell: string) => fixture.nativeElement.querySelector(`[data-cell="${cell}"] input`).dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
    enter('0:quantity');
    await settle();
    expect((document.activeElement as HTMLElement).id).toBe('unitPrice-0');
    enter('0:price');
    expect((document.activeElement as HTMLElement).dataset['testid']).toBe('item-search');
    expect(demand.createPo).not.toHaveBeenCalled();
  });

  it('comes from Low Stock with the item and quantity, and "later" goes back to the list', async () => {
    await setup([], { productId: 'p1', qty: '12' });
    await supplier();
    expect(page.lines.at(0).value).toEqual(jasmine.objectContaining({ variantUuid: '1', quantity: 12 }));
    page.onSubmit(true);
    await new Promise((r) => setTimeout(r, 1250));
    expect(router.navigate).toHaveBeenCalledWith(['/portal/pages/demand/purchase-orders']);
  });
});
