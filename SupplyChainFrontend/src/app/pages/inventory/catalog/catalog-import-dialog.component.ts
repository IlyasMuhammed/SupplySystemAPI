import { Component, EventEmitter, Input, OnDestroy, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { CheckboxModule } from 'primeng/checkbox';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { PaginatorModule, PaginatorState } from 'primeng/paginator';
import { Subscription } from 'rxjs';
import {
  CatalogImportResult, CatalogPreviewProduct, ProductCatalogService, TenantCatalogCategory
} from '../../../services/product-catalog.service';
import { onboardingError } from '../../onboarding/onboarding.shared';
import { medicineSummary } from '../../../shared/medicine';
import { LabelPipe, Labels } from '../../../layout/labels/labels';

const PAGE_SIZE = 100;
/** A large import can skip thousands of products; only the first ones are listed. */
const SKIPPED_SHOWN = 100;

/**
 * A51 screen 8: choose the products of one catalog category and copy them into the organization. Used by the catalog
 * browser. Without STOCK_MANAGE (`canImport` false) it is a preview only.
 */
@Component({
  selector: 'app-catalog-import-dialog',
  standalone: true,
  imports: [CommonModule, FormsModule, ButtonModule, CheckboxModule, DialogModule, InputTextModule, PaginatorModule, LabelPipe],
  styleUrls: ['../../onboarding/onboarding.scss'],
  template: `
<p-dialog [visible]="!!category" (visibleChange)="onVisible($event)" [modal]="true" [header]="category?.categoryName ?? ''"
          [style]="{ width: '52rem', maxWidth: '96vw' }">
  <div data-testid="import-dialog">
    <div class="ob-note er" *ngIf="error" data-testid="import-error"><i class="pi pi-times-circle"></i><div>{{ error }}</div></div>

    <ng-container *ngIf="result; else choose">
      <div class="ob-note ok" data-testid="import-result"><i class="pi pi-check-circle"></i>
        <div>{{ 'catalog.result' | label: { n: (result.imported | number)!, skipped: (result.skipped | number)! } }}</div></div>
      <ul *ngIf="result.skippedItems.length" data-testid="import-skipped">
        <li *ngFor="let s of skippedShown">{{ s.name }}: <span class="ob-mu">{{ s.reason }}</span></li>
        <li class="ob-mu" *ngIf="result.skippedItems.length > skippedShown.length" data-testid="import-skipped-more">
          {{ 'stock.andMore' | label: { n: (result.skippedItems.length - skippedShown.length | number)! } }}</li>
      </ul>
    </ng-container>

    <ng-template #choose>
      <input pInputText style="width:100%;margin-bottom:.5rem" *ngIf="categoryTotal || search" [ngModel]="search" (ngModelChange)="onSearch($event)"
             [placeholder]="'catalog.search' | label" [attr.aria-label]="'catalog.search' | label" data-testid="import-search" />
      <div class="ob-row" style="margin-bottom:.5rem" *ngIf="categoryTotal">
        <ng-container *ngIf="canImport">
          <p-checkbox [binary]="true" [ngModel]="allSelected" (ngModelChange)="toggleAll($event)" [disabled]="loading || !selectable.length"
                      inputId="cat-all" data-testid="select-all"></p-checkbox>
          <label for="cat-all">{{ 'catalog.pickPage' | label }}</label>
          <span class="ob-sm" data-testid="selected-count" *ngIf="selected.size">{{ 'catalog.picked' | label: { n: (selected.size | number)! } }}</span>
          <p-button *ngIf="selected.size" [label]="'catalog.clear' | label" [text]="true" size="small" (onClick)="clearSelection()" data-testid="clear-selection"></p-button>
        </ng-container>
        <span class="ob-grow"></span>
        <span class="ob-mu ob-sm" data-testid="import-counts"><ng-container *ngIf="search">{{ 'catalog.match' | label: { n: (total | number)! } }} · </ng-container>{{ 'catalog.counts' | label: { n: (importedTotal | number)!, total: (categoryTotal | number)! } }}</span>
      </div>
      <div class="sf-empty" *ngIf="loading" data-testid="import-loading"><i class="pi pi-spin pi-spinner"></i> {{ 'stock.loading' | label }}</div>
      <ng-container *ngIf="!loading && products.length">
        <div class="ob-note wn" *ngIf="pricesSkipped" data-testid="price-note"><i class="pi pi-info-circle"></i>
          <div>{{ 'catalog.otherMoney' | label }}</div></div>
        <div class="ob-scroll" style="max-height:24rem;overflow-y:auto">
          <table class="ob-matrix" style="width:100%;min-width:34rem">
            <thead><tr><th></th><th style="text-align:left">{{ 'stock.item' | label }}</th><th style="text-align:left">{{ 'list.code' | label }}</th><th style="text-align:left">{{ 'product.unit' | label }}</th>
              <th class="ob-num">{{ 'catalog.price' | label }}</th></tr></thead>
            <tbody>
              <tr *ngFor="let p of products" [attr.data-testid]="'product-' + p.code" [style.opacity]="p.alreadyImported ? .55 : 1">
                <td class="c">
                  <i class="pi pi-check" *ngIf="p.alreadyImported" [title]="'catalog.already' | label" [attr.data-testid]="'imported-' + p.code"></i>
                  <p-checkbox *ngIf="!p.alreadyImported && canImport" [binary]="true" [ngModel]="selected.has(p.catalogProductId)"
                              (ngModelChange)="toggle(p, $event)" [disabled]="p.nameInUse" [ariaLabel]="p.name"
                              [attr.data-testid]="'pick-' + p.code"></p-checkbox>
                </td>
                <td>{{ p.name }}<div class="ob-mu ob-sm" *ngIf="p.brand">{{ p.brand }}</div>
                  <div class="ob-mu ob-sm" *ngIf="summary(p.medicine)" [attr.data-testid]="'med-' + p.code">{{ summary(p.medicine) }}</div>
                  <div class="ob-mu ob-sm" *ngIf="p.nameInUse" [attr.data-testid]="'name-used-' + p.code">{{ 'catalog.sameName' | label }}</div></td>
                <td class="sf-mono">{{ p.code }}</td>
                <td>{{ p.uomCode }}</td>
                <td class="ob-num">{{ p.suggestedSalePrice == null ? '-' : (p.currencyCode + ' ' + (p.suggestedSalePrice | number:'1.2-2')) }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </ng-container>
      <div class="sf-empty" *ngIf="!loading && !error && !products.length" data-testid="import-empty">
        {{ (categoryTotal ? 'list.noMatch' : 'catalog.noneHere') | label }}</div>
      <p-paginator *ngIf="total > pageSize" [rows]="pageSize" [first]="(page - 1) * pageSize" [totalRecords]="total" [showCurrentPageReport]="true"
                   [currentPageReportTemplate]="'list.range' | label" (onPageChange)="onPage($event)" data-testid="import-pages"></p-paginator>
      <p class="ob-mu ob-sm" *ngIf="canImport && tooManyForAll" data-testid="import-all-limit">
        {{ 'catalog.tooMany' | label }}</p>
      <p class="ob-mu ob-sm" *ngIf="canImport && search && remaining && !tooManyForAll" data-testid="import-all-note">
        {{ 'catalog.wholeNote' | label }}</p>
    </ng-template>
  </div>

  <ng-template pTemplate="footer">
    <ng-container *ngIf="result; else actions">
      <p-button [label]="doneLabel || ('list.done' | label)" (onClick)="finish()" data-testid="done"></p-button>
    </ng-container>
    <ng-template #actions>
      <p-button [label]="skipLabel || ('catalog.skip' | label)" [text]="true" [disabled]="importing" (onClick)="close()" data-testid="skip-import"></p-button>
      <p-button *ngIf="canImport" [label]="'catalog.whole' | label: { n: (remaining | number)! }" [outlined]="true" [disabled]="!remaining || tooManyForAll || importing"
                [loading]="importing" (onClick)="runImport(null)"
                data-testid="import-all"></p-button>
      <p-button *ngIf="canImport" [label]="'catalog.selected' | label: { n: selected.size }" icon="pi pi-download" [disabled]="!selected.size"
                [loading]="importing" (onClick)="runImport(selectedIds)" data-testid="import-selected"></p-button>
    </ng-template>
  </ng-template>
</p-dialog>`
})
export class CatalogImportDialogComponent implements OnDestroy {
  private readonly labels = inject(Labels);
  private readonly api = inject(ProductCatalogService);
  readonly summary = medicineSummary;

  /** The category to show; null keeps the dialog closed. */
  @Input() set category(value: TenantCatalogCategory | null) {
    this._category = value;
    if (value) this.load(value.id);
  }
  get category(): TenantCatalogCategory | null { return this._category; }

  @Input() canImport = true;

  @Input() skipLabel = '';
  @Input() doneLabel = '';

  /** Something was imported, so counts shown outside are stale. */
  @Output() imported = new EventEmitter<CatalogImportResult>();
  /** The dialog closed. `done` is true when the user finished after an import. */
  @Output() closed = new EventEmitter<{ done: boolean }>();

  private _category: TenantCatalogCategory | null = null;
  private request: Subscription | null = null;
  private searchTimer: ReturnType<typeof setTimeout> | null = null;
  readonly pageSize = PAGE_SIZE;
  /** The current page only; the selection is kept across pages and searches. */
  products: CatalogPreviewProduct[] = [];
  selected = new Set<number>();
  search = '';
  page = 1;
  total = 0;
  categoryTotal = 0;
  importedTotal = 0;
  result: CatalogImportResult | null = null;
  loading = false;
  importing = false;
  error = '';

  get selectable(): CatalogPreviewProduct[] { return this.products.filter(p => !p.alreadyImported && !p.nameInUse); }
  get selectedIds(): number[] { return [...this.selected]; }
  get allSelected(): boolean { return !!this.selectable.length && this.selectable.every(p => this.selected.has(p.catalogProductId)); }
  /** Over the whole category, not the page. */
  get remaining(): number { return Math.max(0, this.categoryTotal - this.importedTotal); }
  /** The server copies at most this many in one request. */
  get tooManyForAll(): boolean { return this.remaining > 2000; }
  get skippedShown(): CatalogImportResult['skippedItems'] { return this.result?.skippedItems.slice(0, SKIPPED_SHOWN) ?? []; }
  get pricesSkipped(): boolean {
    return this.products.some(p => !p.pricesWillBeCopied && (p.suggestedSalePrice != null || p.suggestedCostPrice != null));
  }

  private load(id: number): void {
    this.cancel();
    this.selected = new Set();
    this.result = null;
    this.search = '';
    this.page = 1;
    this.total = this.categoryTotal = this.importedTotal = 0;
    this.fetch(id);
  }

  private fetch(id: number): void {
    this.request?.unsubscribe(); // a slow earlier page must not overwrite this one
    this.products = [];
    this.error = '';
    this.loading = true;
    this.request = this.api.preview(id, this.search.trim(), this.page, this.pageSize).subscribe({
      next: r => {
        this.loading = false;
        this.products = r?.result?.items ?? [];
        this.total = r?.result?.total ?? 0;
        this.categoryTotal = r?.result?.categoryTotal ?? 0;
        this.importedTotal = r?.result?.importedTotal ?? 0;
      },
      error: err => { this.loading = false; this.error = onboardingError(err, this.labels.get('catalog.itemsFailed')); }
    });
  }

  onSearch(value: string): void {
    this.search = value;
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => {
      this.page = 1;
      if (this.category) this.fetch(this.category.id);
    }, 400);
  }

  onPage(e: PaginatorState): void {
    this.page = Math.floor((e.first ?? 0) / this.pageSize) + 1;
    if (this.category) this.fetch(this.category.id);
  }

  private cancel(): void {
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = null;
    this.request?.unsubscribe();
    this.request = null;
  }

  ngOnDestroy(): void { this.cancel(); }

  toggle(p: CatalogPreviewProduct, on: boolean): void {
    if (on) this.selected.add(p.catalogProductId); else this.selected.delete(p.catalogProductId);
  }

  /** The products of the page shown; what was picked elsewhere stays. */
  toggleAll(on: boolean): void {
    this.selectable.forEach(p => this.toggle(p, on));
  }

  clearSelection(): void { this.selected = new Set(); }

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
      error: err => { this.importing = false; this.error = onboardingError(err, this.labels.get('catalog.importFailed')); }
    });
  }

  onVisible(visible: boolean): void {
    if (!visible) this.close();
  }

  close(): void { this.emitClosed(false); }
  finish(): void { this.emitClosed(true); }

  private emitClosed(done: boolean): void {
    if (!this._category) return;
    this.cancel();
    this._category = null;
    this.closed.emit({ done });
  }
}
