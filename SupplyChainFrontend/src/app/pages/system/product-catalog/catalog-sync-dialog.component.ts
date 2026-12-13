import { Component, EventEmitter, Input, OnDestroy, OnInit, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { ProgressBarModule } from 'primeng/progressbar';
import { SelectModule } from 'primeng/select';
import { ConfirmationService } from 'primeng/api';
import { Subscription } from 'rxjs';
import {
  CatalogCategory, CatalogSyncPreview, CatalogSyncRequest, CatalogSyncRun, ProductCatalogAdminService, asUtc
} from '../../../services/product-catalog.service';
import { OrganizationsService } from '../../../services/organizations.service';
import { onboardingError } from '../../onboarding/onboarding.shared';

export const SYNC_POLL_MS = 2000;
/** A progress read may fail now and then; this many in a row and polling gives up until asked again. */
const POLL_TRIES = 5;

interface OrgOption { id: string; label: string; }

const isActive = (run: CatalogSyncRun | null) => run?.status === 'Queued' || run?.status === 'Running';

/**
 * The super admin copies one catalog category into an organization and keeps its copies current: choose, preview, confirm,
 * watch the run, and see the organization's earlier runs. Created when opened and destroyed when closed.
 */
@Component({
  selector: 'app-catalog-sync-dialog',
  standalone: true,
  imports: [CommonModule, FormsModule, ButtonModule, ConfirmDialogModule, DialogModule, InputTextModule, ProgressBarModule, SelectModule],
  providers: [ConfirmationService],
  styleUrls: ['../../onboarding/onboarding.scss'],
  template: `
<p-confirmDialog key="cat-sync"></p-confirmDialog>
<p-dialog [visible]="true" (visibleChange)="$event || closed.emit()" [modal]="true" header="Sync to organization" [style]="{ width: '60rem', maxWidth: '96vw' }">
  <div data-testid="sync-dialog">
    <div class="ob-note" data-testid="sync-safety"><i class="pi pi-shield"></i>
      <div>Sync never changes the organization's prices, stock, reorder levels or batches on products it already has.</div></div>

    <div class="sf-fields">
      <div class="sf-fld span-2"><label class="sf-req" for="sy-org">Organization</label>
        <p-select inputId="sy-org" [options]="organizations" optionLabel="label" optionValue="id" [ngModel]="organizationId"
                  (ngModelChange)="onOrganization($event)" [filter]="true" filterBy="label" (onFilter)="onOrganizationSearch($event.filter)"
                  appendTo="body" placeholder="Choose" data-testid="sy-org"></p-select></div>
      <div class="sf-fld span-2"><label class="sf-req" for="sy-cat">Catalog category</label>
        <p-select inputId="sy-cat" [options]="categoryOptions" optionLabel="label" optionValue="id" [ngModel]="categoryId"
                  (ngModelChange)="onCategory($event)" [filter]="true" appendTo="body" placeholder="Choose" data-testid="sy-category"></p-select>
        <span class="sf-mu">Sub-categories are separate and are synced on their own.</span></div>
      <div class="sf-fld span-2"><label for="sy-man">Manufacturer</label>
        <p-select inputId="sy-man" [options]="manufacturers" [ngModel]="manufacturer" (ngModelChange)="manufacturer = $event; invalidate()"
                  [filter]="true" [showClear]="true" [virtualScroll]="true" [virtualScrollItemSize]="38" [disabled]="!categoryId"
                  appendTo="body" placeholder="All manufacturers" data-testid="sy-manufacturer"></p-select></div>
      <div class="sf-fld span-2"><label for="sy-search">Search</label>
        <input pInputText id="sy-search" [ngModel]="search" (ngModelChange)="search = $event; invalidate()" maxlength="200"
               placeholder="Name, code or generic name" data-testid="sy-search" /></div>
    </div>

    <div class="ob-note er" *ngIf="noInventory" data-testid="sy-no-inventory"><i class="pi pi-ban"></i>
      <div>This organization does not have the Inventory module, so nothing can be synced to it.</div></div>
    <div class="ob-note er" *ngIf="error" data-testid="sy-error"><i class="pi pi-times-circle"></i><div>{{ error }}</div></div>

    <div style="margin:.5rem 0">
      <p-button label="Preview" icon="pi pi-eye" [outlined]="true" [disabled]="!canPreview" [loading]="previewing" (onClick)="runPreview()"
                data-testid="sy-preview"></p-button>
    </div>

    <section *ngIf="preview" data-testid="sy-result">
      <p><b>{{ preview.total | number }}</b> products selected: <span data-testid="sy-new">{{ preview.new | number }} new</span>,
        <span data-testid="sy-update">{{ preview.update | number }} to update</span>,
        <span data-testid="sy-unchanged">{{ preview.unchanged | number }} unchanged</span>,
        <span data-testid="sy-skipped">{{ preview.skipped | number }} skipped</span>.</p>
      <p class="ob-sm" *ngIf="preview.keptOwnEdits">{{ preview.keptOwnEdits | number }} have values the organization changed; those are kept.</p>
      <p class="ob-sm" *ngIf="preview.priceChanges">{{ preview.priceChanges | number }} have a new catalog price; the organization's price is not touched.</p>
      <p class="ob-sm" data-testid="sy-prices">{{ preview.pricesWillBeCopied
        ? 'Catalog prices are copied to new products only.'
        : "Catalog prices are not copied: new products get no price (the currency is not the organization's, or there is none)." }}</p>
      <div class="ob-scroll" style="max-height:16rem;overflow-y:auto" *ngIf="preview.samples.length">
        <table class="ob-matrix" style="width:100%;min-width:34rem">
          <thead><tr><th style="text-align:left">Code</th><th style="text-align:left">Product</th><th style="text-align:left">Action</th>
            <th style="text-align:left">Note</th></tr></thead>
          <tbody>
            <tr *ngFor="let s of preview.samples" data-testid="sy-sample">
              <td class="sf-mono">{{ s.code }}</td><td>{{ s.name }}</td><td>{{ s.action }}</td><td class="ob-mu">{{ s.note }}</td>
            </tr>
          </tbody>
        </table>
      </div>
      <p class="ob-mu ob-sm" *ngIf="preview.samples.length">A sample of at most 50 products, those needing a look first.</p>
    </section>

    <section *ngIf="run" data-testid="sy-run">
      <h3>{{ run.categoryName }}: <span data-testid="sy-status">{{ run.status }}</span></h3>
      <p-progressbar [value]="percent(run)" [showValue]="false" [style]="{ height: '8px' }"></p-progressbar>
      <p class="ob-sm" data-testid="sy-progress">{{ run.processed | number }} of {{ run.total | number }} processed: {{ run.created | number }} created,
        {{ run.updated | number }} updated, {{ run.unchanged | number }} unchanged, {{ run.skipped | number }} skipped.</p>
      <p class="ob-mu ob-sm" *ngIf="running">You can close this window; the sync carries on.</p>
      <ul class="ob-sm" *ngIf="run.messages.length" style="max-height:10rem;overflow-y:auto" data-testid="sy-messages">
        <li *ngFor="let m of run.messages">{{ m }}</li></ul>
    </section>
    <div class="ob-note er" *ngIf="pollError" data-testid="sy-poll-error"><i class="pi pi-exclamation-triangle"></i>
      <div class="grow">{{ pollError }}</div><p-button label="Retry" size="small" [text]="true" (onClick)="retryPoll()"></p-button></div>

    <section *ngIf="organizationId" data-testid="sy-history">
      <h3>Past runs</h3>
      <div class="sf-empty" *ngIf="historyLoading"><i class="pi pi-spin pi-spinner"></i> Loading…</div>
      <div class="ob-note er" *ngIf="historyError" data-testid="sy-history-error"><i class="pi pi-exclamation-triangle"></i>
        <div class="grow">{{ historyError }}</div><p-button label="Retry" size="small" [text]="true" (onClick)="loadRuns()"></p-button></div>
      <p class="ob-mu" *ngIf="!historyLoading && !historyError && !runs.length" data-testid="sy-history-empty">Nothing synced to this organization yet.</p>
      <div class="ob-scroll" *ngIf="runs.length">
        <table class="ob-matrix" style="width:100%;min-width:42rem">
          <thead><tr><th style="text-align:left">Date</th><th style="text-align:left">Category</th><th style="text-align:left">Status</th>
            <th class="ob-num">Created</th><th class="ob-num">Updated</th><th class="ob-num">Unchanged</th><th class="ob-num">Skipped</th>
            <th style="text-align:left">By</th><th></th></tr></thead>
          <tbody>
            <tr *ngFor="let r of runs" [attr.data-testid]="'sy-past-' + r.id">
              <td>{{ utc(r.createdAt) | date:'d MMM y, HH:mm' }}</td><td>{{ r.categoryName }}</td><td>{{ r.status }}</td>
              <td class="ob-num">{{ r.created | number }}</td><td class="ob-num">{{ r.updated | number }}</td>
              <td class="ob-num">{{ r.unchanged | number }}</td><td class="ob-num">{{ r.skipped | number }}</td>
              <td>{{ r.requestedBy }}</td>
              <td><p-button label="Details" [text]="true" size="small" [disabled]="running" (onClick)="run = r"></p-button></td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>
  </div>

  <ng-template pTemplate="footer">
    <p-button label="Close" [text]="true" (onClick)="closed.emit()" data-testid="sy-close"></p-button>
    <p-button label="Start sync" icon="pi pi-sync" [disabled]="!canStart" [loading]="starting" (onClick)="confirmStart()" data-testid="sy-start"></p-button>
  </ng-template>
</p-dialog>`
})
export class CatalogSyncDialogComponent implements OnInit, OnDestroy {
  private readonly api = inject(ProductCatalogAdminService);
  private readonly organizationsApi = inject(OrganizationsService);
  private readonly confirm = inject(ConfirmationService);

  @Input() categories: CatalogCategory[] = [];
  @Input() initialCategoryId: number | null = null;
  @Output() closed = new EventEmitter<void>();

  readonly utc = asUtc;
  organizations: OrgOption[] = [];
  categoryOptions: { id: number; label: string }[] = [];
  manufacturers: string[] = [];
  organizationId: string | null = null;
  categoryId: number | null = null;
  manufacturer: string | null = null;
  search = '';
  noInventory = false;
  checkingModules = false;
  preview: CatalogSyncPreview | null = null;
  previewing = false;
  starting = false;
  error = '';
  run: CatalogSyncRun | null = null;
  runs: CatalogSyncRun[] = [];
  historyLoading = false;
  historyError = '';
  pollError = '';

  /** Exactly what the preview on screen was made from; the run is started with it. */
  private previewed: CatalogSyncRequest | null = null;
  private orgSearchTimer: ReturnType<typeof setTimeout> | null = null;
  private pollTimer: ReturnType<typeof setTimeout> | null = null;
  private pollFailures = 0;
  private polledId: number | null = null;
  private orgRequest?: Subscription;
  private moduleRequest?: Subscription;
  private manufacturerRequest?: Subscription;
  private previewRequest?: Subscription;
  private runsRequest?: Subscription;
  private pollRequest?: Subscription;

  get running(): boolean { return isActive(this.run); }
  get canPreview(): boolean {
    return !!this.organizationId && !!this.categoryId && !this.noInventory && !this.checkingModules && !this.previewing;
  }
  get canStart(): boolean { return !!this.preview?.total && !this.starting && !this.running && !this.noInventory; }

  percent(run: CatalogSyncRun): number {
    if (run.status === 'Completed') return 100;
    return run.total ? Math.min(100, Math.round(100 * run.processed / run.total)) : 0;
  }

  ngOnInit(): void {
    this.categoryOptions = this.categories.map(c => ({ id: c.id, label: `${c.categoryName} (${c.industryCode}, ${c.productCount} products)` }));
    this.loadOrganizations('');
    if (this.initialCategoryId) this.onCategory(this.initialCategoryId);
  }

  ngOnDestroy(): void {
    this.stopPolling();
    if (this.orgSearchTimer) clearTimeout(this.orgSearchTimer);
    [this.orgRequest, this.moduleRequest, this.manufacturerRequest, this.previewRequest, this.runsRequest].forEach(s => s?.unsubscribe());
  }

  onOrganizationSearch(term: string | null): void {
    if (this.orgSearchTimer) clearTimeout(this.orgSearchTimer);
    this.orgSearchTimer = setTimeout(() => this.loadOrganizations(term?.trim() ?? ''), 400);
  }

  /** The list is paged (100 at most), so typing searches the server. */
  private loadOrganizations(search: string): void {
    this.orgRequest?.unsubscribe();
    this.orgRequest = this.organizationsApi.getList({ search, isActive: true, page: 1, pageSize: 100 }).subscribe({
      next: r => {
        const found = (r?.result?.data ?? []).map(o => ({ id: o.id, label: `${o.orgName} (${o.orgCode})` }));
        const chosen = this.organizations.find(o => o.id === this.organizationId);
        this.organizations = chosen && !found.some(o => o.id === chosen.id) ? [chosen, ...found] : found;
      },
      error: err => this.error = onboardingError(err, 'The organizations could not be loaded.')
    });
  }

  onOrganization(id: string | null): void {
    this.organizationId = id;
    this.invalidate();
    this.stopPolling();
    this.moduleRequest?.unsubscribe();
    this.runsRequest?.unsubscribe();
    this.run = null;
    this.runs = [];
    this.historyLoading = false;
    this.historyError = '';
    this.noInventory = false;
    this.checkingModules = false;
    if (!id) return;

    this.checkingModules = true;
    this.moduleRequest = this.organizationsApi.getFeatures(id).subscribe({
      next: r => {
        this.checkingModules = false;
        const inventory = (r?.result ?? []).find(f => f.featureCode === 'MODULE_INVENTORY');
        this.noInventory = !inventory?.isEnabled;
      },
      error: () => this.checkingModules = false // the server checks again on preview and start
    });
    this.loadRuns();
  }

  onCategory(id: number | null): void {
    this.categoryId = id;
    this.manufacturer = null;
    this.manufacturers = [];
    this.invalidate();
    this.manufacturerRequest?.unsubscribe();
    if (!id) return;
    this.manufacturerRequest = this.api.syncManufacturers(id).subscribe({
      next: r => this.manufacturers = r?.result ?? [],
      error: err => this.error = onboardingError(err, 'The manufacturers could not be loaded.')
    });
  }

  /** A changed choice makes the preview stale. */
  invalidate(): void {
    this.previewRequest?.unsubscribe();
    this.previewing = false;
    this.preview = null;
    this.previewed = null;
    this.error = '';
  }

  runPreview(): void {
    if (!this.canPreview) return;
    this.invalidate();
    const request: CatalogSyncRequest = {
      organizationId: this.organizationId!, catalogCategoryId: this.categoryId!,
      manufacturer: this.manufacturer || null, search: this.search.trim() || null
    };
    this.previewing = true;
    this.previewRequest = this.api.syncPreview(request).subscribe({
      next: r => {
        this.previewing = false;
        this.preview = r?.result ?? null;
        this.previewed = request;
      },
      error: err => { this.previewing = false; this.error = onboardingError(err, 'The preview could not be made.'); }
    });
  }

  confirmStart(): void {
    const p = this.preview;
    if (!p || !this.canStart) return;
    const name = this.organizations.find(o => o.id === this.organizationId)?.label ?? 'the organization';
    this.confirm.confirm({
      key: 'cat-sync',
      header: 'Start sync?',
      icon: 'pi pi-sync',
      message: `${p.new} new and ${p.update} updated products for ${name}; ${p.skipped} skipped. Its prices, stock, reorder levels and `
        + 'batches on products it already has are not changed.',
      acceptLabel: 'Start sync',
      rejectLabel: 'Cancel',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.start()
    });
  }

  start(): void {
    const request = this.previewed;
    if (!request || this.starting) return;
    this.starting = true;
    this.error = '';
    this.api.startSync(request).subscribe({
      next: r => {
        this.starting = false;
        if (request.organizationId !== this.organizationId || !r?.result) return;
        this.invalidate();
        this.run = r.result;
        this.keep(r.result);
        this.startPolling(r.result.id);
      },
      error: err => {
        this.starting = false;
        if (request.organizationId !== this.organizationId) return;
        this.error = onboardingError(err, 'The sync could not be started.');
        if (err?.status === 409) this.loadRuns(); // shows the run that is in the way
      }
    });
  }

  loadRuns(): void {
    const org = this.organizationId;
    if (!org) return;
    this.runsRequest?.unsubscribe();
    this.historyLoading = true;
    this.historyError = '';
    this.runsRequest = this.api.syncRuns(org).subscribe({
      next: r => {
        this.historyLoading = false;
        this.runs = r?.result ?? [];
        const active = this.runs.find(isActive);
        if (active && this.polledId !== active.id) {
          this.run = active;
          this.startPolling(active.id);
        }
      },
      error: err => { this.historyLoading = false; this.historyError = onboardingError(err, 'The past runs could not be loaded.'); }
    });
  }

  retryPoll(): void {
    if (this.run) this.startPolling(this.run.id);
  }

  private startPolling(id: number): void {
    this.stopPolling();
    this.polledId = id;
    this.schedulePoll(id);
  }

  private schedulePoll(id: number): void {
    this.pollTimer = setTimeout(() => this.poll(id), SYNC_POLL_MS);
  }

  private poll(id: number): void {
    this.pollRequest = this.api.syncRun(id).subscribe({
      next: r => {
        const run = r?.result;
        if (!run) { this.pollFailed(id, null); return; }
        this.pollFailures = 0;
        this.run = run;
        this.keep(run);
        if (isActive(run)) { this.schedulePoll(id); return; }
        this.polledId = null;
        this.invalidate(); // a preview made while it ran no longer holds
      },
      error: err => this.pollFailed(id, err)
    });
  }

  private pollFailed(id: number, err: unknown): void {
    if (++this.pollFailures < POLL_TRIES) { this.schedulePoll(id); return; }
    this.polledId = null;
    this.pollError = onboardingError(err, 'The progress could not be read.');
  }

  private stopPolling(): void {
    if (this.pollTimer) clearTimeout(this.pollTimer);
    this.pollTimer = null;
    this.pollRequest?.unsubscribe();
    this.polledId = null;
    this.pollFailures = 0;
    this.pollError = '';
  }

  private keep(run: CatalogSyncRun): void {
    this.runs = this.runs.some(r => r.id === run.id) ? this.runs.map(r => r.id === run.id ? run : r) : [run, ...this.runs];
  }
}
