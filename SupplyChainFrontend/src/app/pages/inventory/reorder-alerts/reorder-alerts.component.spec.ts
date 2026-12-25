import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { of } from 'rxjs';
import { AttachmentService } from '../../../services/attachment.service';
import { InventoryService } from '../../../services/inventory.service';
import { TenantService } from '../../service/tenant.service';
import { StockAdjustmentsComponent } from '../stock-adjustments/stock-adjustments.component';
import { ReorderAlertsComponent } from './reorder-alerts.component';

const ok = (result: unknown) => of({ success: true, message: '', result } as any);
const alert = {
  variantId: 5, variantUuid: 'v5', variantSku: 'S5', variantName: '20mg', productId: 3, productUuid: 'p3', productName: 'Risek', categoryName: 'Stomach',
  warehouseId: 7, warehouseUuid: 'w7', warehouseName: 'Main shop', qtyOnHand: 0, qtyAvailable: 0, reorderPoint: 12, reorderQty: 40
};

const product = { id: 3, uuid: 'p3', name: 'Risek', sku: 'RIS' };

describe('Low stock: correcting the stock of one', () => {
  const navigate = jasmine.createSpy('navigate');
  function setup(pharmacy: boolean) {
    navigate.calls.reset();
    TestBed.configureTestingModule({ providers: [
      provideNoopAnimations(),
      { provide: InventoryService, useValue: {
        getReorderAlerts: () => ok([alert]), getProducts: () => ok({ data: [product] }), getAdjustments: () => ok({ data: [] }), getVariantStock: () => ok([]), getMedicineVariants: () => ok([]),
        getShelfBatches: () => ok({ batches: [] }), getProductById: () => ok({ variants: [{ id: 5, uuid: 'v5', sku: 'S5', variantName: '20mg', purchasePrice: 262, isActive: true, isDefault: true }] }), getWarehouses: () => ok([{ id: 7, uuid: 'w7', code: 'W7', name: 'Main shop', isActive: true }])
      } },
      { provide: AttachmentService, useValue: { resolveUrl: (u: string) => u } },
      { provide: Router, useValue: { navigate } },
      { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap({ product: 'p3', variant: 'v5', warehouse: 'w7' }) } } },
      { provide: TenantService, useValue: { tenant: () => null, hasFeature: () => pharmacy } }
    ] });
  }

  it('opens the page that asks for the batch in a pharmacy, and the small dialog elsewhere', () => {
    setup(true);
    const shop = TestBed.createComponent(ReorderAlertsComponent);
    shop.detectChanges();
    shop.componentInstance.openAdjustmentDialog(alert);
    expect(navigate).toHaveBeenCalledOnceWith(['/portal/pages/inventory/stock-adjustments'], { queryParams: { product: 'p3', variant: 'v5', warehouse: 'w7' } });
    expect(shop.componentInstance.showAdjustmentDialog).toBeFalse();
    TestBed.resetTestingModule();

    setup(false);
    const other = TestBed.createComponent(ReorderAlertsComponent);
    other.detectChanges();
    other.componentInstance.openAdjustmentDialog(alert);
    expect(navigate).not.toHaveBeenCalled();
    expect(other.componentInstance.showAdjustmentDialog).toBeTrue();
  });

  it('starts the stock adjustment with the product and warehouse it was opened for', () => {
    setup(true);
    const page = TestBed.createComponent(StockAdjustmentsComponent);
    page.detectChanges();
    expect(page.componentInstance.asked).toEqual({ product: 'p3', variant: 'v5', warehouse: 'w7' });
    const form = page.componentInstance.adjustmentForm.value;
    expect([form.variantId, form.warehouseId, form.unitCost]).toEqual([5, 7, 262]);
  });
});
