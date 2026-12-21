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
  styles: [`
    .sy-head { display: flex; align-items: center; gap: .8rem; }
    .sy-ico { width: 2.5rem; height: 2.5rem; border-radius: .6rem; background: var(--sms-primary-soft); color: var(--sms-primary-text);
              display: inline-flex; align-items: center; justify-content: center; font-size: 1.1rem; flex: none; }
    .sy-title { font-weight: 700; font-size: 1.05rem; }
    .sy-sub { font-size: .8125rem; color: var(--text-color-secondary); font-weight: 400; }
    .sy-body { padding: .25rem 1.25rem 1rem; display: flex; flex-direction: column; gap: .75rem; max-height: calc(100vh - 12rem); overflow-y: auto; }
    .sy-steps { display: flex; gap: .5rem; list-style: none; margin: 0; padding: 0; font-size: .8125rem; color: var(--text-color-secondary); }
    .sy-steps li { display: flex; align-items: center; gap: .4rem; padding: .3rem .75rem .3rem .35rem; border-radius: 999px; border: 1px solid var(--sms-border); }
    .sy-steps li span { width: 1.35rem; height: 1.35rem; border-radius: 50%; background: var(--sms-surface-2); display: inline-flex; align-items: center; justify-content: center; font-weight: 700; font-size: .75rem; }
    .sy-steps li.on { color: var(--sms-primary-text); border-color: var(--sms-primary); background: var(--sms-primary-soft); font-weight: 600; }
    .sy-steps li.on span { background: var(--sms-primary); color: #fff; }
    .sy-steps li.done span { background: var(--sms-ok); color: #fff; }
    .sy-safe { margin: 0; }
    .sy-grid { display: grid; grid-template-columns: 21rem 1fr; gap: .9rem; align-items: start; }
    @media (max-width: 52rem) { .sy-grid { grid-template-columns: 1fr; } }
    .sy-card { border: 1px solid var(--sms-border); border-radius: .6rem; padding: .85rem 1rem; background: var(--sms-surface, #fff); display: flex; flex-direction: column; gap: .6rem; min-width: 0; }
    .sy-right { min-height: 14rem; }
    .sy-h { margin: 0; font-size: .9rem; display: flex; align-items: center; gap: .5rem; }
    .sy-n { width: 1.3rem; height: 1.3rem; border-radius: 50%; background: var(--sms-primary-soft); color: var(--sms-primary-text); font-size: .75rem; display: inline-flex; align-items: center; justify-content: center; }
    .sy-fld { display: flex; flex-direction: column; gap: .25rem; }
    .sy-fld label { font-size: .75rem; font-weight: 600; color: var(--text-color-secondary); }
    .sy-hint { font-size: .75rem; color: var(--text-color-secondary); font-weight: 400; }
    .sy-more { display: flex; align-items: center; gap: .4rem; background: none; border: 0; padding: .25rem 0; font: inherit; font-size: .8125rem; font-weight: 600; cursor: pointer; color: var(--text-color); text-align: left; }
    .sy-more i { font-size: .7rem; }
    .sy-dot { width: .5rem; height: .5rem; border-radius: 50%; background: var(--sms-primary); }
    .sy-count { background: var(--sms-surface-2); border-radius: 999px; padding: 0 .5rem; font-size: .75rem; }
    .sy-narrow { display: flex; flex-direction: column; gap: .6rem; padding-left: 1rem; border-left: 2px solid var(--sms-border); }
    .sy-empty { display: flex; flex-direction: column; align-items: center; justify-content: center; text-align: center; gap: .4rem; padding: 2rem 1rem; color: var(--text-color-secondary); flex: 1; }
    .sy-empty i { font-size: 1.75rem; opacity: .6; }
    .sy-tiles { display: grid; grid-template-columns: repeat(4, 1fr); gap: .5rem; }
    .sy-tile { border: 1px solid var(--sms-border); border-radius: .5rem; padding: .5rem .6rem; display: flex; flex-direction: column; gap: .1rem; background: var(--sms-surface-2); }
    .sy-tile b { display: block; font-size: 1.35rem; line-height: 1.1; color: var(--text-color); }
    .sy-tile span { font-size: .75rem; color: var(--text-color-secondary); }
    .sy-tile.new b { color: var(--sms-ok); } .sy-tile.upd b { color: var(--sms-primary-text); } .sy-tile.skp b { color: var(--sms-warn); }
    .sy-line { margin: 0; font-size: .8125rem; display: flex; gap: .4rem; align-items: baseline; }
    .sy-line i { color: var(--text-color-secondary); font-size: .8rem; }
    .sy-samples { max-height: 13rem; overflow-y: auto; }
    .sy-pill { margin-left: auto; font-size: .75rem; padding: .1rem .6rem; border-radius: 999px; background: var(--sms-surface-2); font-weight: 600; }
    .sy-pill.ok { background: color-mix(in srgb, var(--sms-ok) 18%, transparent); color: var(--sms-ok); }
    .sy-pill.bad { background: color-mix(in srgb, var(--sms-danger) 15%, transparent); color: var(--sms-danger); }
    .sy-pill.run { background: var(--sms-primary-soft); color: var(--sms-primary-text); }
    .sy-done { color: var(--sms-ok); margin: 0; }
    .sy-msgs { max-height: 9rem; overflow-y: auto; margin: 0; }
    .sy-hist { border-top: 1px solid var(--sms-border); padding-top: .4rem; }
    .sy-foot-hint { margin-right: auto; font-size: .8125rem; color: var(--text-color-secondary); }
  `],
  template: `
<p-confirmDialog key="cat-sync"></p-confirmDialog>
<p-dialog [visible]="true" (visibleChange)="$event || closed.emit()" [modal]="true" [draggable]="false" [style]="{ width: '62rem', maxWidth: '96vw' }"
          [contentStyle]="{ padding: '0' }">
  <ng-template pTemplate="header">
    <div class="sy-head">
      <span class="sy-ico"><i class="pi pi-sync"></i></span>
      <div><div class="sy-title">Sync catalog to organization</div>
        <div class="sy-sub">Copy a catalog category into an organization's products and keep those copies current.</div></div>
    </div>
  </ng-template>

  <div class="sy-body" data-testid="sync-dialog">
    <ol class="sy-steps" aria-label="Steps">
      <li [class.on]="step === 1" [class.done]="step > 1"><span>1</span> Choose</li>
      <li [class.on]="step === 2" [class.done]="step > 2"><span>2</span> Preview</li>
      <li [class.on]="step === 3"><span>3</span> Sync</li>
    </ol>

    <div class="ob-note sy-safe" data-testid="sync-safety"><i class="pi pi-shield"></i>
      <div>Sync never changes the organization's prices, stock, reorder levels or batches on products it already has.</div></div>

    <div class="sy-grid">
      <!-- 1. What to sync -->
      <section class="sy-card">
        <h3 class="sy-h"><span class="sy-n">1</span> What to sync</h3>
        <div class="sy-fld"><label class="sf-req" for="sy-org">Organization</label>
          <p-select inputId="sy-org" [options]="organizations" optionLabel="label" optionValue="id" [ngModel]="organizationId"
                    (ngModelChange)="onOrganization($event)" [filter]="true" filterBy="label" (onFilter)="onOrganizationSearch($event.filter)"
                    appendTo="body" placeholder="Choose an organization" styleClass="w-full" data-testid="sy-org"></p-select></div>
        <div class="sy-fld"><label class="sf-req" for="sy-cat">Catalog category</label>
          <p-select inputId="sy-cat" [options]="categoryOptions" optionLabel="label" optionValue="id" [ngModel]="categoryId"
                    (ngModelChange)="onCategory($event)" [filter]="true" appendTo="body" placeholder="Choose a category"
                    styleClass="w-full" data-testid="sy-category"></p-select>
          <span class="sy-hint">Sub-categories are separate and are synced on their own.</span></div>

        <button type="button" class="sy-more" (click)="narrow = !narrow" [attr.aria-expanded]="narrow">
          <i class="pi" [ngClass]="narrow || manufacturer || search ? 'pi-chevron-down' : 'pi-chevron-right'"></i>
          Narrow down <span class="sy-hint">(optional)</span>
          <span class="sy-dot" *ngIf="manufacturer || search"></span>
        </button>
        <div *ngIf="narrow || manufacturer || search" class="sy-narrow">
          <div class="sy-fld"><label for="sy-man">Manufacturer</label>
            <p-select inputId="sy-man" [options]="manufacturers" [ngModel]="manufacturer" (ngModelChange)="manufacturer = $event; invalidate()"
                      [filter]="true" [showClear]="true" [virtualScroll]="true" [virtualScrollItemSize]="38" [disabled]="!categoryId"
                      appendTo="body" placeholder="All manufacturers" styleClass="w-full" data-testid="sy-manufacturer"></p-select></div>
          <div class="sy-fld"><label for="sy-search">Search</label>
            <input pInputText id="sy-search" [ngModel]="search" (ngModelChange)="search = $event; invalidate()" maxlength="200"
                   placeholder="Name, code or generic name" class="w-full" data-testid="sy-search" /></div>
        </div>

        <div class="ob-note er" *ngIf="noInventory" data-testid="sy-no-inventory"><i class="pi pi-ban"></i>
          <div>This organization does not have the Inventory module, so nothing can be synced to it.</div></div>
        <div class="ob-note er" *ngIf="error" data-testid="sy-error"><i class="pi pi-times-circle"></i><div>{{ error }}</div></div>
      </section>

      <!-- 2/3. What will happen / what is happening -->
      <section class="sy-card sy-right">
        <ng-container *ngIf="!preview && !run">
          <div class="sy-empty">
            <i class="pi pi-eye"></i>
            <b>{{ previewing ? 'Working it out…' : 'Nothing previewed yet' }}</b>
            <span>{{ canPreview ? 'Press “Preview changes” to see exactly what would be added or updated. Nothing is changed yet.'
                                : 'Choose an organization and a category first.' }}</span>
          </div>
        </ng-container>

        <section *ngIf="preview && !run" data-testid="sy-result">
          <h3 class="sy-h"><span class="sy-n">2</span> What will happen</h3>
          <div class="sy-tiles">
            <div class="sy-tile new"><span data-testid="sy-new"><b>{{ preview.new | number }}</b> new</span></div>
            <div class="sy-tile upd"><span data-testid="sy-update"><b>{{ preview.update | number }}</b> to update</span></div>
            <div class="sy-tile"><span data-testid="sy-unchanged"><b>{{ preview.unchanged | number }}</b> unchanged</span></div>
            <div class="sy-tile skp"><span data-testid="sy-skipped"><b>{{ preview.skipped | number }}</b> skipped</span></div>
          </div>
          <p class="sy-line"><b>{{ preview.total | number }}</b> products selected.</p>
          <p class="sy-line ob-sm" *ngIf="preview.keptOwnEdits"><i class="pi pi-info-circle"></i> {{ preview.keptOwnEdits | number }} have values the organization changed; those are kept.</p>
          <p class="sy-line ob-sm" *ngIf="preview.priceChanges"><i class="pi pi-info-circle"></i> {{ preview.priceChanges | number }} have a new catalog price; the organization's price is not touched.</p>
          <p class="sy-line ob-sm" data-testid="sy-prices"><i class="pi pi-tag"></i> {{ preview.pricesWillBeCopied
            ? 'Catalog prices are copied to new products only.'
            : "Catalog prices are not copied: new products get no price (the currency is not the organization's, or there is none)." }}</p>
          <div class="ob-scroll sy-samples" *ngIf="preview.samples.length">
            <table class="ob-matrix" style="width:100%;min-width:30rem">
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
          <h3 class="sy-h"><span class="sy-n">3</span> {{ run.categoryName }}
            <span class="sy-pill" [class.ok]="run.status === 'Completed'" [class.bad]="run.status === 'Failed'" [class.run]="running"
                  data-testid="sy-status">{{ run.status }}</span></h3>
          <p-progressbar [value]="percent(run)" [showValue]="false" [style]="{ height: '10px' }"></p-progressbar>
          <p class="sy-line" data-testid="sy-progress">{{ run.processed | number }} of {{ run.total | number }} processed: {{ run.created | number }} created,
            {{ run.updated | number }} updated, {{ run.unchanged | number }} unchanged, {{ run.skipped | number }} skipped.</p>
          <p class="ob-mu ob-sm" *ngIf="running"><i class="pi pi-spin pi-spinner"></i> You can close this window; the sync carries on.</p>
          <p class="ob-sm sy-done" *ngIf="run.status === 'Completed'"><i class="pi pi-check-circle"></i> Finished. The organization's products are up to date.</p>
          <ul class="ob-sm sy-msgs" *ngIf="run.messages.length" data-testid="sy-messages">
            <li *ngFor="let m of run.messages">{{ m }}</li></ul>
        </section>
        <div class="ob-note er" *ngIf="pollError" data-testid="sy-poll-error"><i class="pi pi-exclamation-triangle"></i>
          <div class="grow">{{ pollError }}</div><p-button label="Retry" size="small" [text]="true" (onClick)="retryPoll()"></p-button></div>
      </section>
    </div>

    <!-- Earlier runs, out of the way -->
    <section *ngIf="organizationId" data-testid="sy-history" class="sy-hist">
      <button type="button" class="sy-more" (click)="showPast = !showPast" [attr.aria-expanded]="showPast">
        <i class="pi" [ngClass]="showPast ? 'pi-chevron-down' : 'pi-chevron-right'"></i> Past runs for this organization
        <span class="sy-count" *ngIf="runs.length">{{ runs.length }}</span>
      </button>
      <ng-container *ngIf="showPast">
        <div class="sf-empty" *ngIf="historyLoading"><i class="pi pi-spin pi-spinner"></i> Loading…</div>
        <div class="ob-note er" *ngIf="historyError" data-testid="sy-history-error"><i class="pi pi-exclamation-triangle"></i>
          <div class="grow">{{ historyError }}</div><p-button label="Retry" size="small" [text]="true" (onClick)="loadRuns()"></p-button></div>
        <p class="ob-mu" *ngIf="!historyLoading && !historyError && !runs.length" data-testid="sy-history-empty">Nothing synced to this organization yet.</p>
        <div class="ob-scroll sy-samples" *ngIf="runs.length">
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
      </ng-container>
    </section>
  </div>

  <ng-template pTemplate="footer">
    <span class="sy-foot-hint">{{ hint }}</span>
    <p-button label="Close" [text]="true" (onClick)="closed.emit()" data-testid="sy-close"></p-button>
    <p-button *ngIf="!preview || run" label="Preview changes" icon="pi pi-eye" [outlined]="!!run" [disabled]="!canPreview || running" [loading]="previewing"
              (onClick)="runPreview()" data-testid="sy-preview"></p-button>
    <p-button *ngIf="preview && !run" label="Start sync" icon="pi pi-sync" [disabled]="!canStart" [loading]="starting" (onClick)="confirmStart()"
              data-testid="sy-start"></p-button>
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
  narrow = false;
  showPast = false;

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
  /** Where the user is: 1 choose, 2 preview shown, 3 a run on screen. */
  get step(): 1 | 2 | 3 { return this.run ? 3 : this.preview ? 2 : 1; }
  /** One line saying what to do next. */
  get hint(): string {
    if (this.running) return 'Syncing…';
    if (this.run) return '';
    if (this.preview) return this.preview.total ? 'Happy with this? Start the sync.' : 'Nothing to sync with these choices.';
    return this.canPreview ? 'Next: preview the changes.' : 'Choose an organization and a category.';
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
    if (!this.canPreview || this.running) return;
    this.invalidate();
    this.run = null;   // a finished run makes way for the new preview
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
