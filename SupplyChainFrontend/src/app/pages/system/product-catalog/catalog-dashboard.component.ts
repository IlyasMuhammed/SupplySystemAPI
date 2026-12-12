import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { CatalogStats, ProductCatalogAdminService, asUtc } from '../../../services/product-catalog.service';
import { FLOW } from '../../../shared/flow';
import { onboardingError } from '../../onboarding/onboarding.shared';
import { CATALOG_ROUTES } from './catalog-admin.shared';

/** A51 screen 1: totals, recent activity and the most imported categories. */
@Component({
  selector: 'app-catalog-dashboard',
  standalone: true,
  imports: [CommonModule, RouterModule, ButtonModule, ...FLOW],
  styleUrls: ['../../onboarding/onboarding.scss'],
  template: `
<sf-page [crumbs]="['System Administration', 'Product Catalog']">
  <div sfCmd class="sf-cmd" role="toolbar" aria-label="Commands">
    <p-button label="Categories" icon="pi pi-tags" [text]="true" [routerLink]="routes.categories" data-testid="to-categories"></p-button>
    <p-button label="Products" icon="pi pi-box" [text]="true" [routerLink]="routes.products" data-testid="to-products"></p-button>
    <p-button label="Suggestions" icon="pi pi-inbox" [text]="true" [routerLink]="routes.suggestions" data-testid="to-suggestions"></p-button>
    <span class="sf-end"><p-button label="Refresh" icon="pi pi-refresh" [text]="true" [loading]="loading" (onClick)="load()"></p-button></span>
  </div>
  <div class="sf-body">
    <div class="sf-lr-head">
      <div><h1>Product catalog</h1><div class="sf-sub">The standard products organizations can copy into their own inventory.</div></div>
    </div>
    <div class="ob-note er" *ngIf="error" data-testid="error"><i class="pi pi-exclamation-triangle"></i>
      <div class="grow">{{ error }}</div><p-button label="Retry" size="small" [text]="true" (onClick)="load()"></p-button></div>
    <div class="sf-card sf-empty" *ngIf="loading && !stats"><i class="pi pi-spin pi-spinner"></i> Loading…</div>

    <ng-container *ngIf="stats">
      <div class="sf-grid sf-tiles">
        <div class="sf-tile"><span class="l">Categories</span><span class="v" data-testid="t-categories">{{ stats.totalCategories }}</span></div>
        <div class="sf-tile"><span class="l">Products</span><span class="v" data-testid="t-products">{{ stats.totalProducts }}</span></div>
        <div class="sf-tile"><span class="l">Imports</span><span class="v" data-testid="t-imports">{{ stats.totalImports }}</span></div>
        <a class="sf-tile" [routerLink]="routes.suggestions"><span class="l">Pending suggestions</span>
          <span class="v" data-testid="t-pending">{{ stats.pendingSuggestions }}</span></a>
      </div>

      <section class="sf-card">
        <div class="sf-ch"><h2>Most imported categories</h2></div>
        <div class="sf-empty" *ngIf="!stats.topCategories.length">Nothing imported yet.</div>
        <table class="ob-matrix" style="width:100%" *ngIf="stats.topCategories.length">
          <thead><tr><th style="text-align:left">Category</th><th style="text-align:left">Industry</th><th class="ob-num">Products</th><th class="ob-num">Imports</th></tr></thead>
          <tbody><tr *ngFor="let c of stats.topCategories" data-testid="top-row">
            <td><a [routerLink]="routes.products" [queryParams]="{ categoryId: c.categoryId }">{{ c.categoryName }}</a></td>
            <td>{{ c.industryCode }}</td><td class="ob-num">{{ c.productCount }}</td><td class="ob-num">{{ c.importCount }}</td>
          </tr></tbody>
        </table>
      </section>

      <section class="sf-card">
        <div class="sf-ch"><h2>Recent activity</h2></div>
        <div class="sf-empty" *ngIf="!stats.recentActivity.length">No activity yet.</div>
        <div class="ob-row" *ngFor="let a of stats.recentActivity" data-testid="activity">
          <span class="sf-pill">{{ a.kind }}</span><span class="ob-grow">{{ a.text }}</span><span class="ob-mu ob-sm">{{ utc(a.at) | date:'d MMM y, HH:mm' }}</span>
        </div>
      </section>
    </ng-container>
  </div>
</sf-page>`
})
export class CatalogDashboardComponent implements OnInit {
  private readonly api = inject(ProductCatalogAdminService);

  readonly routes = CATALOG_ROUTES;
  readonly utc = asUtc;
  stats: CatalogStats | null = null;
  loading = false;
  error = '';

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading = true;
    this.error = '';
    this.api.stats().subscribe({
      next: r => { this.loading = false; this.stats = r?.result ?? null; },
      error: err => { this.loading = false; this.error = onboardingError(err, 'The catalog figures could not be loaded.'); }
    });
  }
}
