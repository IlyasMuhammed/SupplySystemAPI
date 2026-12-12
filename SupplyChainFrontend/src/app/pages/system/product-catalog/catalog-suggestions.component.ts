import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TextareaModule } from 'primeng/textarea';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { MessageService } from 'primeng/api';
import {
  CatalogCategory, CatalogProduct, CatalogSuggestion, ProductCatalogAdminService, SuggestedCategory, SuggestionStats, asUtc
} from '../../../services/product-catalog.service';
import { FLOW } from '../../../shared/flow';
import { onboardingError } from '../../onboarding/onboarding.shared';
import { statusTone } from './catalog-admin.shared';

type Action = 'approve' | 'reject' | 'duplicate';

/**
 * A51 screens 5 and 6: products organizations offered, for the super admin to review. A suggestion carries no price,
 * so there is none to show; prices are set on the catalog product after approval.
 */
@Component({
  selector: 'app-catalog-suggestions',
  standalone: true,
  imports: [CommonModule, FormsModule, ButtonModule, DialogModule, InputTextModule, SelectModule, TableModule, TextareaModule, ToastModule, TooltipModule, ...FLOW],
  providers: [MessageService],
  styleUrls: ['../../onboarding/onboarding.scss'],
  template: `
<p-toast></p-toast>
<sf-page [crumbs]="['System Administration', 'Product Catalog', 'Suggestions']">
  <div sfCmd class="sf-cmd" role="toolbar" aria-label="Commands">
    <p-button [label]="'Approve (' + selected.length + ')'" icon="pi pi-check" [disabled]="!pendingSelected.length || busy"
              (onClick)="openBulk('approve')" data-testid="bulk-approve"></p-button>
    <p-button [label]="'Reject (' + selected.length + ')'" icon="pi pi-times" [text]="true" [disabled]="!pendingSelected.length || busy"
              (onClick)="openBulk('reject')" data-testid="bulk-reject"></p-button>
    <span class="sf-end"><p-button label="Refresh" icon="pi pi-refresh" [text]="true" [loading]="loading" (onClick)="load()"></p-button></span>
  </div>
  <div class="sf-body">
    <div class="sf-lr-head">
      <div><h1>Product suggestions <span class="sf-count">{{ total }}</span></h1>
        <div class="sf-sub">From organizations that chose to share their new products.</div></div>
      <div class="sf-filters">
        <button type="button" class="sf-chip" [class.on]="view === 'products'" (click)="setView('products')" data-testid="view-products">Products</button>
        <button type="button" class="sf-chip" [class.on]="view === 'categories'" (click)="setView('categories')" data-testid="view-categories">
          New categories <span class="sf-count" data-testid="cat-count">{{ categoryGroups.length }}</span></button>
        <button *ngFor="let t of view === 'products' ? tabs : []" type="button" class="sf-chip" [class.on]="status === t.value" (click)="setStatus(t.value)"
                [attr.data-testid]="'tab-' + t.label">{{ t.label }}</button>
      </div>
    </div>
    <div class="sf-grid sf-tiles" *ngIf="stats && view === 'products'">
      <div class="sf-tile"><span class="l">Pending</span><span class="v" data-testid="s-pending">{{ stats.pending }}</span></div>
      <div class="sf-tile"><span class="l">Approved this month</span><span class="v ok" data-testid="s-approved">{{ stats.approvedThisMonth }}</span></div>
      <div class="sf-tile"><span class="l">Rejected this month</span><span class="v" data-testid="s-rejected">{{ stats.rejectedThisMonth }}</span></div>
    </div>
    <div class="ob-note er" *ngIf="error" data-testid="error"><i class="pi pi-exclamation-triangle"></i>
      <div class="grow">{{ error }}</div><p-button label="Retry" size="small" [text]="true" (onClick)="load()"></p-button></div>
    <div class="ob-note wn" *ngIf="failures.length" data-testid="failures"><i class="pi pi-exclamation-triangle"></i>
      <div class="grow">Some were not changed:<ul><li *ngFor="let f of failures">{{ f }}</li></ul></div>
      <p-button icon="pi pi-times" [text]="true" size="small" ariaLabel="Close" (onClick)="failures = []"></p-button></div>
    <div class="sf-card p0 ob-scroll" *ngIf="view === 'categories'" data-testid="categories-card">
      <p-table [value]="categoryGroups" [loading]="loading" [tableStyle]="{ 'min-width': '56rem' }">
        <ng-template pTemplate="header">
          <tr><th>Category</th><th>Industry</th><th>Sub-categories</th><th>Products</th><th>Organizations</th><th style="width:14rem"></th></tr>
        </ng-template>
        <ng-template pTemplate="body" let-g>
          <tr [attr.data-testid]="'cat-' + g.categoryCode">
            <td>{{ g.categoryName }}<div class="ob-mu ob-sm sf-mono">{{ g.categoryCode }}</div>
              <div *ngIf="g.matchingCatalogCategoryName"><span class="sf-pill wn"><i class="pi pi-link"></i> {{ g.matchScore === 1 ? 'Same as' : 'Looks like' }} {{ g.matchingCatalogCategoryName }}
                <ng-container *ngIf="g.matchScore && g.matchScore < 1">({{ (g.matchScore * 100) | number:'1.0-0' }}%)</ng-container></span></div></td>
            <td>{{ g.industryCode || '-' }}</td>
            <td><span *ngFor="let s of g.subCategories" class="sf-pill" style="margin-right:.25rem">{{ s.name }} ({{ s.productCount }})</span>
              <span *ngIf="!g.subCategories.length" class="ob-mu">-</span></td>
            <td>{{ g.productCount }}</td>
            <td>{{ g.organizationCount }}</td>
            <td><p-button [label]="g.matchingCatalogCategoryId ? 'Link' : 'Create'" icon="pi pi-check" size="small"
                          [disabled]="!g.industryCode" [pTooltip]="g.industryCode ? '' : 'These suggestions have no industry'"
                          (onClick)="openCategory(g)" [attr.data-testid]="'cat-approve-' + g.categoryCode"></p-button></td>
          </tr>
        </ng-template>
        <ng-template pTemplate="emptymessage"><tr><td colspan="6" class="sf-empty" data-testid="cat-empty">Every category organizations use is already in the catalog.</td></tr></ng-template>
      </p-table>
    </div>
    <div class="sf-card p0 ob-scroll" *ngIf="view === 'products'">
      <p-table [value]="rows" [loading]="loading" dataKey="id" [(selection)]="selected" [lazy]="true" [paginator]="true" [rows]="pageSize"
               [first]="(page - 1) * pageSize" [totalRecords]="total" (onLazyLoad)="onLazy($event)" [tableStyle]="{ 'min-width': '62rem' }">
        <ng-template pTemplate="header">
          <tr><th style="width:3rem"><p-tableHeaderCheckbox></p-tableHeaderCheckbox></th><th>Product</th><th>From</th><th>Industry</th><th>Category</th>
            <th>Unit</th><th>Status</th><th>Submitted</th><th style="width:13rem"></th></tr>
        </ng-template>
        <ng-template pTemplate="body" let-r>
          <tr [attr.data-testid]="'row-' + r.id">
            <td><p-tableCheckbox [value]="r" [disabled]="r.status !== 'Pending'"></p-tableCheckbox></td>
            <td><a href="javascript:void(0)" (click)="detail = r" [attr.data-testid]="'open-' + r.id">{{ r.productName }}</a>
              <div *ngIf="r.hasPotentialDuplicate"><span class="sf-pill wn" [attr.data-testid]="'dup-flag-' + r.id">
                <i class="pi pi-exclamation-triangle"></i> Looks like {{ r.duplicateMatchName }}</span></div></td>
            <td>{{ r.sourceOrgName }}</td>
            <td>{{ r.industryCode || '-' }}</td>
            <td>{{ r.categoryName || r.categoryCode || '-' }}<div class="ob-mu ob-sm" *ngIf="r.subCategoryName">{{ r.subCategoryName }}</div></td>
            <td>{{ r.uomCode || '-' }}</td>
            <td><span class="sf-pill" [ngClass]="tone(r.status)">{{ r.status }}</span></td>
            <td>{{ utc(r.createdAt) | date:'d MMM y' }}</td>
            <td>
              <ng-container *ngIf="r.status === 'Pending'">
                <p-button icon="pi pi-check" [text]="true" size="small" ariaLabel="Approve" pTooltip="Approve" (onClick)="openAction('approve', r)"
                          [attr.data-testid]="'approve-' + r.id"></p-button>
                <p-button icon="pi pi-times" [text]="true" size="small" ariaLabel="Reject" severity="danger" (onClick)="openAction('reject', r)"
                          [attr.data-testid]="'reject-' + r.id"></p-button>
                <p-button icon="pi pi-clone" [text]="true" size="small" ariaLabel="Mark duplicate" (onClick)="openAction('duplicate', r)"
                          [attr.data-testid]="'duplicate-' + r.id"></p-button>
                <p-button icon="pi pi-eye-slash" [text]="true" size="small" ariaLabel="Ignore" severity="secondary" (onClick)="ignore(r)"
                          [attr.data-testid]="'ignore-' + r.id"></p-button>
              </ng-container>
            </td>
          </tr>
        </ng-template>
        <ng-template pTemplate="emptymessage"><tr><td colspan="9" class="sf-empty" data-testid="empty">No suggestions here.</td></tr></ng-template>
      </p-table>
    </div>
  </div>
</sf-page>

<p-dialog [visible]="!!detail" (visibleChange)="detail = null" [modal]="true" [header]="detail?.productName ?? ''" [style]="{ width: '44rem', maxWidth: '96vw' }">
  <ng-container *ngIf="detail as d">
    <div class="sf-kv" data-testid="detail">
      <span>From</span><span>{{ d.sourceOrgName }}</span>
      <span>Submitted</span><span>{{ utc(d.createdAt) | date:'d MMM y, HH:mm' }}</span>
      <span>Code</span><span class="sf-mono">{{ d.productCode || '-' }}</span>
      <span>Description</span><span>{{ d.productDescription || '-' }}</span>
      <span>Industry</span><span>{{ d.industryCode || '-' }}</span>
      <span>Category</span><span>{{ d.categoryName || '-' }} <span class="sf-mono">({{ d.categoryCode || '-' }})</span></span>
      <span>Sub-category</span><span>{{ d.subCategoryName || '-' }}</span>
      <span>Unit</span><span>{{ d.uomCode || '-' }}</span>
      <span>Barcode</span><span>{{ d.barcode || '-' }}</span>
      <span>Brand</span><span>{{ d.brand || '-' }}</span>
      <span>Status</span><span>{{ d.status }}</span>
      <ng-container *ngIf="d.reviewedBy"><span>Reviewed</span><span>{{ d.reviewedBy }}, {{ utc(d.reviewedAt) | date:'d MMM y' }}</span></ng-container>
      <ng-container *ngIf="d.reviewNote"><span>Note</span><span>{{ d.reviewNote }}</span></ng-container>
    </div>
    <p class="ob-mu ob-sm">Prices are never sent with a suggestion.</p>
    <ng-container *ngIf="d.hasPotentialDuplicate">
      <h3 class="ob-sm">Possible duplicate</h3>
      <table class="ob-matrix" style="width:100%" data-testid="compare">
        <thead><tr><th></th><th style="text-align:left">Suggested</th><th style="text-align:left">Already in the catalog</th></tr></thead>
        <tbody>
          <tr><td>Name</td><td>{{ d.productName }}</td><td>{{ match?.name ?? d.duplicateMatchName }}</td></tr>
          <tr><td>Unit</td><td>{{ d.uomCode || '-' }}</td><td>{{ match?.defaultUomCode || '-' }}</td></tr>
          <tr><td>Brand</td><td>{{ d.brand || '-' }}</td><td>{{ match?.brand || '-' }}</td></tr>
          <tr><td>Description</td><td>{{ d.productDescription || '-' }}</td><td>{{ match?.description || '-' }}</td></tr>
        </tbody>
      </table>
    </ng-container>
  </ng-container>
  <ng-template pTemplate="footer">
    <ng-container *ngIf="detail?.status === 'Pending'">
      <p-button label="Ignore" [text]="true" severity="secondary" (onClick)="ignore(detail!)" data-testid="d-ignore"></p-button>
      <p-button label="Duplicate" [text]="true" (onClick)="openAction('duplicate', detail!)" data-testid="d-duplicate"></p-button>
      <p-button label="Reject" [text]="true" severity="danger" (onClick)="openAction('reject', detail!)" data-testid="d-reject"></p-button>
      <p-button label="Approve" icon="pi pi-check" (onClick)="openAction('approve', detail!)" data-testid="d-approve"></p-button>
    </ng-container>
  </ng-template>
</p-dialog>

<p-dialog [visible]="!!categoryGroup" (visibleChange)="categoryGroup = null" [modal]="true" [header]="categoryTitle" [style]="{ width: '34rem', maxWidth: '96vw' }">
  <div class="sf-fields" data-testid="category-dialog" *ngIf="categoryGroup as g">
    <ng-container *ngIf="!g.matchingCatalogCategoryId || forceNew">
      <div class="sf-fld span-2"><label class="sf-req" for="cg-name">Category name</label>
        <input pInputText id="cg-name" [(ngModel)]="catName" maxlength="100" data-testid="c-name" /></div>
      <div class="sf-fld"><label class="sf-req" for="cg-code">Code</label>
        <input pInputText id="cg-code" [(ngModel)]="catCode" maxlength="20" data-testid="c-code" /></div>
    </ng-container>
    <p class="ob-mu ob-sm span-2" *ngIf="g.matchingCatalogCategoryId" data-testid="c-match">The catalog already has <strong>{{ g.matchingCatalogCategoryName }}</strong> in this industry. {{ g.productCount }} suggestion(s) will point to it.
      <a href="javascript:void(0)" (click)="forceNew = !forceNew" data-testid="c-force">{{ forceNew ? 'Link to it instead' : 'Create a separate category instead' }}</a></p>
    <div class="sf-fld span-2" *ngIf="g.subCategories.length">
      <label><input type="checkbox" [(ngModel)]="catSubs" data-testid="c-subs" /> Also add the sub-categories ({{ subNames(g) }}) under it</label></div>
  </div>
  <div class="ob-note er" *ngIf="categoryError" data-testid="category-error"><i class="pi pi-times-circle"></i><div>{{ categoryError }}</div></div>
  <ng-template pTemplate="footer">
    <p-button label="Cancel" [text]="true" (onClick)="categoryGroup = null"></p-button>
    <p-button label="Confirm" [disabled]="!canConfirmCategory" [loading]="busy" (onClick)="confirmCategory()" data-testid="c-confirm"></p-button>
  </ng-template>
</p-dialog>

<p-dialog [visible]="!!action" (visibleChange)="action = null" [modal]="true" [header]="actionTitle" [style]="{ width: '34rem', maxWidth: '96vw' }">
  <div class="sf-fields" data-testid="action-dialog">
    <ng-container *ngIf="action === 'approve'">
      <div class="sf-fld span-2"><label class="sf-req" for="sg-cat">Catalog category</label>
        <p-select inputId="sg-cat" [options]="approveCategories" optionLabel="label" optionValue="id" [(ngModel)]="categoryId" [filter]="true"
                  appendTo="body" placeholder="Choose" data-testid="a-category"></p-select></div>
      <ng-container *ngIf="target">
        <div class="sf-fld"><label for="sg-uom" [class.sf-req]="!target.uomCode">Unit of measure</label>
          <input pInputText id="sg-uom" [(ngModel)]="uom" maxlength="20" data-testid="a-uom" /></div>
        <div class="sf-fld span-2"><label for="sg-note">Note</label>
          <textarea pTextarea id="sg-note" rows="2" [(ngModel)]="note" maxlength="500" data-testid="a-note"></textarea></div>
      </ng-container>
    </ng-container>
    <div class="sf-fld span-2" *ngIf="action === 'reject'"><label class="sf-req" for="sg-reason">Reason</label>
      <textarea pTextarea id="sg-reason" rows="3" [(ngModel)]="note" maxlength="500" data-testid="a-reason"></textarea></div>
    <div class="sf-fld span-2" *ngIf="action === 'duplicate'"><label class="sf-req" for="sg-match">Same as</label>
      <p-select inputId="sg-match" [options]="matches" optionLabel="name" optionValue="id" [(ngModel)]="matchId" [filter]="true" appendTo="body"
                placeholder="Choose the catalog product" data-testid="a-match"></p-select></div>
  </div>
  <div class="ob-note er" *ngIf="actionError" data-testid="action-error"><i class="pi pi-times-circle"></i><div>{{ actionError }}</div></div>
  <ng-template pTemplate="footer">
    <p-button label="Cancel" [text]="true" (onClick)="action = null"></p-button>
    <p-button label="Confirm" [disabled]="!canConfirm" [loading]="busy" (onClick)="confirm()" data-testid="a-confirm"></p-button>
  </ng-template>
</p-dialog>`
})
export class CatalogSuggestionsComponent implements OnInit {
  private readonly api = inject(ProductCatalogAdminService);
  private readonly messages = inject(MessageService);

  readonly tone = statusTone;
  readonly utc = asUtc;
  readonly tabs = [
    { label: 'Pending', value: 'Pending' }, { label: 'Approved', value: 'Approved' }, { label: 'Rejected', value: 'Rejected' },
    { label: 'Duplicate', value: 'Duplicate' }, { label: 'All', value: '' }
  ];

  view: 'products' | 'categories' = 'products';
  categoryGroups: SuggestedCategory[] = [];
  categoryGroup: SuggestedCategory | null = null;
  catName = '';
  catCode = '';
  catSubs = true;
  /** The closest catalog category is only a proposal; this makes a separate one instead. */
  forceNew = false;
  categoryError = '';

  rows: CatalogSuggestion[] = [];
  selected: CatalogSuggestion[] = [];
  categories: (CatalogCategory & { label: string })[] = [];
  stats: SuggestionStats | null = null;
  status = 'Pending';
  page = 1;
  pageSize = 50;
  total = 0;
  loading = false;
  busy = false;
  error = '';
  failures: string[] = [];

  private _detail: CatalogSuggestion | null = null;
  /** The catalog product the open suggestion resembles. */
  match: CatalogProduct | null = null;

  action: Action | null = null;
  /** The suggestion being acted on; null for a bulk action on the selection. */
  target: CatalogSuggestion | null = null;
  categoryId: number | null = null;
  uom = '';
  note = '';
  matchId: number | null = null;
  matches: { id: number; name: string }[] = [];
  actionError = '';

  get detail(): CatalogSuggestion | null { return this._detail; }
  set detail(value: CatalogSuggestion | null) {
    this._detail = value;
    this.match = null;
    if (value?.duplicateMatchId && value.duplicateMatchName) this.loadMatch(value);
  }

  get pendingSelected(): CatalogSuggestion[] { return this.selected.filter(s => s.status === 'Pending'); }

  /** The categories of the suggestion's industry; all of them when it has none, or a bulk selection mixes industries. */
  get approveCategories(): (CatalogCategory & { label: string })[] {
    const found = new Set((this.target ? [this.target] : this.pendingSelected).map(x => x.industryCode));
    const [industry] = found;
    return found.size === 1 && industry ? this.categories.filter(c => c.industryCode === industry) : this.categories;
  }

  get actionTitle(): string {
    const what = this.target ? this.target.productName : `${this.pendingSelected.length} suggestion(s)`;
    const verb = this.action === 'approve' ? 'Approve' : this.action === 'reject' ? 'Reject' : 'Mark as duplicate:';
    return `${verb} ${what}`;
  }

  get canConfirm(): boolean {
    if (this.busy) return false;
    if (this.action === 'approve') return !!this.categoryId && (!this.target || !!this.target.uomCode || !!this.uom.trim());
    if (this.action === 'reject') return !!this.note.trim();
    return !!this.matchId;
  }

  get categoryTitle(): string {
    const g = this.categoryGroup;
    return g ? `${g.matchingCatalogCategoryId ? 'Link' : 'Create'} category: ${g.categoryName}` : '';
  }

  get canConfirmCategory(): boolean {
    const g = this.categoryGroup;
    return !!g && !this.busy && ((!!g.matchingCatalogCategoryId && !this.forceNew) || (!!this.catName.trim() && !!this.catCode.trim()));
  }

  subNames(g: SuggestedCategory): string { return g.subCategories.map(s => s.name).join(', '); }

  setView(view: 'products' | 'categories'): void {
    this.view = view;
    if (view === 'categories') this.loadCategories();
  }

  loadCategories(): void {
    this.loading = true;
    this.api.suggestedCategories().subscribe({
      next: r => { this.loading = false; this.categoryGroups = r?.result ?? []; },
      error: err => { this.loading = false; this.error = onboardingError(err, 'The categories could not be loaded.'); }
    });
  }

  openCategory(g: SuggestedCategory): void {
    this.categoryGroup = g;
    this.forceNew = false;
    this.catName = g.categoryName;
    this.catCode = g.proposedCode;
    this.catSubs = g.subCategories.length > 0;
    this.categoryError = '';
  }

  confirmCategory(): void {
    const g = this.categoryGroup;
    if (!g || !this.canConfirmCategory) return;
    this.busy = true;
    this.categoryError = '';
    this.api.approveSuggestedCategory({
      industryCode: g.industryCode, categoryCode: g.categoryCode, existingCatalogCategoryId: this.forceNew ? null : g.matchingCatalogCategoryId,
      newCategoryName: this.catName.trim(), newCategoryCode: this.catCode.trim(), includeSubCategories: this.catSubs && g.subCategories.length > 0
    }).subscribe({
      next: r => {
        this.busy = false;
        this.categoryGroup = null;
        const x = r?.result;
        this.messages.add({ severity: 'success', summary: 'Done', detail: `${x?.created ? 'Category created' : 'Category linked'}; ${x?.suggestionsLinked ?? 0} suggestion(s) now point to it.` });
        this.loadCategories();
        this.load();
      },
      error: err => { this.busy = false; this.categoryError = onboardingError(err, 'The category could not be added.'); }
    });
  }

  ngOnInit(): void {
    this.api.categories().subscribe({
      next: r => this.categories = (r?.result ?? []).map(c => ({ ...c, label: `${c.categoryName} (${c.industryCode})` })),
      error: err => this.error = onboardingError(err, 'The categories could not be loaded.')
    });
    this.load();
    this.api.suggestedCategories().subscribe({ next: r => this.categoryGroups = r?.result ?? [], error: () => this.categoryGroups = [] });
  }

  load(): void {
    this.loading = true;
    this.error = '';
    this.selected = [];
    this.api.suggestions(this.status, this.page, this.pageSize).subscribe({
      next: r => { this.loading = false; this.rows = r?.result?.data ?? []; this.total = r?.result?.totalRecords ?? 0; },
      error: err => { this.loading = false; this.error = onboardingError(err, 'The suggestions could not be loaded.'); }
    });
    this.api.suggestionStats().subscribe({ next: r => this.stats = r?.result ?? null, error: () => this.stats = null });
  }

  setStatus(status: string): void {
    this.status = status;
    this.page = 1;
    this.load();
  }

  onLazy(e: { first?: number | null; rows?: number | null }): void {
    const size = e.rows || this.pageSize;
    const page = Math.floor((e.first ?? 0) / size) + 1;
    if (page === this.page && size === this.pageSize) return;
    this.page = page;
    this.pageSize = size;
    this.load();
  }

  /** The list has no read-by-id for the match, so it is found by its name. */
  private loadMatch(s: CatalogSuggestion): void {
    this.api.products({ search: s.duplicateMatchName!, page: 1, pageSize: 20 }).subscribe({
      next: r => { if (this._detail?.id === s.id) this.match = (r?.result?.data ?? []).find(p => p.id === s.duplicateMatchId) ?? null; },
      error: () => this.match = null
    });
  }

  openAction(action: Action, suggestion: CatalogSuggestion): void {
    this.reset(action);
    this.target = suggestion;
    this.categoryId = suggestion.suggestedCatalogCategoryId;
    this.uom = suggestion.uomCode ?? '';
    if (action === 'duplicate') this.loadMatches(suggestion);
  }

  openBulk(action: 'approve' | 'reject'): void {
    this.reset(action);
    this.target = null;
  }

  private reset(action: Action): void {
    this.action = action;
    this.categoryId = null;
    this.uom = '';
    this.note = '';
    this.matchId = null;
    this.matches = [];
    this.actionError = '';
  }

  private loadMatches(s: CatalogSuggestion): void {
    if (s.duplicateMatchId && s.duplicateMatchName) {
      this.matches = [{ id: s.duplicateMatchId, name: s.duplicateMatchName }];
      this.matchId = s.duplicateMatchId;
    }
    this.api.products({ categoryId: s.suggestedCatalogCategoryId, industryCode: s.industryCode, page: 1, pageSize: 200 }).subscribe({
      next: r => {
        const found = (r?.result?.data ?? []).map(p => ({ id: p.id, name: p.name }));
        this.matches = [...this.matches, ...found.filter(f => !this.matches.some(m => m.id === f.id))];
      },
      error: err => this.actionError = onboardingError(err, 'The catalog products could not be loaded.')
    });
  }

  confirm(): void {
    if (!this.canConfirm) return;
    const t = this.target;
    this.busy = true;
    this.actionError = '';
    const fail = (err: unknown) => { this.busy = false; this.actionError = onboardingError(err, 'The suggestion could not be changed.'); };

    if (!t) {
      const ids = this.pendingSelected.map(s => s.id);
      const call = this.action === 'approve' ? this.api.bulkApprove(ids, this.categoryId!) : this.api.bulkReject(ids, this.note.trim());
      call.subscribe({
        next: r => { this.failures = r?.result?.failures ?? []; this.done(`${r?.result?.done ?? 0} suggestion(s) updated.`); },
        error: fail
      });
      return;
    }

    if (this.action === 'approve') {
      this.api.approve(t.id, this.categoryId!, this.uom.trim() || null, this.note.trim() || null)
        .subscribe({ next: () => this.done(`${t.productName} was added to the catalog.`), error: fail });
    } else if (this.action === 'reject') {
      this.api.reject(t.id, this.note.trim()).subscribe({ next: () => this.done('Suggestion rejected.'), error: fail });
    } else {
      this.api.markDuplicate(t.id, this.matchId!).subscribe({ next: () => this.done('Marked as duplicate.'), error: fail });
    }
  }

  ignore(s: CatalogSuggestion): void {
    this.api.ignore(s.id).subscribe({
      next: () => this.done('Suggestion ignored.'),
      error: err => this.messages.add({ severity: 'error', summary: 'Not changed', detail: onboardingError(err, 'The suggestion could not be ignored.') })
    });
  }

  private done(message: string): void {
    this.busy = false;
    this.action = null;
    this.detail = null;
    this.messages.add({ severity: 'success', summary: 'Done', detail: message });
    this.load();
  }
}
