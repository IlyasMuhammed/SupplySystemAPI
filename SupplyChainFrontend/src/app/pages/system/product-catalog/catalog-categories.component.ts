import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { CheckboxModule } from 'primeng/checkbox';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { ConfirmationService, MessageService } from 'primeng/api';
import { CatalogCategory, CatalogCategoryRequest, ProductCatalogAdminService, inTreeOrder } from '../../../services/product-catalog.service';
import { IndustriesService } from '../../../services/industries.service';
import { FLOW } from '../../../shared/flow';
import { onboardingError } from '../../onboarding/onboarding.shared';
import { CATALOG_ROUTES } from './catalog-admin.shared';

const blank = (industryCode: string | null): CatalogCategoryRequest => ({
  industryCode: industryCode ?? '', categoryCode: '', categoryName: '', parentCategoryCode: null,
  description: null, iconName: null, isActive: true, sortOrder: 0, autoAddToNewOrganizations: true
});

/** A51 screen 2: the catalog categories. The industry and code of a category are fixed once it is saved. */
@Component({
  selector: 'app-catalog-categories',
  standalone: true,
  imports: [CommonModule, FormsModule, ButtonModule, CheckboxModule, ConfirmDialogModule, DialogModule, InputTextModule, SelectModule,
    TableModule, ToastModule, TooltipModule, ...FLOW],
  providers: [ConfirmationService, MessageService],
  styleUrls: ['../../onboarding/onboarding.scss'],
  template: `
<p-toast></p-toast>
<p-confirmDialog key="cat-categories"></p-confirmDialog>
<sf-page [crumbs]="['System Administration', 'Product Catalog', 'Categories']">
  <div sfCmd class="sf-cmd" role="toolbar" aria-label="Commands">
    <p-button label="Add category" icon="pi pi-plus" (onClick)="openNew()" data-testid="new"></p-button>
    <span class="sf-end"><p-button label="Refresh" icon="pi pi-refresh" [text]="true" [loading]="loading" (onClick)="load()"></p-button></span>
  </div>
  <div class="sf-body">
    <div class="sf-lr-head">
      <div><h1>Catalog categories <span class="sf-count">{{ rows.length }}</span></h1>
        <div class="sf-sub">An organization sees the active categories of its industry.</div></div>
      <div class="sf-filters">
        <p-select [options]="industries" optionLabel="label" optionValue="value" [(ngModel)]="industry" (onChange)="load()"
                  [showClear]="true" placeholder="All industries" appendTo="body" data-testid="industry-filter"></p-select>
      </div>
    </div>
    <div class="ob-note er" *ngIf="error" data-testid="error"><i class="pi pi-exclamation-triangle"></i>
      <div class="grow">{{ error }}</div><p-button label="Retry" size="small" [text]="true" (onClick)="load()"></p-button></div>
    <div class="sf-card p0 ob-scroll">
      <p-table [value]="rows" [loading]="loading" dataKey="id" [tableStyle]="{ 'min-width': '52rem' }">
        <ng-template pTemplate="header">
          <tr><th pSortableColumn="categoryCode">Code</th><th pSortableColumn="categoryName">Name</th><th pSortableColumn="industryCode">Industry</th>
            <th pSortableColumn="productCount">Products</th><th>Status</th><th pSortableColumn="sortOrder">Order</th><th style="width:11rem"></th></tr>
        </ng-template>
        <ng-template pTemplate="body" let-r>
          <tr [attr.data-testid]="'row-' + r.categoryCode">
            <td class="sf-mono">{{ r.categoryCode }}</td>
            <td [style.padding-left.rem]="1 + (r.depth || 0) * 1.5" [attr.data-depth]="r.depth || 0">
              <i class="pi pi-angle-right ob-mu" *ngIf="r.depth"></i> {{ r.categoryName }}<div class="ob-mu ob-sm" *ngIf="r.description">{{ r.description }}</div></td>
            <td>{{ r.industryCode }}</td>
            <td>{{ r.productCount }}</td>
            <td><span class="sf-pill" [ngClass]="r.isActive ? 'ok' : ''">{{ r.isActive ? 'Active' : 'Inactive' }}</span>
              <span class="sf-pill" *ngIf="!r.autoAddToNewOrganizations" [attr.data-testid]="'manual-' + r.categoryCode"
                    pTooltip="Not added to new organizations automatically">Manual only</span></td>
            <td>{{ r.sortOrder }}</td>
            <td>
              <p-button icon="pi pi-box" [text]="true" size="small" ariaLabel="View products" pTooltip="View products"
                        (onClick)="viewProducts(r)" [attr.data-testid]="'products-' + r.categoryCode"></p-button>
              <p-button icon="pi pi-pencil" [text]="true" size="small" ariaLabel="Edit" (onClick)="openEdit(r)"
                        [attr.data-testid]="'edit-' + r.categoryCode"></p-button>
              <p-button icon="pi pi-trash" [text]="true" size="small" severity="danger" ariaLabel="Delete" (onClick)="confirmDelete(r)"
                        [attr.data-testid]="'delete-' + r.categoryCode"></p-button>
            </td>
          </tr>
        </ng-template>
        <ng-template pTemplate="emptymessage"><tr><td colspan="7" class="sf-empty" data-testid="empty">No categories.</td></tr></ng-template>
      </p-table>
    </div>
  </div>
</sf-page>

<p-dialog [(visible)]="dialogOpen" [modal]="true" [header]="editing ? 'Edit category' : 'Add category'" [style]="{ width: '40rem', maxWidth: '96vw' }">
  <div class="sf-fields" data-testid="dialog">
    <div class="sf-fld">
      <label class="sf-req" for="cc-ind">Industry</label>
      <p-select inputId="cc-ind" [options]="industries" optionLabel="label" optionValue="value" [(ngModel)]="form.industryCode"
                [disabled]="!!editing" appendTo="body" placeholder="Choose" data-testid="f-industry"></p-select>
    </div>
    <div class="sf-fld">
      <label class="sf-req" for="cc-code">Code</label>
      <input pInputText id="cc-code" [(ngModel)]="form.categoryCode" maxlength="20" [disabled]="!!editing" placeholder="OFF-FURN" data-testid="f-code" />
      <span class="sf-mu">Cannot be changed later.</span>
    </div>
    <div class="sf-fld span-2">
      <label class="sf-req" for="cc-name">Name</label>
      <input pInputText id="cc-name" [(ngModel)]="form.categoryName" maxlength="200" data-testid="f-name" />
    </div>
    <div class="sf-fld span-2">
      <label for="cc-desc">Description</label>
      <input pInputText id="cc-desc" [(ngModel)]="form.description" maxlength="500" data-testid="f-description" />
    </div>
    <div class="sf-fld">
      <label for="cc-icon">Icon name</label>
      <input pInputText id="cc-icon" [(ngModel)]="form.iconName" maxlength="50" placeholder="pi-box" data-testid="f-icon" />
    </div>
    <div class="sf-fld">
      <label for="cc-order">Sort order</label>
      <input pInputText id="cc-order" type="number" [(ngModel)]="form.sortOrder" data-testid="f-sort" />
    </div>
    <div class="sf-fld">
      <div class="ob-row"><p-checkbox [binary]="true" [(ngModel)]="form.isActive" inputId="cc-active" data-testid="f-active"></p-checkbox>
        <label for="cc-active">Active</label></div>
    </div>
    <div class="sf-fld span-2">
      <div class="ob-row"><p-checkbox [binary]="true" [(ngModel)]="form.autoAddToNewOrganizations" inputId="cc-auto" data-testid="f-auto-add"></p-checkbox>
        <label for="cc-auto">Add to new organizations automatically</label></div>
      <span class="sf-mu">When off, its products and those of its sub-categories are copied only when someone imports them.</span>
    </div>
  </div>
  <div class="ob-note er" *ngIf="dialogError" data-testid="dialog-error"><i class="pi pi-times-circle"></i><div>{{ dialogError }}</div></div>
  <ng-template pTemplate="footer">
    <p-button label="Cancel" [text]="true" (onClick)="dialogOpen = false"></p-button>
    <p-button label="Save" icon="pi pi-save" [disabled]="!canSave" [loading]="saving" (onClick)="save()" data-testid="save"></p-button>
  </ng-template>
</p-dialog>`
})
export class CatalogCategoriesComponent implements OnInit {
  private readonly api = inject(ProductCatalogAdminService);
  private readonly industriesApi = inject(IndustriesService);
  private readonly confirm = inject(ConfirmationService);
  private readonly messages = inject(MessageService);
  private readonly router = inject(Router);

  /** In tree order: a category is followed by its sub-categories. */
  rows: (CatalogCategory & { depth?: number })[] = [];
  industries: { label: string; value: string }[] = [];
  industry: string | null = null;
  loading = false;
  error = '';

  dialogOpen = false;
  editing: CatalogCategory | null = null;
  form: CatalogCategoryRequest = blank(null);
  saving = false;
  dialogError = '';

  get canSave(): boolean {
    return !this.saving && !!this.form.industryCode && this.form.categoryCode.trim().length > 0 && this.form.categoryName.trim().length > 0;
  }

  ngOnInit(): void {
    this.industriesApi.list().subscribe({
      next: r => this.industries = (r?.result ?? []).map(i => ({ label: i.name, value: i.code.toUpperCase() })),
      error: err => this.error = onboardingError(err, 'The industries could not be loaded.')
    });
    this.load();
  }

  load(): void {
    this.loading = true;
    this.error = '';
    this.api.categories(this.industry).subscribe({
      next: r => { this.loading = false; this.rows = inTreeOrder(r?.result ?? []); },
      error: err => { this.loading = false; this.error = onboardingError(err, 'The categories could not be loaded.'); }
    });
  }

  openNew(): void {
    this.editing = null;
    this.form = blank(this.industry);
    this.dialogError = '';
    this.dialogOpen = true;
  }

  openEdit(r: CatalogCategory): void {
    this.editing = r;
    this.form = {
      industryCode: r.industryCode, categoryCode: r.categoryCode, categoryName: r.categoryName, parentCategoryCode: r.parentCategoryCode,
      description: r.description, iconName: r.iconName, isActive: r.isActive, sortOrder: r.sortOrder,
      autoAddToNewOrganizations: r.autoAddToNewOrganizations
    };
    this.dialogError = '';
    this.dialogOpen = true;
  }

  save(): void {
    if (!this.canSave) return;
    const body: CatalogCategoryRequest = {
      ...this.form,
      categoryCode: this.form.categoryCode.trim(),
      categoryName: this.form.categoryName.trim(),
      description: this.form.description?.trim() || null,
      iconName: this.form.iconName?.trim() || null,
      sortOrder: Number(this.form.sortOrder) || 0
    };
    this.saving = true;
    this.dialogError = '';
    const call = this.editing ? this.api.updateCategory(this.editing.id, body) : this.api.createCategory(body);
    call.subscribe({
      next: () => {
        this.saving = false;
        this.dialogOpen = false;
        this.messages.add({ severity: 'success', summary: 'Saved', detail: 'Category saved.' });
        this.load();
      },
      error: err => { this.saving = false; this.dialogError = onboardingError(err, 'The category could not be saved.'); }
    });
  }

  viewProducts(r: CatalogCategory): void {
    this.router.navigate([CATALOG_ROUTES.products], { queryParams: { categoryId: r.id } });
  }

  confirmDelete(r: CatalogCategory): void {
    this.confirm.confirm({
      key: 'cat-categories',
      header: 'Delete ' + r.categoryName + '?',
      icon: 'pi pi-exclamation-triangle',
      message: 'A category with products cannot be deleted. Make it inactive to hide it instead.',
      acceptLabel: 'Delete',
      rejectLabel: 'Keep',
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.remove(r)
    });
  }

  remove(r: CatalogCategory): void {
    this.api.deleteCategory(r.id).subscribe({
      next: () => {
        this.rows = this.rows.filter(x => x.id !== r.id);
        this.messages.add({ severity: 'success', summary: 'Deleted', detail: r.categoryName + ' was deleted.' });
      },
      error: err => this.messages.add({ severity: 'error', summary: 'Not deleted', detail: onboardingError(err, 'The category could not be deleted.') })
    });
  }
}
