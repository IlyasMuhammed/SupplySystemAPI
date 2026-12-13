import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { ProgressBarModule } from 'primeng/progressbar';
import { ToastModule } from 'primeng/toast';
import { ToggleSwitchModule } from 'primeng/toggleswitch';
import { MessageService } from 'primeng/api';
import {
  CatalogImportHistoryRow, ProductCatalogService, TenantCatalogCategory, asUtc, inTreeOrder
} from '../../../services/product-catalog.service';
import { AuthService } from '../../service/auth.service';
import { FLOW } from '../../../shared/flow';
import { onboardingError } from '../../onboarding/onboarding.shared';
import { CatalogImportDialogComponent } from './catalog-import-dialog.component';

/** The history endpoint sends no more rows than this. */
export const HISTORY_LIMIT = 1000;
const NAMES_SHOWN = 20;

export interface ImportBatch { key: string; at: string; category: string; by: string; products: CatalogImportHistoryRow[]; }

/** A batch is one import: the same category, person and minute. */
export function importBatches(rows: CatalogImportHistoryRow[]): ImportBatch[] {
  const batches = new Map<string, ImportBatch>();
  for (const r of rows ?? []) {
    const key = `${r.importedAt.slice(0, 16)}|${r.categoryName}|${r.importedBy}`;
    let batch = batches.get(key);
    if (!batch) batches.set(key, batch = { key, at: r.importedAt, category: r.categoryName, by: r.importedBy, products: [] });
    batch.products.push(r);
  }
  return [...batches.values()];
}

/**
 * A51 screens 7 and 9: the catalog categories for the organization's industry, with the import history, and the
 * organization's choice to share its own new products with the catalog (off until an administrator turns it on).
 */
@Component({
  selector: 'app-catalog-browser',
  standalone: true,
  imports: [CommonModule, FormsModule, ButtonModule, ProgressBarModule, ToastModule, ToggleSwitchModule, ...FLOW, CatalogImportDialogComponent],
  providers: [MessageService],
  styleUrls: ['../../onboarding/onboarding.scss'],
  template: `
<p-toast></p-toast>
<sf-page [crumbs]="['Inventory', 'Products', 'Standard catalog']">
  <div sfCmd class="sf-cmd" role="toolbar" aria-label="Commands">
    <p-button label="My products" icon="pi pi-box" [text]="true" (onClick)="toProducts()" data-testid="to-products"></p-button>
    <span class="sf-end"><p-button label="Refresh" icon="pi pi-refresh" [text]="true" [loading]="loading" (onClick)="load()"></p-button></span>
  </div>
  <div class="sf-body">
    <div class="sf-lr-head">
      <div><h1>Standard product catalog</h1>
        <div class="sf-sub">Copy ready-made products into your inventory. A copy is yours: edit it as you like.</div></div>
      <div class="sf-filters">
        <button type="button" class="sf-chip" [class.on]="tab === 'catalog'" (click)="tab = 'catalog'" data-testid="tab-catalog">Catalog</button>
        <button type="button" class="sf-chip" [class.on]="tab === 'history'" (click)="showHistory()" data-testid="tab-history">Import history</button>
      </div>
    </div>

    <div class="ob-note er" *ngIf="error" data-testid="error"><i class="pi pi-exclamation-triangle"></i>
      <div class="grow">{{ error }}</div><p-button label="Retry" size="small" [text]="true" (onClick)="load()"></p-button></div>

    <ng-container *ngIf="tab === 'catalog'">
      <div class="sf-card sf-empty" *ngIf="loading && !categories.length"><i class="pi pi-spin pi-spinner"></i> Loading…</div>
      <div class="sf-card sf-empty" *ngIf="!loading && !error && !categories.length" data-testid="empty">
        There are no standard products for your industry yet.</div>

      <div class="ob-cards">
        <section class="sf-card" *ngFor="let c of categories" [attr.data-testid]="'category-' + c.categoryCode">
          <div class="sf-ch">
            <h2><i class="pi pi-angle-right ob-mu" *ngIf="c.depth" [attr.data-testid]="'child-' + c.categoryCode"></i> {{ c.categoryName }}</h2>
            <span class="sf-pill ok" *ngIf="isComplete(c)" [attr.data-testid]="'full-' + c.categoryCode">Fully imported</span>
          </div>
          <p class="ob-mu ob-sm" *ngIf="c.depth">In {{ parentName(c) }}</p>
          <p class="ob-mu ob-sm">{{ c.description || ((c.productCount | number) + ' products') }}</p>
          <p class="ob-sm" [attr.data-testid]="'progress-' + c.categoryCode">{{ c.importedCount | number }} of {{ c.productCount | number }} imported</p>
          <p-progressbar [value]="percent(c)" [showValue]="false" [style]="{ height: '6px' }"></p-progressbar>
          <div class="ob-row" style="margin-top:.75rem">
            <p-button [label]="canImport && !isComplete(c) ? 'Import' : 'View'" size="small" [outlined]="!canImport || isComplete(c)"
                      (onClick)="open = c" [attr.data-testid]="'open-' + c.categoryCode"></p-button>
          </div>
        </section>
      </div>

      <section class="sf-card" *ngIf="shareSuggestions !== null" data-testid="share">
        <div class="ob-row">
          <p-toggleswitch [ngModel]="shareSuggestions" (ngModelChange)="saveSharing($event)" [disabled]="!canChangeSharing || savingShare"
                          inputId="cat-share" data-testid="share-toggle"></p-toggleswitch>
          <label for="cat-share">Suggest our new products for the standard catalog</label>
        </div>
        <p class="ob-mu ob-sm">When on, the name, code, description, unit, barcode and brand of a product you add are sent to the platform
          for review, and may then be offered to other organizations. Prices, stock and suppliers are never sent. Off unless you turn it on.</p>
        <p class="ob-mu ob-sm" *ngIf="!canChangeSharing">Only an organization administrator can change this.</p>
      </section>
    </ng-container>

    <ng-container *ngIf="tab === 'history'">
      <div class="sf-card sf-empty" *ngIf="historyLoading"><i class="pi pi-spin pi-spinner"></i> Loading…</div>
      <div class="sf-card sf-empty" *ngIf="!historyLoading && !batches.length" data-testid="history-empty">Nothing imported yet.</div>
      <p class="ob-mu ob-sm" *ngIf="!historyLoading && historyCapped" data-testid="history-capped">
        Only the latest {{ historyLimit | number }} imported products are listed, so the oldest import shown may be incomplete.</p>
      <div class="sf-card p0 ob-scroll" *ngIf="!historyLoading && batches.length">
        <table class="ob-matrix" style="width:100%;min-width:40rem">
          <thead><tr><th style="text-align:left">Date</th><th style="text-align:left">Category</th><th style="text-align:left">Products imported</th>
            <th style="text-align:left">Imported by</th></tr></thead>
          <tbody>
            <tr *ngFor="let b of batches" data-testid="batch">
              <td>{{ utc(b.at) | date:'d MMM y, HH:mm' }}</td>
              <td>{{ b.category }}</td>
              <td><b>{{ b.products.length | number }}</b>
                <div class="ob-mu ob-sm">{{ names(b) }}</div></td>
              <td>{{ b.by }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </ng-container>
  </div>
</sf-page>

<app-catalog-import-dialog [category]="open" [canImport]="canImport" doneLabel="Go to my products"
                           (imported)="load()" (closed)="onClosed($event)"></app-catalog-import-dialog>`
})
export class CatalogBrowserComponent implements OnInit {
  private readonly api = inject(ProductCatalogService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly messages = inject(MessageService);

  readonly utc = asUtc;
  tab: 'catalog' | 'history' = 'catalog';
  /** In tree order: a category is followed by its sub-categories. */
  categories: (TenantCatalogCategory & { depth?: number })[] = [];
  loading = false;
  error = '';
  open: TenantCatalogCategory | null = null;
  batches: ImportBatch[] = [];
  historyLoading = false;
  historyCapped = false;
  readonly historyLimit = HISTORY_LIMIT;
  shareSuggestions: boolean | null = null;
  savingShare = false;

  get canImport(): boolean { return this.auth.hasPermission('STOCK_MANAGE'); }
  get canChangeSharing(): boolean { return this.auth.hasPermission('SETUP_WIZARD_RUN'); }

  ngOnInit(): void {
    this.load();
    this.api.settings().subscribe({
      next: r => this.shareSuggestions = !!r?.result?.shareSuggestions,
      error: () => this.shareSuggestions = null
    });
  }

  load(): void {
    this.loading = true;
    this.error = '';
    this.api.categories().subscribe({
      next: r => { this.loading = false; this.categories = inTreeOrder(r?.result ?? []); },
      error: err => { this.loading = false; this.error = onboardingError(err, 'The catalog could not be loaded.'); }
    });
  }

  isComplete(c: TenantCatalogCategory): boolean { return c.importedCount >= c.productCount; }

  /** The name of the category this one sits under. */
  parentName(c: TenantCatalogCategory): string {
    const code = c.parentCategoryCode?.toUpperCase();
    return this.categories.find(p => p.industryCode === c.industryCode && p.categoryCode.toUpperCase() === code)?.categoryName ?? c.parentCategoryCode ?? '';
  }
  percent(c: TenantCatalogCategory): number { return c.productCount ? Math.round(100 * c.importedCount / c.productCount) : 0; }

  showHistory(): void {
    this.tab = 'history';
    this.historyLoading = true;
    this.api.history().subscribe({
      next: r => {
        this.historyLoading = false;
        this.batches = importBatches(r?.result ?? []);
        this.historyCapped = (r?.result?.length ?? 0) >= HISTORY_LIMIT;
      },
      error: err => { this.historyLoading = false; this.error = onboardingError(err, 'The import history could not be loaded.'); }
    });
  }

  names(b: ImportBatch): string {
    const shown = b.products.slice(0, NAMES_SHOWN).map(p => p.productName).join(', ');
    const more = b.products.length - NAMES_SHOWN;
    return more > 0 ? `${shown} and ${more} more` : shown;
  }

  onClosed(e: { done: boolean }): void {
    this.open = null;
    if (e.done) this.toProducts();
  }

  toProducts(): void {
    this.router.navigate(['/portal/pages/inventory/products']);
  }

  saveSharing(on: boolean): void {
    this.savingShare = true;
    this.api.saveSettings(on).subscribe({
      next: r => {
        this.savingShare = false;
        this.shareSuggestions = !!r?.result?.shareSuggestions;
        this.messages.add({ severity: 'success', summary: 'Saved', detail: on ? 'New products will be suggested.' : 'New products will stay private.' });
      },
      error: err => {
        this.savingShare = false;
        this.shareSuggestions = !on;
        this.messages.add({ severity: 'error', summary: 'Not saved', detail: onboardingError(err, 'The setting could not be saved.') });
      }
    });
  }
}
