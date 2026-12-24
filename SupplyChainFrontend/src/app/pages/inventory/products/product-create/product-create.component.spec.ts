import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { Router } from '@angular/router';
import { of, throwError } from 'rxjs';

import { ProductCreateComponent } from './product-create.component';
import { InventoryService } from '../../../../services/inventory.service';
import { SupplierService } from '../../../../services/supplier.service';
import { AttachmentService } from '../../../../services/attachment.service';
import { ProductCatalogService } from '../../../../services/product-catalog.service';
import { TenantService } from '../../../service/tenant.service';

describe('New product page', () => {
  let fixture: ComponentFixture<ProductCreateComponent>;
  let component: ProductCreateComponent;
  let el: HTMLElement;
  let inventory: jasmine.SpyObj<InventoryService>;
  /** The organization's modules, as the test wants them. */
  let features: string[] = [];
  const tenant = signal<unknown>(null);

  const ok = (result: unknown) => of({ success: true, message: '', result } as any);

  beforeEach(async () => {
    inventory = jasmine.createSpyObj<InventoryService>('InventoryService',
      ['getCategories', 'getWarehouses', 'createProduct', 'getProductById', 'getCategoryAttributes']);
    inventory.getCategories.and.returnValue(ok([]));
    inventory.getWarehouses.and.returnValue(ok([]));
    inventory.createProduct.and.returnValue(ok({ id: 1, sku: 'SVC-1' }));

    await TestBed.configureTestingModule({
      imports: [ProductCreateComponent],
      providers: [
        provideNoopAnimations(),
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        { provide: InventoryService, useValue: inventory },
        { provide: ProductCatalogService, useValue: { industries: () => ok({
          industries: [{ code: 'TRADING', name: 'Trading' }, { code: 'SERVICES', name: 'Services' }], defaultIndustryCode: 'TRADING' }),
          find: () => ok([{ catalogProductId: 7, name: 'Risek 20mg', brand: 'Getz', uomCode: 'PKT', mrp: 495, description: null,
            medicine: { genericName: 'Omeprazole', strength: '20 mg', dosageForm: 'Enteric Capsule', packSize: "14's", drapRegNo: '55' } }]) } },
        { provide: SupplierService, useValue: { getSuppliers: () => ok({ data: [] }) } },
        { provide: AttachmentService, useValue: { resolveUrl: (u: string) => u } },
        { provide: TenantService, useValue: { hasFeature: (c: string) => features.includes(c), tenant } }
      ]
    }).compileComponents();
    fixture = TestBed.createComponent(ProductCreateComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
    el = fixture.nativeElement;
  });

  function setType(type: string) {
    component.form.patchValue({ productType: type });
    component.onProductTypeChange();
    fixture.detectChanges();
  }

  function fillRequired() {
    component.form.patchValue({ name: 'Pump repair', uomCode: 'EA', variants: [{ purchasePrice: 0, sellingPrice: 50 }] });
  }

  it('asks the industry, starting on the organization\'s own, and will not save without one', () => {
    expect(el.querySelector('[data-testid="industry-field"]')).not.toBeNull();
    expect(component.form.value.industryCode).toBe('TRADING');
    fillRequired();
    component.form.patchValue({ industryCode: null });
    component.save();
    expect(inventory.createProduct).not.toHaveBeenCalled();

    component.form.patchValue({ industryCode: 'SERVICES' });
    component.save();
    expect(inventory.createProduct.calls.mostRecent().args[0].industryCode).toBe('SERVICES');
  });

  it('shows the Service settings card only for SERVICE products', () => {
    expect(el.querySelector('[data-testid="service-settings-card"]')).toBeNull();
    setType('SERVICE');
    expect(el.querySelector('[data-testid="service-settings-card"]')).not.toBeNull();
    expect(el.textContent).toContain('Invoicing policy');
    setType('FINISHED_GOOD');
    expect(el.querySelector('[data-testid="service-settings-card"]')).toBeNull();
  });

  it('sends the service settings with a SERVICE product', () => {
    setType('SERVICE');
    fillRequired();
    component.form.patchValue({
      serviceInvoicingPolicy: 'FIXED_PRICE', serviceBillingModel: 'INCLUSIVE', estimatedDurationHours: 3,
      hasServiceBom: true, isSubcontractable: true
    });
    component.save();
    expect(inventory.createProduct.calls.mostRecent().args[0]).toEqual(jasmine.objectContaining({
      productType: 'SERVICE', serviceInvoicingPolicy: 'FIXED_PRICE', serviceBillingModel: 'INCLUSIVE',
      estimatedDurationHours: 3, hasServiceBom: true, isSubcontractable: true
    }));
  });

  it('clears the service settings when the type moves away from SERVICE', () => {
    setType('SERVICE');
    component.form.patchValue({
      serviceInvoicingPolicy: 'COST_PLUS', serviceBillingModel: 'PASS_THROUGH', estimatedDurationHours: 1,
      hasServiceBom: true, isSubcontractable: true
    });
    setType('STOCK_ITEM');
    expect(component.form.get('serviceInvoicingPolicy')!.value).toBeNull();
    expect(component.form.get('hasServiceBom')!.value).toBeFalse();
    fillRequired();
    component.save();
    expect(inventory.createProduct.calls.mostRecent().args[0]).toEqual(jasmine.objectContaining({
      serviceInvoicingPolicy: null, serviceBillingModel: null, estimatedDurationHours: null,
      hasServiceBom: false, isSubcontractable: false
    }));
  });

  it('refuses a non-positive duration, and shows the server message on refusal', () => {
    setType('SERVICE');
    fillRequired();
    component.form.patchValue({ estimatedDurationHours: 0 });
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="svc-duration-error"]')).not.toBeNull();
    component.save();
    expect(inventory.createProduct).not.toHaveBeenCalled();

    component.form.patchValue({ estimatedDurationHours: 1, serviceInvoicingPolicy: 'TIME_AND_MATERIAL' });
    const message = 'Hourly rate (selling price of the default variant) is required for Time & Material services';
    inventory.createProduct.and.returnValue(throwError(() => ({ error: { message } })));
    const toast = spyOn((component as any).messages, 'add');
    component.save();
    expect(toast).toHaveBeenCalledWith(jasmine.objectContaining({ detail: message }));
  });

  const rebuild = (...codes: string[]) => {
    features = codes;
    tenant.set(codes.length ? { isSuperAdmin: false, enabledFeatureCodes: codes } : null);
    fixture = TestBed.createComponent(ProductCreateComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
    el = fixture.nativeElement;
  };
  afterEach(() => { features = []; tenant.set(null); });
  const at = (id: string) => el.querySelector<HTMLElement>(`[data-testid="${id}"]`);
  const sent = () => inventory.createProduct.calls.mostRecent().args[0];

  describe('for a pharmacy', () => {
    beforeEach(() => rebuild('MODULE_PHARMACY'));

    it('says medicine, does not ask the industry it knows, and still sends it', () => {
      expect(el.querySelector('h1')!.textContent).toBe('New medicine');
      expect(at('industry-field')).toBeNull();
      component.form.patchValue({ name: 'Panadol', variants: [{ purchasePrice: 620 }] });
      component.save();
      expect(sent()).toEqual(jasmine.objectContaining({ industryCode: 'TRADING', uomCode: 'PKT', isBatchTracked: true }));
    });

    it('one variant left unnamed is the medicine itself: its details are the medicine\'s, and it is sold at the till', () => {
      component.form.patchValue({ name: ' Panadol ', salt: ' Paracetamol ', variants: [{ strength: '500 mg', purchasePrice: 620 }] });
      component.save();
      expect(sent().medicine).toEqual({ genericName: 'Paracetamol', strength: '500 mg', dosageForm: null, packSize: null, drapRegNo: null });
      expect(sent().variants!.length).toBe(1);
      expect(sent().variants![0]).toEqual(jasmine.objectContaining({ variantName: 'Panadol', isDefault: true, isAvailableForPos: true, isAvailableForRetail: false, medicine: undefined }));
    });

    it('several variants each keep their own details and levels, and share the salt', () => {
      component.addVariant();
      component.form.patchValue({ name: 'Panadol', salt: 'Paracetamol', variants: [
        { variantName: 'Panadol 500mg', strength: '500 mg', dosageForm: 'Tablet', purchasePrice: 620, reorderPoint: 20, reorderQty: 40, maxStockLevel: 90 },
        { variantName: 'Panadol Syrup', strength: '120 mg', dosageForm: 'Syrup', purchasePrice: 96 }] });
      component.save();
      expect(sent().medicine).toEqual({ genericName: 'Paracetamol', strength: null, dosageForm: null, packSize: null, drapRegNo: null });
      const [a, b] = sent().variants!;
      expect(a).toEqual(jasmine.objectContaining({ isDefault: true, reorderPoint: 20, reorderQty: 40, maxStockLevel: 90 }));
      expect(a.medicine).toEqual({ genericName: null, strength: '500 mg', dosageForm: 'Tablet', packSize: null, drapRegNo: null });
      expect(b.isDefault).toBeFalse();
      expect(b.medicine!.dosageForm).toBe('Syrup');
    });

    it('asks a name for each of several variants, not for one', () => {
      component.form.patchValue({ name: 'Panadol', variants: [{ purchasePrice: 1 }] });
      component.addVariant();
      component.variants.at(1).patchValue({ purchasePrice: 2 });
      component.save();
      expect(inventory.createProduct).not.toHaveBeenCalled();
      component.removeVariant(1);
      component.save();
      expect(inventory.createProduct).toHaveBeenCalledTimes(1);
    });

    it('F2 adds a variant and puts the cursor on its name', (done) => {
      document.dispatchEvent(new KeyboardEvent('keydown', { key: 'F2' }));
      fixture.detectChanges();
      document.body.appendChild(el);
      setTimeout(() => {
        expect(component.variants.length).toBe(2);
        expect((document.activeElement as HTMLElement).dataset['field']).toBe('variantName');
        expect((document.activeElement as HTMLElement).closest('[data-variant]')!.getAttribute('data-variant')).toBe('1');
        done();
      }, 20);
    });

    it('opens the other options in place, and says in one line what a closed one holds', () => {
      expect(at('summary-0')!.textContent).toContain('No reorder level');
      at('more-0')!.click(); fixture.detectChanges();
      expect(at('opened-0')!.querySelectorAll('input[type=checkbox]').length).toBe(5);
      component.variants.at(0).patchValue({ reorderPoint: 20, reorderQty: 40 });
      at('more-0')!.click(); fixture.detectChanges();
      expect(at('summary-0')!.textContent).toBe('Reorder at 20, order 40 \u00b7 POS');
    });

    it('removes an empty variant at once, and asks before removing one with something typed', () => {
      expect(at('remove-0')).toBeNull();
      component.addVariant(); component.addVariant(); fixture.detectChanges();
      at('remove-2')!.click();
      expect(component.variants.length).toBe(2);
      component.variants.at(1).markAsDirty();
      at('remove-1')!.click();
      expect(component.variants.length).toBe(2);
    });

    it('refuses a sale price above the MRP', () => {
      component.form.patchValue({ name: 'Panadol', variants: [{ purchasePrice: 1, sellingPrice: 60, mrp: 52 }] });
      component.save(); fixture.detectChanges();
      expect(inventory.createProduct).not.toHaveBeenCalled();
      expect(el.textContent).toContain('Above MRP 52');
    });

    it('fills from the catalogue and offers a form the list did not have', (done) => {
      component.fromCatalog('ris').subscribe(([found]) => {
        component.useCatalog(found);
        expect(component.form.value).toEqual(jasmine.objectContaining({ name: 'Risek 20mg', salt: 'Omeprazole', brand: 'Getz' }));
        expect(component.variants.at(0).value).toEqual(jasmine.objectContaining({ strength: '20 mg', dosageForm: 'Enteric Capsule', mrp: 495, drapRegNo: '55' }));
        expect(component.dosageForms).toContain('Enteric Capsule');
        done();
      });
    });

    it('Save and add another starts an empty one', () => {
      component.form.patchValue({ name: 'Panadol', variants: [{ purchasePrice: 1 }] });
      component.save(true);
      expect(inventory.createProduct).toHaveBeenCalledTimes(1);
      expect(component.form.value.name).toBe('');
      expect(component.form.value.industryCode).toBe('TRADING');
    });

    it('Enter from a scanner does not save', () => {
      const e = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
      el.querySelector('[data-field="barcode"]')!.dispatchEvent(e);
      expect(e.defaultPrevented).toBeTrue();
    });
  });

  it('without the Pharmacy module has no medicine fields and sends none', () => {
    expect(el.querySelector('h1')!.textContent).toBe('New item');
    expect(el.querySelector('[data-field="strength"], [data-field="mrp"], [data-testid="product-salt"]')).toBeNull();
    fillRequired();
    component.form.patchValue({ salt: 'Paracetamol' });
    component.save();
    expect(sent().medicine).toBeUndefined();
  });
});
