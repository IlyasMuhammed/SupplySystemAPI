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
import { LabelPipe, Labels } from '../../../layout/labels/labels';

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
  imports: [CommonModule, FormsModule, ButtonModule, ProgressBarModule, ToastModule, ToggleSwitchModule, LabelPipe, ...FLOW, CatalogImportDialogComponent],
  providers: [MessageService],
  styleUrls: ['../../onboarding/onboarding.scss'],
  template: `
<p-toast></p-toast>
<sf-page [crumbs]="[('group.items' | label), ('catalog.title' | label)]">
  <div class="sf-body sx">
    <div class="sf-lr-head"><div><h1>{{ 'catalog.title' | label }} </h1><div class="sf-sub">{{ 'catalog.subtitle' | label }}</div></div><div class="sx-act"><p-button [label]="'list.refresh' | label" icon="pi pi-refresh" [text]="true" [loading]="loading" (onClick)="load()"></p-button><p-button [label]="'items.title' | label" icon="pi pi-list" [outlined]="true" (onClick)="toProducts()"></p-button></div></div>
    <div class="sf-filters"><button type="button" class="sf-chip" [class.on]="tab === 'catalog'" (click)="tab = 'catalog'" data-testid="tab-catalog">{{ 'catalog.tab' | label }}</button>
      <button type="button" class="sf-chip" [class.on]="tab === 'history'" (click)="showHistory()" data-testid="tab-history">{{ 'catalog.history' | label }}</button></div>

    <div class="ob-note er" *ngIf="error" data-testid="error"><i class="pi pi-exclamation-triangle"></i>
      <div class="grow">{{ error }}</div><p-button [label]="'list.tryAgain' | label" size="small" [text]="true" (onClick)="load()"></p-button></div>

    <ng-container *ngIf="tab === 'catalog'">
      <div class="sf-card sf-empty" *ngIf="loading && !categories.length"><i class="pi pi-spin pi-spinner"></i> {{ 'stock.loading' | label }}</div>
      <div class="sf-card sf-empty" *ngIf="!loading && !error && !categories.length" data-testid="empty">
        {{ 'catalog.empty' | label }}</div>

      <div class="sf-card p0" *ngIf="categories.length"><table class="sx-lines sx-cat"><thead><tr><th>{{ 'stock.category' | label }}</th><th>{{ 'list.about' | label }}</th><th class="n">{{ 'order.items' | label }}</th><th class="n">{{ 'catalog.yours' | label }}</th><th style="width:170px"></th><th></th></tr></thead><tbody>
        <tr *ngFor="let c of categories" [attr.data-testid]="'category-' + c.categoryCode"><td [style.padding-left.px]="18 + (c.depth || 0) * 22"><strong>{{ c.categoryName }}</strong><div class="sf-mu sf-sm" *ngIf="c.depth">{{ 'catalog.inside' | label: { name: parentName(c) } }}</div></td><td>{{ c.description || '—' }}</td>
          <td class="n">{{ c.productCount | number }}</td><td class="n" [attr.data-testid]="'progress-' + c.categoryCode">{{ c.importedCount | number }}</td><td><p-progressbar [value]="percent(c)" [showValue]="false" [style]="{ height: '6px' }"></p-progressbar></td>
          <td class="n" style="width:150px"><span class="sf-pill ok" *ngIf="isComplete(c)" [attr.data-testid]="'full-' + c.categoryCode">{{ 'catalog.allImported' | label }}</span> <p-button [label]="(canImport && !isComplete(c) ? 'catalog.import' : 'catalog.view') | label" [attr.data-testid]="'open-' + c.categoryCode" size="small" [outlined]="!canImport || isComplete(c)" (onClick)="open = c"></p-button></td></tr>
      </tbody></table></div>

      <section class="sf-card" *ngIf="shareSuggestions !== null" data-testid="share">
        <div class="ob-row">
          <p-toggleswitch [ngModel]="shareSuggestions" (ngModelChange)="saveSharing($event)" [disabled]="!canChangeSharing || savingShare"
                          inputId="cat-share" data-testid="share-toggle"></p-toggleswitch>
          <label for="cat-share">{{ 'catalog.share' | label }}</label>
        </div>
        <p class="ob-mu ob-sm">{{ 'catalog.shareText' | label }}</p>
        <p class="ob-mu ob-sm" *ngIf="!canChangeSharing">{{ 'catalog.shareAdmin' | label }}</p>
      </section>
    </ng-container>

    <ng-container *ngIf="tab === 'history'">
      <div class="sf-card sf-empty" *ngIf="historyLoading"><i class="pi pi-spin pi-spinner"></i> {{ 'stock.loading' | label }}</div>
      <div class="sf-card sf-empty" *ngIf="!historyLoading && !batches.length" data-testid="history-empty">{{ 'catalog.noHistory' | label }}</div>
      <p class="ob-mu ob-sm" *ngIf="!historyLoading && historyCapped" data-testid="history-capped">
        {{ 'catalog.capped' | label: { n: (historyLimit | number)! } }}</p>
      <div class="sf-card p0 ob-scroll" *ngIf="!historyLoading && batches.length">
        <table class="ob-matrix" style="width:100%;min-width:40rem">
          <thead><tr><th style="text-align:left">{{ 'catalog.date' | label }}</th><th style="text-align:left">{{ 'stock.category' | label }}</th><th style="text-align:left">{{ 'catalog.importedItems' | label }}</th>
            <th style="text-align:left">{{ 'catalog.by' | label }}</th></tr></thead>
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

<app-catalog-import-dialog [category]="open" [canImport]="canImport" [doneLabel]="'catalog.goToItems' | label"
                           (imported)="load()" (closed)="onClosed($event)"></app-catalog-import-dialog>`
})
export class CatalogBrowserComponent implements OnInit {
  private readonly labels = inject(Labels);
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
      error: err => { this.loading = false; this.error = onboardingError(err, this.labels.get('catalog.failed')); }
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
      error: err => { this.historyLoading = false; this.error = onboardingError(err, this.labels.get('catalog.historyFailed')); }
    });
  }

  names(b: ImportBatch): string {
    const shown = b.products.slice(0, NAMES_SHOWN).map(p => p.productName).join(', ');
    const more = b.products.length - NAMES_SHOWN;
    return more > 0 ? this.labels.get('catalog.andMore', { names: shown, n: more }) : shown;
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
        this.messages.add({ severity: 'success', summary: this.labels.get('list.saved'), detail: this.labels.get(on ? 'catalog.shareOn' : 'catalog.shareOff') });
      },
      error: err => {
        this.savingShare = false;
        this.shareSuggestions = !on;
        this.messages.add({ severity: 'error', summary: this.labels.get('stock.notSaved'), detail: onboardingError(err, this.labels.get('list.notSaved')) });
      }
    });
  }
}
