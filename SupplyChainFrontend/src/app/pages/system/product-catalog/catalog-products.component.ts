import { Component, ElementRef, OnInit, ViewChild, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TextareaModule } from 'primeng/textarea';
import { ToastModule } from 'primeng/toast';
import { ConfirmationService, MessageService } from 'primeng/api';
import {
  CatalogCategory, CatalogExcelResult, CatalogProduct, CatalogProductRequest, ProductCatalogAdminService
} from '../../../services/product-catalog.service';
import { IndustriesService } from '../../../services/industries.service';
import { FLOW } from '../../../shared/flow';
import { MEDICINE_FIELDS, MedicineDetails, medicinePayload, medicineSummary } from '../../../shared/medicine';
import { errorResult, onboardingError } from '../../onboarding/onboarding.shared';
import { CATALOG_PRODUCT_STATUSES, CATALOG_ROUTES, statusTone } from './catalog-admin.shared';
import { CatalogSyncDialogComponent } from './catalog-sync-dialog.component';

const blank = (categoryId: number | null): CatalogProductRequest => ({
  catalogCategoryId: categoryId ?? 0, code: '', name: '', description: null, defaultUomCode: '', defaultSalePrice: null,
  defaultCostPrice: null, mrp: null, currencyCode: null, defaultTaxCode: null, defaultBarcode: null, brand: null, manufacturer: null,
  tags: null, defaultMinStock: null, defaultReorderQty: null, status: 'Active', medicine: {}
});

const text = (v: string | null | undefined) => v?.trim() || null;
const num = (v: unknown) => v === null || v === undefined || v === '' ? null : Number(v);

/** A51 screens 3 and 4: the catalog's products, their form, and Excel in and out per category. */
@Component({
  selector: 'app-catalog-products',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, ButtonModule, ConfirmDialogModule, DialogModule, InputTextModule, SelectModule, TableModule,
    TextareaModule, ToastModule, ...FLOW, CatalogSyncDialogComponent],
  providers: [ConfirmationService, MessageService],
  styleUrls: ['../../onboarding/onboarding.scss'],
  template: `
<p-toast></p-toast>
<p-confirmDialog key="cat-products"></p-confirmDialog>
<input #file type="file" accept=".xlsx" hidden (change)="onFile($event)" data-testid="file" />
<sf-page [crumbs]="['System Administration', 'Product Catalog', 'Products']">
  <div sfCmd class="sf-cmd" role="toolbar" aria-label="Commands">
    <p-button label="Add product" icon="pi pi-plus" [disabled]="!categories.length" (onClick)="openNew()" data-testid="new"></p-button>
    <p-button label="Import from Excel" icon="pi pi-upload" [text]="true" [disabled]="!categories.length" [loading]="uploading"
              (onClick)="openImport()" data-testid="excel-import"></p-button>
    <p-button label="Export to Excel" icon="pi pi-download" [text]="true" [disabled]="!categoryId" (onClick)="exportExcel()" data-testid="excel-export"></p-button>
    <p-button label="Sync to organization" icon="pi pi-sync" [text]="true" [disabled]="!categories.length" (onClick)="syncOpen = true"
              data-testid="sync-open"></p-button>
    <span class="sf-end"><p-button label="Refresh" icon="pi pi-refresh" [text]="true" [loading]="loading" (onClick)="load()"></p-button></span>
  </div>
  <div class="sf-body">
    <div class="sf-lr-head">
      <div><h1>Catalog products <span class="sf-count">{{ total }}</span></h1>
        <div class="sf-sub">Excel works one category at a time. The exported file is also the import template.</div></div>
    </div>
    <div class="sf-filters">
      <input pInputText class="sf-search" [(ngModel)]="search" (ngModelChange)="onSearch()" placeholder="Search name or code" data-testid="search" />
      <p-select [options]="industries" optionLabel="label" optionValue="value" [(ngModel)]="industry" (onChange)="onIndustryFilter()"
                [showClear]="true" placeholder="All industries" appendTo="body" data-testid="industry-filter"></p-select>
      <p-select [options]="categoriesOf(industry)" optionLabel="categoryName" optionValue="id" [(ngModel)]="categoryId" (onChange)="reload()"
                [showClear]="true" [filter]="true" placeholder="All categories" appendTo="body" data-testid="category-filter"></p-select>
      <p-select [options]="statusFilters" optionLabel="label" optionValue="value" [(ngModel)]="status" (onChange)="reload()"
                appendTo="body" data-testid="status-filter"></p-select>
    </div>
    <div class="ob-note er" *ngIf="error" data-testid="error"><i class="pi pi-exclamation-triangle"></i>
      <div class="grow">{{ error }}</div><p-button label="Retry" size="small" [text]="true" (onClick)="load()"></p-button></div>
    <div class="ob-note" [class.er]="excel.errors.length" [class.ok]="!excel.errors.length" *ngIf="excel" data-testid="excel-result">
      <i class="pi pi-file-excel"></i>
      <div class="grow">{{ excel.totalRows }} rows: {{ excel.imported }} added, {{ excel.skipped }} skipped (code already there),
        {{ excel.errors.length }} with errors.
        <ul *ngIf="excel.errors.length"><li *ngFor="let e of excel.errors">{{ e }}</li></ul></div>
      <p-button icon="pi pi-times" [text]="true" size="small" ariaLabel="Close" (onClick)="excel = null"></p-button>
    </div>
    <div class="sf-card p0 ob-scroll">
      <p-table [value]="rows" [loading]="loading" dataKey="id" [lazy]="true" [paginator]="true" [rows]="pageSize" [first]="(page - 1) * pageSize"
               [totalRecords]="total" [rowsPerPageOptions]="[20, 50, 100]" (onLazyLoad)="onLazy($event)" [tableStyle]="{ 'min-width': '64rem' }">
        <ng-template pTemplate="header">
          <tr><th pSortableColumn="code">Code</th><th pSortableColumn="name">Name</th><th pSortableColumn="category">Category</th><th>Industry</th><th>Unit</th>
            <th class="ob-num">Sale price</th><th class="ob-num">Cost price</th>
            <th class="ob-num" pSortableColumn="imports">Imports</th><th pSortableColumn="status">Status</th><th style="width:8rem"></th></tr>
        </ng-template>
        <ng-template pTemplate="body" let-r>
          <tr [attr.data-testid]="'row-' + r.code">
            <td class="sf-mono">{{ r.code }}</td>
            <td>{{ r.name }}
              <div class="ob-mu ob-sm" *ngIf="summary(r.medicine)" [attr.data-testid]="'med-' + r.code">{{ summary(r.medicine) }}</div>
              <span class="sf-pill vi" *ngIf="r.sourceTenantName" [attr.data-testid]="'source-' + r.code">From {{ r.sourceTenantName }}</span></td>
            <td>{{ r.categoryName }}</td>
            <td>{{ industryName(r.industryCode) }}</td>
            <td>{{ r.defaultUomCode }}</td>
            <td class="ob-num">{{ r.defaultSalePrice == null ? '-' : r.currencyCode + ' ' + (r.defaultSalePrice | number:'1.2-2') }}</td>
            <td class="ob-num">{{ r.defaultCostPrice == null ? '-' : r.currencyCode + ' ' + (r.defaultCostPrice | number:'1.2-2') }}</td>
            <td class="ob-num"><span class="sf-pill" [attr.data-testid]="'imports-' + r.code">{{ r.importCount }}</span></td>
            <td><span class="sf-pill" [ngClass]="tone(r.status)">{{ r.status }}</span></td>
            <td>
              <ng-container *ngIf="r.status !== 'Deleted'; else deleted">
                <p-button icon="pi pi-pencil" [text]="true" size="small" ariaLabel="Edit" (onClick)="openEdit(r)" [attr.data-testid]="'edit-' + r.code"></p-button>
                <p-button icon="pi pi-trash" [text]="true" size="small" severity="danger" ariaLabel="Delete" (onClick)="confirmDelete(r)"
                          [attr.data-testid]="'delete-' + r.code"></p-button>
              </ng-container>
              <ng-template #deleted>
                <p-button label="Restore" [text]="true" size="small" (onClick)="restore(r)" [attr.data-testid]="'restore-' + r.code"></p-button>
              </ng-template>
            </td>
          </tr>
        </ng-template>
        <ng-template pTemplate="emptymessage"><tr><td colspan="10" class="sf-empty" data-testid="empty">No products.</td></tr></ng-template>
      </p-table>
    </div>
  </div>
</sf-page>

<app-catalog-sync-dialog *ngIf="syncOpen" [categories]="categories" [initialCategoryId]="categoryId" (closed)="syncOpen = false"></app-catalog-sync-dialog>

<p-dialog [(visible)]="excelOpen" [modal]="true" header="Import products from Excel" [style]="{ width: '34rem', maxWidth: '96vw' }">
  <div class="sf-fields" data-testid="excel-dialog">
    <div class="sf-fld span-2"><label class="sf-req" for="xl-ind">Industry</label>
      <p-select inputId="xl-ind" [options]="industries" optionLabel="label" optionValue="value" [(ngModel)]="excelIndustry"
                (onChange)="excelCategoryId = null" appendTo="body" placeholder="Choose" data-testid="x-industry"></p-select></div>
    <div class="sf-fld span-2"><label class="sf-req" for="xl-cat">Category</label>
      <p-select inputId="xl-cat" [options]="excelCategories" optionLabel="categoryName" optionValue="id" [(ngModel)]="excelCategoryId"
                [filter]="true" [disabled]="!excelIndustry" appendTo="body" [placeholder]="excelIndustry ? 'Choose' : 'Choose the industry first'"
                data-testid="x-category"></p-select>
      <span class="sf-mu" *ngIf="excelIndustry && !excelCategories.length" data-testid="x-no-categories">
        This industry has no category yet. <a [routerLink]="categoriesRoute">Add one under Categories</a>.</span></div>
  </div>
  <p class="ob-mu ob-sm">Columns Code, Name and UoM are required. Download the template to get the headers.</p>
  <ng-template pTemplate="footer">
    <p-button label="Download template" icon="pi pi-download" [text]="true" [disabled]="!excelCategoryId" (onClick)="exportExcel(excelCategoryId)"
              data-testid="x-template"></p-button>
    <p-button label="Choose file and import" icon="pi pi-upload" [disabled]="!excelCategoryId" [loading]="uploading" (onClick)="file.click()"
              data-testid="x-file"></p-button>
  </ng-template>
</p-dialog>

<p-dialog [(visible)]="dialogOpen" [modal]="true" [header]="editing ? 'Edit catalog product' : 'Add catalog product'" [style]="{ width: '52rem', maxWidth: '96vw' }">
  <div class="sf-fields" data-testid="dialog">
    <div class="sf-fld"><label class="sf-req" for="cp-ind">Industry</label>
      <p-select inputId="cp-ind" [options]="industries" optionLabel="label" optionValue="value" [(ngModel)]="formIndustry"
                (onChange)="onFormIndustry()" appendTo="body" placeholder="Choose" data-testid="f-industry"></p-select></div>
    <div class="sf-fld"><label class="sf-req" for="cp-cat">Category</label>
      <p-select inputId="cp-cat" [options]="formCategories" optionLabel="categoryName" optionValue="id" [(ngModel)]="form.catalogCategoryId"
                [filter]="true" [disabled]="!formIndustry" appendTo="body" [placeholder]="formIndustry ? 'Choose' : 'Choose the industry first'"
                data-testid="f-category"></p-select>
      <span class="sf-mu" *ngIf="formIndustry && !formCategories.length" data-testid="no-categories">
        This industry has no category yet. Add one under Categories.</span></div>
    <div class="sf-fld"><label for="cp-code">Code</label>
      <input pInputText id="cp-code" [(ngModel)]="form.code" maxlength="50" data-testid="f-code" />
      <span class="sf-mu">Unique in the category. Left empty, one is made.</span></div>
    <div class="sf-fld span-2"><label class="sf-req" for="cp-name">Name</label>
      <input pInputText id="cp-name" [(ngModel)]="form.name" maxlength="200" data-testid="f-name" /></div>
    <div class="sf-fld span-2"><label for="cp-desc">Description</label>
      <textarea pTextarea id="cp-desc" rows="2" [(ngModel)]="form.description" maxlength="1000" data-testid="f-description"></textarea></div>
    <ng-container *ngIf="medicineForm">
      <div class="sf-fld" *ngFor="let f of medicineFields" [class.span-2]="f.key === 'genericName'">
        <label [for]="'cp-med-' + f.key">{{ f.label }}</label>
        <input pInputText [id]="'cp-med-' + f.key" [(ngModel)]="medicine[f.key]" [attr.maxlength]="f.max" [placeholder]="f.placeholder"
               [attr.data-testid]="'f-med-' + f.key" /></div>
    </ng-container>
    <div class="sf-fld"><label class="sf-req" for="cp-uom">Unit of measure</label>
      <input pInputText id="cp-uom" [(ngModel)]="form.defaultUomCode" maxlength="20" list="catalog-uoms" data-testid="f-uom" />
      <datalist id="catalog-uoms"><option *ngFor="let u of uoms" [value]="u"></option></datalist></div>
    <div class="sf-fld"><label for="cp-sale">Sale price</label>
      <input pInputText id="cp-sale" type="number" min="0" [(ngModel)]="form.defaultSalePrice" data-testid="f-sale" /></div>
    <div class="sf-fld"><label for="cp-cost">Cost price</label>
      <input pInputText id="cp-cost" type="number" min="0" [(ngModel)]="form.defaultCostPrice" data-testid="f-cost" /></div>
    <div class="sf-fld"><label for="cp-mrp">MRP (printed retail price)</label>
      <input pInputText id="cp-mrp" type="number" min="0" [(ngModel)]="form.mrp" data-testid="f-mrp" />
      <span class="sf-mu">Nothing is sold above it.</span></div>
    <div class="sf-fld"><label for="cp-cur" [class.sf-req]="hasPrice">Currency</label>
      <input pInputText id="cp-cur" [(ngModel)]="form.currencyCode" maxlength="5" placeholder="PKR" data-testid="f-currency" />
      <span class="sf-mu">Prices are copied only to organizations with this base currency.</span></div>
    <div class="sf-fld"><label for="cp-tax">Tax code</label><input pInputText id="cp-tax" [(ngModel)]="form.defaultTaxCode" maxlength="20" data-testid="f-tax" /></div>
    <div class="sf-fld"><label for="cp-bar">Barcode</label><input pInputText id="cp-bar" [(ngModel)]="form.defaultBarcode" maxlength="50" data-testid="f-barcode" /></div>
    <div class="sf-fld"><label for="cp-brand">Brand</label><input pInputText id="cp-brand" [(ngModel)]="form.brand" maxlength="100" data-testid="f-brand" /></div>
    <div class="sf-fld"><label for="cp-man">Manufacturer</label><input pInputText id="cp-man" [(ngModel)]="form.manufacturer" maxlength="200" data-testid="f-manufacturer" /></div>
    <div class="sf-fld span-2"><label for="cp-tags">Tags</label>
      <input pInputText id="cp-tags" [(ngModel)]="form.tags" maxlength="500" placeholder="office, chair" data-testid="f-tags" />
      <span class="sf-mu">Separate with commas.</span></div>
    <div class="sf-fld"><label for="cp-min">Minimum stock</label><input pInputText id="cp-min" type="number" min="0" [(ngModel)]="form.defaultMinStock" data-testid="f-min" /></div>
    <div class="sf-fld"><label for="cp-reorder">Reorder quantity</label><input pInputText id="cp-reorder" type="number" min="0" [(ngModel)]="form.defaultReorderQty" data-testid="f-reorder" /></div>
    <div class="sf-fld"><label for="cp-status">Status</label>
      <p-select inputId="cp-status" [options]="statuses" [(ngModel)]="form.status" appendTo="body" data-testid="f-status"></p-select></div>
  </div>
  <div class="ob-note er" *ngIf="dialogError" data-testid="dialog-error"><i class="pi pi-times-circle"></i><div>{{ dialogError }}</div></div>
  <ng-template pTemplate="footer">
    <p-button label="Cancel" [text]="true" (onClick)="dialogOpen = false"></p-button>
    <p-button label="Save" icon="pi pi-save" [disabled]="!canSave" [loading]="saving" (onClick)="save()" data-testid="save"></p-button>
  </ng-template>
</p-dialog>`
})
export class CatalogProductsComponent implements OnInit {
  private readonly api = inject(ProductCatalogAdminService);
  private readonly route = inject(ActivatedRoute);
  private readonly industriesApi = inject(IndustriesService);
  private readonly confirm = inject(ConfirmationService);
  private readonly messages = inject(MessageService);

  @ViewChild('file') fileInput?: ElementRef<HTMLInputElement>;

  readonly tone = statusTone;
  readonly categoriesRoute = CATALOG_ROUTES.categories;
  readonly statuses = CATALOG_PRODUCT_STATUSES;
  readonly statusFilters = [{ label: 'All but deleted', value: '' }, ...[...CATALOG_PRODUCT_STATUSES, 'Deleted'].map(s => ({ label: s, value: s }))];
  /** Suggestions only; any unit code may be typed. */
  readonly uoms = ['EA', 'PCS', 'KG', 'LTR', 'MTR', 'BOX', 'SET', 'PKT', 'PAIR', 'REAM'];

  categories: CatalogCategory[] = [];
  rows: CatalogProduct[] = [];
  total = 0;
  page = 1;
  pageSize = 50;
  categoryId: number | null = null;
  industries: { label: string; value: string }[] = [];
  industry: string | null = null;
  /** Asked first in the form; it decides which categories are offered. */
  formIndustry: string | null = null;
  status = '';
  search = '';
  sortBy = '';
  sortDesc = false;
  loading = false;
  uploading = false;
  error = '';
  excel: CatalogExcelResult | null = null;

  syncOpen = false;

  excelOpen = false;
  excelIndustry: string | null = null;
  excelCategoryId: number | null = null;

  dialogOpen = false;
  editing: CatalogProduct | null = null;
  form: CatalogProductRequest = blank(null);
  medicine: MedicineDetails = {};
  readonly medicineFields = MEDICINE_FIELDS;
  readonly summary = medicineSummary;
  saving = false;
  dialogError = '';

  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  get hasPrice(): boolean { return num(this.form.defaultSalePrice) !== null || num(this.form.defaultCostPrice) !== null || num(this.form.mrp) !== null; }

  categoriesOf(industry: string | null): CatalogCategory[] {
    return industry ? this.categories.filter(c => c.industryCode === industry) : this.categories;
  }

  get formCategories(): CatalogCategory[] { return this.formIndustry ? this.categoriesOf(this.formIndustry) : []; }

  get excelCategories(): CatalogCategory[] { return this.excelIndustry ? this.categoriesOf(this.excelIndustry) : []; }

  /** Starts on whatever the list is filtered to. */
  openImport(): void {
    this.excelIndustry = this.categories.find(c => c.id === this.categoryId)?.industryCode ?? this.industry;
    this.excelCategoryId = this.categoryId;
    this.excelOpen = true;
  }

  industryName(code: string): string { return this.industries.find(i => i.value === code)?.label ?? code; }

  onIndustryFilter(): void {
    if (this.categoryId && !this.categoriesOf(this.industry).some(c => c.id === this.categoryId)) this.categoryId = null;
    this.reload();
  }

  onFormIndustry(): void {
    if (!this.formCategories.some(c => c.id === this.form.catalogCategoryId)) this.form.catalogCategoryId = 0;
  }

  /** Asked only for a category whose industry is a pharmacy one. */
  get medicineForm(): boolean { return !!this.categories.find(c => c.id === this.form.catalogCategoryId)?.hasMedicineFields; }

  get canSave(): boolean {
    return !this.saving && !!this.form.catalogCategoryId && !!this.form.name?.trim() && !!this.form.defaultUomCode?.trim()
      && (!this.hasPrice || !!this.form.currencyCode?.trim());
  }

  ngOnInit(): void {
    this.categoryId = Number(this.route.snapshot?.queryParamMap?.get('categoryId')) || null;
    this.api.categories().subscribe({
      next: r => this.categories = r?.result ?? [],
      error: err => this.error = onboardingError(err, 'The categories could not be loaded.')
    });
    this.industriesApi.list().subscribe({
      next: r => this.industries = (r?.result ?? []).map(i => ({ label: i.name, value: i.code.toUpperCase() })),
      error: err => this.error = onboardingError(err, 'The industries could not be loaded.')
    });
    this.load();
  }

  load(): void {
    this.loading = true;
    this.error = '';
    this.api.products({ categoryId: this.categoryId, industryCode: this.industry, search: this.search.trim(), status: this.status,
      sortBy: this.sortBy, sortDesc: this.sortDesc, page: this.page, pageSize: this.pageSize }).subscribe({
      next: r => { this.loading = false; this.rows = r?.result?.data ?? []; this.total = r?.result?.totalRecords ?? 0; },
      error: err => { this.loading = false; this.error = onboardingError(err, 'The products could not be loaded.'); }
    });
  }

  reload(): void {
    this.page = 1;
    this.load();
  }

  onSearch(): void {
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.reload(), 400);
  }

  onLazy(e: { first?: number | null; rows?: number | null; sortField?: string | string[] | null; sortOrder?: number | null }): void {
    const size = e.rows || this.pageSize;
    const page = Math.floor((e.first ?? 0) / size) + 1;
    const sortBy = typeof e.sortField === 'string' ? e.sortField : '';
    const sortDesc = !!sortBy && e.sortOrder === -1;
    if (page === this.page && size === this.pageSize && sortBy === this.sortBy && sortDesc === this.sortDesc) return;
    this.page = page;
    this.pageSize = size;
    this.sortBy = sortBy;
    this.sortDesc = sortDesc;
    this.load();
  }

  openNew(): void {
    this.editing = null;
    this.form = blank(this.categoryId);
    this.medicine = {};
    this.formIndustry = this.categories.find(c => c.id === this.categoryId)?.industryCode ?? this.industry;
    this.dialogError = '';
    this.dialogOpen = true;
  }

  openEdit(r: CatalogProduct): void {
    this.editing = r;
    const { id, categoryName, industryCode, importCount, sourceTenantName, ...rest } = r;
    this.form = { ...rest };
    this.medicine = { ...r.medicine };
    this.formIndustry = industryCode;
    this.dialogError = '';
    this.dialogOpen = true;
  }

  save(): void {
    if (!this.canSave) return;
    const f = this.form;
    const body: CatalogProductRequest = {
      catalogCategoryId: f.catalogCategoryId,
      code: f.code?.trim() ?? '',
      name: f.name.trim(),
      description: text(f.description),
      defaultUomCode: f.defaultUomCode.trim(),
      defaultSalePrice: num(f.defaultSalePrice),
      defaultCostPrice: num(f.defaultCostPrice),
      mrp: num(f.mrp),
      currencyCode: text(f.currencyCode)?.toUpperCase() ?? null,
      defaultTaxCode: text(f.defaultTaxCode),
      defaultBarcode: text(f.defaultBarcode),
      brand: text(f.brand),
      manufacturer: text(f.manufacturer),
      tags: text(f.tags),
      defaultMinStock: num(f.defaultMinStock),
      defaultReorderQty: num(f.defaultReorderQty),
      status: f.status,
      // Outside a pharmacy category the product's saved details go back as they were.
      medicine: this.medicineForm ? medicinePayload(this.medicine) : f.medicine
    };
    this.saving = true;
    this.dialogError = '';
    const call = this.editing ? this.api.updateProduct(this.editing.id, body) : this.api.createProduct(body);
    call.subscribe({
      next: () => {
        this.saving = false;
        this.dialogOpen = false;
        this.messages.add({ severity: 'success', summary: 'Saved', detail: 'Product saved.' });
        this.load();
      },
      error: err => { this.saving = false; this.dialogError = onboardingError(err, 'The product could not be saved.'); }
    });
  }

  confirmDelete(r: CatalogProduct): void {
    this.confirm.confirm({
      key: 'cat-products',
      header: 'Remove ' + r.name + '?',
      icon: 'pi pi-exclamation-triangle',
      message: 'It is hidden from the catalog. Existing organizations keep their copies. You can restore it later.',
      acceptLabel: 'Remove',
      rejectLabel: 'Keep',
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.remove(r)
    });
  }

  remove(r: CatalogProduct): void {
    this.api.deleteProduct(r.id).subscribe({
      next: () => { this.messages.add({ severity: 'success', summary: 'Removed', detail: r.name + ' was removed from the catalog.' }); this.load(); },
      error: err => this.messages.add({ severity: 'error', summary: 'Not removed', detail: onboardingError(err, 'The product could not be removed.') })
    });
  }

  restore(r: CatalogProduct): void {
    this.api.restoreProduct(r.id).subscribe({
      next: () => { this.messages.add({ severity: 'success', summary: 'Restored', detail: r.name + ' is active again.' }); this.load(); },
      error: err => this.messages.add({ severity: 'error', summary: 'Not restored', detail: onboardingError(err, 'The product could not be restored.') })
    });
  }

  exportExcel(categoryId: number | null = this.categoryId): void {
    const category = this.categories.find(c => c.id === categoryId);
    if (!categoryId) return;
    this.api.exportCategory(categoryId).subscribe({
      next: blob => this.download(blob, `catalog-${(category?.categoryCode ?? 'products').toLowerCase()}.xlsx`),
      error: () => this.messages.add({ severity: 'error', summary: 'Not exported', detail: 'The file could not be made.' })
    });
  }

  download(blob: Blob, name: string): void {
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = name;
    link.click();
    URL.revokeObjectURL(url);
  }

  onFile(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = ''; // so choosing the same file again fires again
    if (file) this.upload(file);
  }

  upload(file: File): void {
    const target = this.excelCategoryId;
    if (!target) return;
    this.uploading = true;
    this.excel = null;
    this.api.importExcel(target, file).subscribe({
      next: r => {
        this.uploading = false;
        this.excelOpen = false;
        this.excel = r?.result ?? null;
        // Show the list the rows went into.
        this.industry = this.excelIndustry;
        this.categoryId = target;
        this.reload();
      },
      error: err => {
        this.uploading = false;
        this.excelOpen = false;
        this.excel = errorResult<CatalogExcelResult>(err);
        this.messages.add({ severity: 'error', summary: 'Not imported', detail: onboardingError(err, 'The file could not be imported.') });
      }
    });
  }
}
