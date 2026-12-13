import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../../environments/environment';
import { CatalogProduct, CatalogSuggestion, ProductCatalogAdminService, asUtc, inTreeOrder } from '../../../services/product-catalog.service';
import { CatalogCategoriesComponent } from './catalog-categories.component';
import { CatalogDashboardComponent } from './catalog-dashboard.component';
import { CatalogProductsComponent } from './catalog-products.component';
import { CatalogSuggestionsComponent } from './catalog-suggestions.component';

const base = `${environment.apiUrl}/system/product-catalog`;
const ok = (result: unknown) => ({ success: true, message: '', result });
const page = (data: unknown[]) => ok({ data, totalRecords: data.length, page: 1, pageSize: 50, totalPages: 1 });

const catalogProduct: CatalogProduct = {
  id: 9, catalogCategoryId: 1, code: 'FUR-001', name: 'Office chair', description: null, categoryName: 'Furniture', industryCode: 'TRADING',
  defaultUomCode: 'PCS', defaultSalePrice: 100, defaultCostPrice: 80, currencyCode: 'PKR', defaultTaxCode: null, defaultBarcode: null,
  brand: null, manufacturer: null, tags: null, defaultMinStock: null, defaultReorderQty: null, importCount: 4, sourceTenantName: 'Acme',
  status: 'Active'
};

const suggestion = (id: number, over: Partial<CatalogSuggestion> = {}): CatalogSuggestion => ({
  id, sourceOrgName: 'Acme', productName: 'Desk ' + id, productCode: null, productDescription: null, categoryCode: 'OFF', industryCode: 'TRADING', uomCode: 'PCS',
  barcode: null, brand: null, suggestedCatalogCategoryId: 1, status: 'Pending', createdAt: '2026-12-08T10:00:00', reviewedBy: null,
  reviewedAt: null, reviewNote: null, approvedCatalogProductId: null, hasPotentialDuplicate: false, duplicateMatchName: null,
  duplicateMatchId: null, ...over
});

describe('A51 catalog (super admin screens)', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideNoopAnimations(), provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap({ categoryId: '1' }) } } }
      ]
    });
    http = TestBed.inject(HttpTestingController);
  });

  const get = (path: string) => http.expectOne(r => r.method === 'GET' && r.url === `${base}${path}`);

  it('reads a zoneless server time as UTC and leaves a zoned one alone', () => {
    expect(asUtc('2026-12-08T10:00:00')).toBe('2026-12-08T10:00:00Z');
    expect(asUtc('2026-12-08T10:00:00+05:00')).toBe('2026-12-08T10:00:00+05:00');
    expect(asUtc(null)).toBeNull();
  });

  it('puts each sub-category right after its parent, and never hides one whose parent is missing', () => {
    const cat = (code: string, parent: string | null = null, industry = 'RETAIL') => ({ industryCode: industry, categoryCode: code, parentCategoryCode: parent });
    const ordered = inTreeOrder([cat('KIDS', 'BABY'), cat('FOOD'), cat('BABY'), cat('DIAP', 'KIDS'), cat('LOST', 'GONE'), cat('BABY', null, 'OTHER')]);
    expect(ordered.map(r => `${r.industryCode}:${r.categoryCode}:${r.depth}`)).toEqual([
      'RETAIL:FOOD:0', 'RETAIL:BABY:0', 'RETAIL:KIDS:1', 'RETAIL:DIAP:2', 'RETAIL:LOST:0', 'OTHER:BABY:0'
    ]);
  });

  it('sends Excel as a form with the category and the file', () => {
    TestBed.inject(ProductCatalogAdminService).importExcel(3, new File(['x'], 'a.xlsx')).subscribe();
    const req = http.expectOne(`${base}/products/import`);
    expect((req.request.body as FormData).get('categoryId')).toBe('3');
    expect(((req.request.body as FormData).get('file') as File).name).toBe('a.xlsx');
  });

  it('dashboard shows the totals', () => {
    const f = TestBed.createComponent(CatalogDashboardComponent);
    f.detectChanges();
    get('/stats').flush(ok({ totalCategories: 3, totalProducts: 18, totalImports: 5, pendingSuggestions: 2, topCategories: [], recentActivity: [] }));
    f.detectChanges();
    expect(f.nativeElement.querySelector('[data-testid="t-products"]').textContent.trim()).toBe('18');
    expect(f.nativeElement.querySelector('[data-testid="t-pending"]').textContent.trim()).toBe('2');
  });

  it('categories: cannot save without an industry, code and name', () => {
    const c = TestBed.createComponent(CatalogCategoriesComponent).componentInstance;
    c.openNew();
    expect(c.canSave).toBeFalse();
    c.form = { ...c.form, industryCode: 'TRADING', categoryCode: ' OFF ', categoryName: 'Office' };
    expect(c.canSave).toBeTrue();
    c.save();
    const req = http.expectOne(`${base}/categories`);
    expect(req.request.body.categoryCode).toBe('OFF');
  });

  it('categories: a new one is added automatically unless switched off, and an edit keeps the saved choice', () => {
    const c = TestBed.createComponent(CatalogCategoriesComponent).componentInstance;
    c.openNew();
    expect(c.form.autoAddToNewOrganizations).toBeTrue();

    c.openEdit({ id: 4, industryCode: 'P123', categoryCode: 'PH123', categoryName: 'Medicine', parentCategoryCode: null,
      description: null, iconName: null, productCount: 0, isActive: true, sortOrder: 0, autoAddToNewOrganizations: false });
    c.save();

    const req = http.expectOne(`${base}/categories/4`);
    expect(req.request.body.autoAddToNewOrganizations).toBeFalse();
  });

  it('products: opens on the category from the link, and a price needs a currency', () => {
    const f = TestBed.createComponent(CatalogProductsComponent);
    f.detectChanges();
    get('/categories').flush(ok([]));
    const list = http.match(r => r.url === `${base}/products`);
    expect(list[0].request.params.get('categoryId')).toBe('1');
    list.forEach(r => r.flush(page([catalogProduct])));
    f.detectChanges();
    expect(f.nativeElement.querySelector('[data-testid="source-FUR-001"]').textContent).toContain('Acme');

    const c = f.componentInstance;
    c.openEdit(catalogProduct);
    c.form.currencyCode = '';
    expect(c.canSave).toBeFalse();
    c.form.currencyCode = 'pkr';
    c.save();
    const req = http.expectOne(`${base}/products/9`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body.currencyCode).toBe('PKR');
    expect(req.request.body.importCount).toBeUndefined();
  });

  it('products: a column sort is asked of the server', () => {
    const c = TestBed.createComponent(CatalogProductsComponent).componentInstance;
    c.onLazy({ first: 0, rows: 50, sortField: 'name', sortOrder: -1 });
    const req = get('/products');
    expect(req.request.params.get('sortBy')).toBe('name');
    expect(req.request.params.get('sortDesc')).toBe('true');
  });

  it('products: the form asks the industry first and offers only its categories', () => {
    const c = TestBed.createComponent(CatalogProductsComponent).componentInstance;
    c.categories = [{ id: 1, industryCode: 'TRADING' }, { id: 2, industryCode: 'SERVICES' }] as any;
    c.openNew();
    expect(c.formCategories).toEqual([]);

    c.formIndustry = 'TRADING';
    c.onFormIndustry();
    expect(c.formCategories.map(x => x.id)).toEqual([1]);
    c.form.catalogCategoryId = 1;

    c.formIndustry = 'SERVICES';
    c.onFormIndustry();
    expect(c.form.catalogCategoryId).toBe(0);
    expect(c.canSave).toBeFalse();
  });

  it('products: the industry filter is asked of the server and drops a category of another industry', () => {
    const c = TestBed.createComponent(CatalogProductsComponent).componentInstance;
    c.categories = [{ id: 1, industryCode: 'TRADING' }] as any;
    c.categoryId = 1;
    c.industry = 'SERVICES';
    c.onIndustryFilter();
    const req = get('/products');
    expect(req.request.params.get('industryCode')).toBe('SERVICES');
    expect(req.request.params.has('categoryId')).toBeFalse();
  });

  it('products: Excel import asks for the industry and category when the list is not filtered', () => {
    const c = TestBed.createComponent(CatalogProductsComponent).componentInstance;
    c.categories = [{ id: 1, industryCode: 'TRADING' }, { id: 2, industryCode: 'SERVICES' }] as any;
    c.openImport();
    expect(c.excelOpen).toBeTrue();
    expect(c.excelCategories).toEqual([]);

    c.excelIndustry = 'SERVICES';
    expect(c.excelCategories.map(x => x.id)).toEqual([2]);
    c.excelCategoryId = 2;
    c.upload(new File(['x'], 'a.xlsx'));
    const req = http.expectOne(`${base}/products/import`);
    expect((req.request.body as FormData).get('categoryId')).toBe('2');
    req.flush(ok({ totalRows: 1, imported: 1, skipped: 0, errors: [] }));
    expect(c.excelOpen).toBeFalse();
    expect(c.categoryId).toBe(2);
  });

  describe('suggestions', () => {
    const create = () => {
      const f = TestBed.createComponent(CatalogSuggestionsComponent);
      f.detectChanges();
      get('/categories').flush(ok([]));
      http.match(r => r.url === `${base}/suggestions`).forEach(r => r.flush(page([suggestion(1), suggestion(2, { status: 'Approved' })])));
      get('/suggestions/stats').flush(ok({ pending: 1, approvedThisMonth: 1, rejectedThisMonth: 0, topContributors: [] }));
      get('/suggestions/categories').flush(ok([group]));
      f.detectChanges();
      return f.componentInstance;
    };
    const group = {
      industryCode: 'RETAIL', categoryCode: 'baby care', categoryName: 'Baby Care', productCount: 3, organizationCount: 2,
      subCategories: [{ name: 'Diapers', productCount: 2 }], proposedCode: 'BABY-CARE', matchingCatalogCategoryId: null, matchingCatalogCategoryName: null
    };

    it('lists the categories the catalog lacks and approving one sends its name, code and sub-categories', () => {
      const c = create();
      expect(c.categoryGroups.length).toBe(1);
      c.setView('categories');
      get('/suggestions/categories').flush(ok([group]));

      c.openCategory(c.categoryGroups[0]);
      expect(c.canConfirmCategory).toBeTrue();
      c.catName = 'Baby & Kids';
      c.confirmCategory();
      const req = http.expectOne(`${base}/suggestions/categories/approve`);
      expect(req.request.body).toEqual({
        industryCode: 'RETAIL', categoryCode: 'baby care', existingCatalogCategoryId: null, newCategoryName: 'Baby & Kids',
        newCategoryCode: 'BABY-CARE', includeSubCategories: true
      });
    });

    it('a close match can be turned down to create a separate category', () => {
      const c = create();
      c.openCategory({ ...group, matchingCatalogCategoryId: 7, matchingCatalogCategoryName: 'Baby', matchScore: 0.9 });
      c.forceNew = true;
      c.catName = 'Baby Care';
      c.confirmCategory();
      const body = http.expectOne(`${base}/suggestions/categories/approve`).request.body;
      expect(body.existingCatalogCategoryId).toBeNull();
      expect(body.newCategoryName).toBe('Baby Care');
    });

    it('a category with the same name as one in the catalog is linked, not created', () => {
      const c = create();
      c.openCategory({ ...group, matchingCatalogCategoryId: 7, matchingCatalogCategoryName: 'Baby' });
      c.catName = '';
      expect(c.canConfirmCategory).toBeTrue();
      c.confirmCategory();
      const req = http.expectOne(`${base}/suggestions/categories/approve`);
      expect(req.request.body.existingCatalogCategoryId).toBe(7);
    });

    it('rejecting needs a reason', () => {
      const c = create();
      c.openAction('reject', c.rows[0]);
      expect(c.canConfirm).toBeFalse();
      c.note = 'Not a standard product';
      c.confirm();
      const req = http.expectOne(`${base}/suggestions/1/reject`);
      expect(req.request.body).toEqual({ reviewNote: 'Not a standard product' });
    });

    it('approving needs a category, and a unit when the suggestion has none', () => {
      const c = create();
      c.openAction('approve', suggestion(3, { uomCode: null, suggestedCatalogCategoryId: null }));
      expect(c.canConfirm).toBeFalse();
      c.categoryId = 1;
      expect(c.canConfirm).toBeFalse();
      c.uom = 'EA';
      expect(c.canConfirm).toBeTrue();
    });

    it('approving offers the categories of the suggestion industry', () => {
      const c = create();
      c.categories = [{ id: 1, industryCode: 'TRADING' }, { id: 2, industryCode: 'SERVICES' }] as any;
      c.openAction('approve', suggestion(5));
      expect(c.approveCategories.map(x => x.id)).toEqual([1]);
      c.openAction('approve', suggestion(6, { industryCode: null }));
      expect(c.approveCategories.length).toBe(2);
    });

    it('bulk actions send only the pending ones', () => {
      const c = create();
      c.selected = [...c.rows];
      c.openBulk('approve');
      c.categoryId = 1;
      c.confirm();
      const req = http.expectOne(`${base}/suggestions/bulk-approve`);
      expect(req.request.body).toEqual({ suggestionIds: [1], catalogCategoryId: 1 });
    });

    it('a flagged suggestion starts with its match chosen as the duplicate', () => {
      const c = create();
      c.openAction('duplicate', suggestion(4, { hasPotentialDuplicate: true, duplicateMatchId: 9, duplicateMatchName: 'Office chair' }));
      expect(c.matchId).toBe(9);
      expect(c.canConfirm).toBeTrue();
    });
  });

  it('products: medicine details are asked only for a pharmacy category, and sent with it', () => {
    const c = TestBed.createComponent(CatalogProductsComponent).componentInstance;
    c.categories = [{ id: 1, industryCode: 'PHARMACY', hasMedicineFields: true }, { id: 2, industryCode: 'TRADING' }] as any;

    c.openEdit({ ...catalogProduct, medicine: { genericName: 'Paracetamol' } });
    expect(c.medicineForm).toBeTrue();
    c.medicine.strength = ' 500 mg ';
    c.save();
    expect(http.expectOne(`${base}/products/9`).request.body.medicine).toEqual(
      { genericName: 'Paracetamol', strength: '500 mg', dosageForm: null, packSize: null, drapRegNo: null });

    c.saving = false;
    c.openEdit({ ...catalogProduct, catalogCategoryId: 2 });
    expect(c.medicineForm).toBeFalse();
    c.save();
    expect(http.expectOne(`${base}/products/9`).request.body.medicine).toBeUndefined();
  });
});
