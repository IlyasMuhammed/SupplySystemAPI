import { Component, EventEmitter, Input, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { CheckboxModule } from 'primeng/checkbox';
import { DialogModule } from 'primeng/dialog';
import {
  CatalogImportResult, CatalogPreviewProduct, ProductCatalogService, TenantCatalogCategory
} from '../../../services/product-catalog.service';
import { onboardingError } from '../../onboarding/onboarding.shared';
import { medicineSummary } from '../../../shared/medicine';

/**
 * A51 screen 8: choose the products of one catalog category and copy them into the organization. Used by the catalog
 * browser. Without STOCK_MANAGE (`canImport` false) it is a preview only.
 */
@Component({
  selector: 'app-catalog-import-dialog',
  standalone: true,
  imports: [CommonModule, FormsModule, ButtonModule, CheckboxModule, DialogModule],
  styleUrls: ['../../onboarding/onboarding.scss'],
  template: `
<p-dialog [visible]="!!category" (visibleChange)="onVisible($event)" [modal]="true" [header]="category?.categoryName ?? ''"
          [style]="{ width: '52rem', maxWidth: '96vw' }">
  <div data-testid="import-dialog">
    <div class="sf-empty" *ngIf="loading" data-testid="import-loading"><i class="pi pi-spin pi-spinner"></i> Loading products…</div>
    <div class="ob-note er" *ngIf="error" data-testid="import-error"><i class="pi pi-times-circle"></i><div>{{ error }}</div></div>

    <ng-container *ngIf="result; else choose">
      <div class="ob-note ok" data-testid="import-result"><i class="pi pi-check-circle"></i>
        <div>{{ result.imported }} imported, {{ result.skipped }} skipped.</div></div>
      <ul *ngIf="result.skippedItems.length" data-testid="import-skipped">
        <li *ngFor="let s of result.skippedItems">{{ s.name }}: <span class="ob-mu">{{ s.reason }}</span></li>
      </ul>
    </ng-container>

    <ng-template #choose>
      <ng-container *ngIf="!loading && products.length">
        <div class="ob-note wn" *ngIf="pricesSkipped" data-testid="price-note"><i class="pi pi-info-circle"></i>
          <div>The catalog's prices are in a different currency from yours, so they are not copied. Set your own prices after importing.</div></div>
        <div class="ob-row" style="margin-bottom:.5rem" *ngIf="canImport">
          <p-checkbox [binary]="true" [ngModel]="allSelected" (ngModelChange)="toggleAll($event)" [disabled]="!selectable.length"
                      inputId="cat-all" data-testid="select-all"></p-checkbox>
          <label for="cat-all">Select all</label>
          <span class="ob-grow"></span><span class="ob-mu ob-sm">{{ importedCount }} of {{ products.length }} already imported</span>
        </div>
        <div class="ob-scroll" style="max-height:24rem;overflow-y:auto">
          <table class="ob-matrix" style="width:100%;min-width:34rem">
            <thead><tr><th></th><th style="text-align:left">Product</th><th style="text-align:left">Code</th><th style="text-align:left">Unit</th>
              <th class="ob-num">Suggested price</th></tr></thead>
            <tbody>
              <tr *ngFor="let p of products" [attr.data-testid]="'product-' + p.code" [style.opacity]="p.alreadyImported ? .55 : 1">
                <td class="c">
                  <i class="pi pi-check" *ngIf="p.alreadyImported" title="Already imported" [attr.data-testid]="'imported-' + p.code"></i>
                  <p-checkbox *ngIf="!p.alreadyImported && canImport" [binary]="true" [ngModel]="selected.has(p.catalogProductId)"
                              (ngModelChange)="toggle(p, $event)" [disabled]="p.nameInUse" [ariaLabel]="p.name"
                              [attr.data-testid]="'pick-' + p.code"></p-checkbox>
                </td>
                <td>{{ p.name }}<div class="ob-mu ob-sm" *ngIf="p.brand">{{ p.brand }}</div>
                  <div class="ob-mu ob-sm" *ngIf="summary(p.medicine)" [attr.data-testid]="'med-' + p.code">{{ summary(p.medicine) }}</div>
                  <div class="ob-mu ob-sm" *ngIf="p.nameInUse" [attr.data-testid]="'name-used-' + p.code">You already have a product with this name.</div></td>
                <td class="sf-mono">{{ p.code }}</td>
                <td>{{ p.uomCode }}</td>
                <td class="ob-num">{{ p.suggestedSalePrice == null ? '-' : (p.currencyCode + ' ' + (p.suggestedSalePrice | number:'1.2-2')) }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </ng-container>
      <div class="sf-empty" *ngIf="!loading && !error && !products.length" data-testid="import-empty">This category has no products.</div>
    </ng-template>
  </div>

  <ng-template pTemplate="footer">
    <ng-container *ngIf="result; else actions">
      <p-button [label]="doneLabel" (onClick)="finish()" data-testid="done"></p-button>
    </ng-container>
    <ng-template #actions>
      <p-button [label]="skipLabel" [text]="true" [disabled]="importing" (onClick)="close()" data-testid="skip-import"></p-button>
      <p-button *ngIf="canImport" label="Import all" [outlined]="true" [disabled]="!remaining || importing" [loading]="importing" (onClick)="runImport(null)"
                data-testid="import-all"></p-button>
      <p-button *ngIf="canImport" [label]="'Import selected (' + selected.size + ')'" icon="pi pi-download" [disabled]="!selected.size"
                [loading]="importing" (onClick)="runImport(selectedIds)" data-testid="import-selected"></p-button>
    </ng-template>
  </ng-template>
</p-dialog>`
})
export class CatalogImportDialogComponent {
  private readonly api = inject(ProductCatalogService);
  readonly summary = medicineSummary;

  /** The category to show; null keeps the dialog closed. */
  @Input() set category(value: TenantCatalogCategory | null) {
    this._category = value;
    if (value) this.load(value.id);
  }
  get category(): TenantCatalogCategory | null { return this._category; }

  @Input() canImport = true;

  @Input() skipLabel = "Skip, I'll add my own";
  @Input() doneLabel = 'Done';

  /** Something was imported, so counts shown outside are stale. */
  @Output() imported = new EventEmitter<CatalogImportResult>();
  /** The dialog closed. `done` is true when the user finished after an import. */
  @Output() closed = new EventEmitter<{ done: boolean }>();

  private _category: TenantCatalogCategory | null = null;
  products: CatalogPreviewProduct[] = [];
  selected = new Set<number>();
  result: CatalogImportResult | null = null;
  loading = false;
  importing = false;
  error = '';

  get selectable(): CatalogPreviewProduct[] { return this.products.filter(p => !p.alreadyImported && !p.nameInUse); }
  get selectedIds(): number[] { return [...this.selected]; }
  get allSelected(): boolean { return !!this.selectable.length && this.selected.size === this.selectable.length; }
  get importedCount(): number { return this.products.filter(p => p.alreadyImported).length; }
  get remaining(): number { return this.products.length - this.importedCount; }
  get pricesSkipped(): boolean {
    return this.products.some(p => !p.pricesWillBeCopied && (p.suggestedSalePrice != null || p.suggestedCostPrice != null));
  }

  private load(id: number): void {
    this.products = [];
    this.selected = new Set();
    this.result = null;
    this.error = '';
    this.loading = true;
    this.api.preview(id).subscribe({
      next: r => { this.loading = false; this.products = r?.result ?? []; },
      error: err => { this.loading = false; this.error = onboardingError(err, 'The products could not be loaded.'); }
    });
  }

  toggle(p: CatalogPreviewProduct, on: boolean): void {
    if (on) this.selected.add(p.catalogProductId); else this.selected.delete(p.catalogProductId);
  }

  toggleAll(on: boolean): void {
    this.selected = new Set(on ? this.selectable.map(p => p.catalogProductId) : []);
  }

  runImport(ids: number[] | null): void {
    if (!this.category || this.importing) return;
    this.importing = true;
    this.error = '';
    this.api.import(this.category.id, ids).subscribe({
      next: r => {
        this.importing = false;
        this.result = r?.result ?? null;
        if (this.result) this.imported.emit(this.result);
      },
      error: err => { this.importing = false; this.error = onboardingError(err, 'The products could not be imported.'); }
    });
  }

  onVisible(visible: boolean): void {
    if (!visible) this.close();
  }

  close(): void { this.emitClosed(false); }
  finish(): void { this.emitClosed(true); }

  private emitClosed(done: boolean): void {
    if (!this._category) return;
    this._category = null;
    this.closed.emit({ done });
  }
}
