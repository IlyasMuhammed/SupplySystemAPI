import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { CatalogImportHistoryRow, CatalogPreviewProduct, ProductCatalogService, TenantCatalogCategory } from '../../../services/product-catalog.service';
import { ModuleService } from '../../../services/module.service';
import { AuthService } from '../../service/auth.service';
import { CatalogBrowserComponent, importBatches } from './catalog-browser.component';
import { CatalogImportDialogComponent } from './catalog-import-dialog.component';

const category = (id: number, code: string, productCount = 3, importedCount = 0): TenantCatalogCategory => ({
  id, industryCode: 'TRADING', categoryCode: code, categoryName: code + ' name', description: null, iconName: null, productCount, importedCount
});

const product = (id: number, over: Partial<CatalogPreviewProduct> = {}): CatalogPreviewProduct => ({
  catalogProductId: id, code: 'P' + id, name: 'Product ' + id, description: null, brand: null, uomCode: 'PCS', suggestedSalePrice: 100,
  suggestedCostPrice: 80, currencyCode: 'PKR', pricesWillBeCopied: true, alreadyImported: false, tenantProductId: null, nameInUse: false, ...over
});

const ok = <T>(result: T) => of({ success: true, message: '', result });

describe('A51 catalog (organization screens)', () => {
  let api: jasmine.SpyObj<ProductCatalogService>;
  let permissions: Set<string>;
  let inventoryOn: boolean;

  beforeEach(() => {
    api = jasmine.createSpyObj<ProductCatalogService>('ProductCatalogService',
      ['categories', 'preview', 'import', 'history', 'settings', 'saveSettings']);
    api.categories.and.returnValue(ok([category(1, 'OFF'), category(2, 'ELEC', 2, 2)]));
    api.preview.and.returnValue(ok([product(1), product(2, { alreadyImported: true }), product(3, { nameInUse: true })]));
    api.import.and.returnValue(ok({ totalSelected: 1, imported: 1, skipped: 0, importedProductNames: ['Product 1'], skippedItems: [] }));
    api.settings.and.returnValue(ok({ shareSuggestions: false }));
    api.saveSettings.and.returnValue(ok({ shareSuggestions: true }));
    api.history.and.returnValue(ok([]));
    permissions = new Set(['INVENTORY_VIEW', 'STOCK_MANAGE', 'SETUP_WIZARD_RUN']);
    inventoryOn = true;

    TestBed.configureTestingModule({
      providers: [
        provideNoopAnimations(), provideRouter([]),
        { provide: ProductCatalogService, useValue: api },
        { provide: AuthService, useValue: { hasPermission: (p: string) => permissions.has(p) } },
        { provide: ModuleService, useValue: { isEnabled: () => inventoryOn } }
      ]
    });
  });

  describe('import dialog', () => {
    const open = () => {
      const f = TestBed.createComponent(CatalogImportDialogComponent);
      f.componentRef.setInput('category', category(1, 'OFF'));
      f.detectChanges();
      return f;
    };

    it('selects only what can still be imported', () => {
      const c = open().componentInstance;
      c.toggleAll(true);
      expect(c.selectedIds).toEqual([1]);
      expect(c.remaining).toBe(2);
    });

    it('imports the selection and reports the result', () => {
      const c = open().componentInstance;
      const emitted = jasmine.createSpy('imported');
      c.imported.subscribe(emitted);
      c.toggle(product(1), true);
      c.runImport(c.selectedIds);
      expect(api.import).toHaveBeenCalledWith(1, [1]);
      expect(c.result?.imported).toBe(1);
      expect(emitted).toHaveBeenCalled();
    });

    it('shows a medicine\'s salt and strength when the server sends them', () => {
      api.preview.and.returnValue(ok([product(1, { medicine: { genericName: 'Ibuprofen', strength: '400 mg' } }), product(2)]));
      open();
      expect(document.querySelector('[data-testid="med-P1"]')!.textContent).toContain('Ibuprofen \u00b7 400 mg');
      expect(document.querySelector('[data-testid="med-P2"]')).toBeNull();
    });

    it('says when prices will not be copied', () => {
      api.preview.and.returnValue(ok([product(1, { pricesWillBeCopied: false })]));
      expect(open().componentInstance.pricesSkipped).toBeTrue();
    });

    it('keeps the server message when the import fails', () => {
      api.import.and.returnValue(throwError(() => ({ error: { message: 'Not licensed.' } })));
      const c = open().componentInstance;
      c.runImport(null);
      expect(c.error).toContain('Not licensed.');
      expect(c.result).toBeNull();
    });
  });

  describe('browser', () => {
    const create = () => {
      const f = TestBed.createComponent(CatalogBrowserComponent);
      f.detectChanges();
      return f;
    };

    it('shows progress per category and marks a fully imported one', () => {
      const el: HTMLElement = create().nativeElement;
      expect(el.querySelector('[data-testid="progress-OFF"]')?.textContent).toContain('0 of 3 imported');
      expect(el.querySelector('[data-testid="full-ELEC"]')).not.toBeNull();
      expect(el.querySelector('[data-testid="full-OFF"]')).toBeNull();
    });

    it('goes to the products list when an import is finished, not when it is dismissed', () => {
      const c = create().componentInstance;
      const navigate = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
      c.onClosed({ done: false });
      expect(navigate).not.toHaveBeenCalled();
      c.onClosed({ done: true });
      expect(navigate).toHaveBeenCalledWith(['/portal/pages/inventory/products']);
    });

    it('sharing is off until an administrator turns it on', () => {
      const c = create().componentInstance;
      expect(c.shareSuggestions).toBeFalse();
      c.saveSharing(true);
      expect(api.saveSettings).toHaveBeenCalledWith(true);
      expect(c.shareSuggestions).toBeTrue();
    });

    it('only an administrator may change sharing', () => {
      permissions.delete('SETUP_WIZARD_RUN');
      expect(create().componentInstance.canChangeSharing).toBeFalse();
    });

    it('groups the history into one row per import', () => {
      const row = (importedAt: string, productName: string): CatalogImportHistoryRow =>
        ({ importedAt, importedBy: 'a@b', categoryName: 'Office', productName, tenantProductId: 1, tenantSku: 'S' });
      const batches = importBatches([row('2026-12-08T10:00:01', 'A'), row('2026-12-08T10:00:02', 'B'), row('2026-12-07T09:00:00', 'C')]);
      expect(batches.map(b => b.products.length)).toEqual([2, 1]);
    });
  });
});
