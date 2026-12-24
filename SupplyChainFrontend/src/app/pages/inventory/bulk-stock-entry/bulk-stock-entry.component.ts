import { CommonModule } from '@angular/common';
import { Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { CheckboxModule } from 'primeng/checkbox';
import { ConfirmationService, MessageService } from 'primeng/api';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DropdownModule } from 'primeng/dropdown';
import { InputTextModule } from 'primeng/inputtext';
import { PaginatorModule } from 'primeng/paginator';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { Subject, debounceTime } from 'rxjs';
import { FLOW } from '../../../shared/flow';
import { PHARMACY_MODULE } from '../../../shared/medicine';
import { InventoryService, WarehouseModel } from '../../../services/inventory.service';
import {
  BulkEntry, BulkEntryListItem, BulkGridFacets, BulkGridFilter, BulkGridRow, BulkLine, BulkStockEntryService
} from '../../../services/bulk-stock-entry.service';
import { AuthService } from '../../service/auth.service';
import { TenantService } from '../../service/tenant.service';
import {
  BulkLineVm, checkLines, emptyLine, fromServerLine, hasInput, summarize, toServerLine, today
} from './bulk-stock-entry.logic';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { SearchKeyDirective } from '../../../shared/directives/search-key.directive';

type Opt<T> = { label: string; value: T | null };

/**
 * Stock & price entry — one sheet for many products. Filter the catalogue (supplier, brand, category, salt…), type the
 * stock that came in and/or the selling price on as many rows as needed, change the filter and carry on: every typed row
 * is kept until Save. Save writes the draft and posts it, so stock, price and the till move together.
 */
@Component({
  selector: 'app-bulk-stock-entry',
  standalone: true,
  imports: [
    CommonModule, FormsModule, ButtonModule, CheckboxModule, ConfirmDialogModule, DropdownModule, InputTextModule,
    PaginatorModule, TableModule, TagModule, ToastModule, TooltipModule, LabelPipe, SearchKeyDirective, ...FLOW
  ],
  templateUrl: './bulk-stock-entry.component.html',
  styleUrls: ['./bulk-stock-entry.component.scss'],
  providers: [MessageService, ConfirmationService]
})
export class BulkStockEntryComponent implements OnInit {
  private readonly api = inject(BulkStockEntryService);
  private readonly inventory = inject(InventoryService);
  private readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);
  private readonly toast = inject(MessageService);
  private readonly confirm = inject(ConfirmationService);
  private readonly labels = inject(Labels);

  // ── Lookups ─────────────────────────────────────────────────────────────────
  warehouses: Opt<string>[] = [];
  categories: Opt<number>[] = [];
  suppliers: Opt<string>[] = [];
  brands: Opt<string>[] = [];
  salts: Opt<string>[] = [];
  forms: Opt<string>[] = [];

  // ── Filters ─────────────────────────────────────────────────────────────────
  warehouseUuid: string | null = null;
  search = '';
  categoryId: number | null = null;
  supplierUuid: string | null = null;
  brand: string | null = null;
  salt: string | null = null;
  form: string | null = null;
  zeroStockOnly = false;
  readonly search$ = new Subject<void>();

  // ── Grid ────────────────────────────────────────────────────────────────────
  rows: BulkGridRow[] = [];
  total = 0;
  first = 0;
  readonly pageSize = 50;
  isLoading = false;

  /** Everything typed so far, by variant: one line per batch. It survives a change of filter or page. */
  readonly edits = new Map<string, BulkLineVm[]>();
  /** Every row that has been shown, so a typed row can be checked and listed after its page is gone. */
  private readonly known = new Map<string, BulkGridRow>();
  /** Server problems of the last save, by the line they are about. */
  serverIssues = new Map<BulkLineVm, string[]>();

  draftUuid: string | null = null;
  private draftVersion: number | null = null;
  /** Unposted drafts of the organization, to open one on purpose. */
  drafts: Opt<string>[] = [];
  notes = '';
  isSaving = false;
  /** The reader's own calendar day: in UTC it is still yesterday until 5 am in Pakistan. */
  readonly day = today();

  /** Brand, salt and form, open or closed. */
  more = false;

  /** At or below the reorder level; without one, only an empty shelf. */
  isLow(r: BulkGridRow): boolean { return r.onHand <= (r.reorderLevel ?? 0); }

  /** What the lines typed for this product add to its stock. */
  added(r: BulkGridRow): number { return this.lines(r).reduce((sum, l) => sum + (l.quantity ?? 0), 0); }

  get isPharmacy(): boolean { return this.tenant.hasFeature(PHARMACY_MODULE); }
  /** Outside the Pharmacy module a batch-tracked product still needs somewhere to type its batch. */
  get showBatch(): boolean { return this.isPharmacy || this.rows.some(r => r.batchRequired); }
  get canPost(): boolean { return this.auth.hasPermission('STOCK_BULK_ENTRY_POST'); }

  ngOnInit(): void {
    this.search$.pipe(debounceTime(300)).subscribe(() => this.reload(true));
    this.inventory.getWarehouses().subscribe(res => {
      const list: WarehouseModel[] = res.result ?? [];
      this.warehouses = list.map(w => ({ label: `${w.name} (${w.code})`, value: w.uuid }));
      this.warehouseUuid = this.warehouses[0]?.value ?? null;
      this.loadDraft();
    });
    this.api.filters().subscribe(res => {
      const f: BulkGridFacets | undefined = res.result;
      this.categories = (f?.categories ?? []).map(c => ({ label: c.name, value: c.id }));
      this.suppliers = (f?.suppliers ?? []).map(s => ({ label: s.name, value: s.id }));
      this.brands = (f?.brands ?? []).map(b => ({ label: b, value: b }));
      this.salts = (f?.salts ?? []).map(b => ({ label: b, value: b }));
      this.forms = (f?.forms ?? []).map(b => ({ label: b, value: b }));
    });
  }

  /** The person's own newest draft is picked up again, so nothing typed and saved is lost. Others' are only listed. */
  private loadDraft(): void {
    this.api.list('DRAFT').subscribe({
      next: res => {
        const list = res.result ?? [];
        this.listDrafts(list);
        const latest = list.find(d => d.isMine);
        if (latest) this.openDraft(latest.uuid); else this.reload(true);
      },
      error: () => this.reload(true)
    });
  }

  private listDrafts(list: BulkEntryListItem[]): void {
    this.drafts = list.map(d => ({
      label: `${d.entryNumber} · ${d.warehouseName} · ${this.labels.get('stock.lines', { n: d.lineCount })} · ${this.labels.get(d.isMine ? 'stock.yours' : 'stock.another')}`, value: d.uuid
    }));
  }

  private openDraft(uuid: string): void {
    this.api.get(uuid).subscribe({
      next: r => { if (r.result) this.restore(r.result); this.reload(true); },
      error: () => this.reload(true)
    });
  }

  /** Opening another draft replaces what is on the sheet, so rows typed here are asked about first. */
  chooseDraft(uuid: string | null): void {
    if (!uuid || uuid === this.draftUuid) return;
    if (this.changed === 0) { this.openDraft(uuid); return; }
    this.confirm.confirm({
      header: this.labels.get('stock.replaceTitle'), message: this.labels.get('stock.replaceText'),
      icon: 'pi pi-exclamation-triangle', acceptLabel: this.labels.get('stock.replaceYes'), rejectLabel: this.labels.get('common.stay'), accept: () => this.openDraft(uuid)
    });
  }

  private restore(entry: BulkEntry): void {
    this.draftUuid = entry.uuid;
    this.draftVersion = entry.version ?? null;
    this.warehouseUuid = entry.warehouseUuid;
    this.notes = entry.notes ?? '';
    this.edits.clear();
    const lines = entry.lines.map(s => {
      const l = fromServerLine(s);
      if (!this.known.has(s.variantUuid)) this.known.set(s.variantUuid, this.rowOf(s));
      const same = this.edits.get(s.variantUuid);
      if (same) same.push(l); else this.edits.set(s.variantUuid, [l]);
      return l;
    });
    this.applyIssues(entry, lines);
  }

  /** Enough of a product to name and check its line before its page has been shown. The page's own row replaces it. */
  private rowOf(s: BulkLine): BulkGridRow {
    return {
      variantUuid: s.variantUuid, productUuid: '', sku: s.sku ?? '', name: s.productName ?? s.sku ?? this.labels.get('stock.item'), isMedicine: !!s.isMedicine,
      batchRequired: !!s.isMedicine || !!s.batchNumber, expiryRequired: !!s.isMedicine, onHand: 0, purchasePrice: 0
    };
  }

  /** Brings a row that needs fixing onto the screen. */
  show(row: BulkGridRow): void {
    this.clearFilterValues();
    this.search = row.sku;
    this.reload(true);
  }

  // ── Loading ─────────────────────────────────────────────────────────────────
  private filter(): BulkGridFilter {
    return {
      search: this.search, categoryId: this.categoryId, supplierUuid: this.supplierUuid, brand: this.brand,
      salt: this.salt, form: this.form, zeroStockOnly: this.zeroStockOnly, warehouseUuid: this.warehouseUuid,
      page: this.first / this.pageSize + 1, pageSize: this.pageSize
    };
  }

  reload(resetPage = false): void {
    if (resetPage) this.first = 0;
    this.isLoading = true;
    this.api.grid(this.filter()).subscribe({
      next: res => {
        this.rows = res.result?.items ?? [];
        this.total = res.result?.total ?? 0;
        for (const r of this.rows) this.known.set(r.variantUuid, r);
        this.isLoading = false;
      },
      error: () => {
        this.isLoading = false;
        this.toast.add({ severity: 'error', summary: this.labels.get('list.error'), detail: this.labels.get('stock.loadFailed') });
      }
    });
  }

  onPage(e: { first?: number }): void { this.first = e.first ?? 0; this.reload(); }

  clearFilters(): void { this.clearFilterValues(); this.reload(true); }

  private clearFilterValues(): void {
    this.search = ''; this.categoryId = null; this.supplierUuid = null; this.brand = null;
    this.salt = null; this.form = null; this.zeroStockOnly = false;
  }

  get hasFilters(): boolean {
    return !!(this.search || this.categoryId || this.supplierUuid || this.brand || this.salt || this.form || this.zeroStockOnly);
  }

  /** A changed warehouse changes every on-hand figure; typed rows stay. */
  onWarehouse(): void { this.reload(true); }

  // ── Editing ─────────────────────────────────────────────────────────────────
  /** The product's lines, one per batch; a product nobody typed in has one empty line. */
  lines(row: BulkGridRow): BulkLineVm[] {
    let list = this.edits.get(row.variantUuid);
    if (!list) { list = [emptyLine()]; this.edits.set(row.variantUuid, list); }
    return list;
  }

  /** Another batch of the same product. */
  addBatch(row: BulkGridRow): void { this.lines(row).push(emptyLine()); }

  removeBatch(row: BulkGridRow, l: BulkLineVm): void {
    const list = this.lines(row);
    const at = list.indexOf(l);
    if (at < 0) return;
    list.splice(at, 1);
    this.serverIssues.delete(l);
    this.touched(row);
  }

  /** Called after every keystroke. Empty lines are left out when saving; what the server said about the product is stale now. */
  touched(row: BulkGridRow): void {
    const list = this.edits.get(row.variantUuid);
    if (!list) return;
    if (list.length === 0) this.edits.delete(row.variantUuid);
    for (const l of list) this.serverIssues.delete(l);
  }

  /** Numeric inputs hand back a string; an empty box is null. */
  num(row: BulkGridRow, l: BulkLineVm, key: 'quantity' | 'unitCost' | 'sellingPrice' | 'reorderLevel', value: string): void {
    const n = value.trim() === '' ? null : Number(value);
    l[key] = n !== null && Number.isFinite(n) ? n : null;
    this.touched(row);
  }

  /** The problems of each of the product's lines, in the order of lines(). */
  errors(row: BulkGridRow): string[][] {
    const list = this.lines(row);
    return checkLines(row, list, this.day, (key, values) => this.labels.get(key, values)).map((own, i) => [...own, ...(this.serverIssues.get(list[i]) ?? [])]);
  }

  hasInput = hasInput;

  /** Every line typed in, with its product: what a save sends, in this order. */
  private get entered(): { uuid: string; line: BulkLineVm }[] {
    return [...this.edits].flatMap(([uuid, list]) => list.filter(hasInput).map(line => ({ uuid, line })));
  }

  get changed(): number { return this.entered.length; }
  get summary() { return summarize(this.entered.map(e => e.line)); }

  get problems(): { row: BulkGridRow; messages: string[] }[] {
    const out: { row: BulkGridRow; messages: string[] }[] = [];
    for (const [uuid, list] of this.edits) {
      const row = this.known.get(uuid);
      if (!row || !list.some(hasInput)) continue;
      for (const messages of this.errors(row)) if (messages.length) out.push({ row, messages });
    }
    return out;
  }

  get canSave(): boolean { return !!this.warehouseUuid && this.changed > 0 && !this.isSaving; }

  discardAll(): void {
    this.confirm.confirm({
      header: this.labels.get('stock.clearTitle'),
      message: this.labels.get(this.draftUuid ? 'stock.clearDraftText' : 'stock.clearText', { n: this.changed }),
      icon: 'pi pi-exclamation-triangle', acceptLabel: this.labels.get('stock.clear'), rejectLabel: this.labels.get('stock.keep'),
      accept: () => {
        const uuid = this.draftUuid;
        this.edits.clear(); this.serverIssues.clear(); this.draftUuid = null; this.draftVersion = null;
        this.drafts = this.drafts.filter(d => d.value !== uuid);
        if (uuid) this.api.discard(uuid).subscribe({ error: () => undefined });
      }
    });
  }

  // ── Saving ──────────────────────────────────────────────────────────────────
  saveDraft(): void { this.save(false); }
  saveAndPost(): void { this.save(true); }

  private save(post: boolean): void {
    if (!this.canSave || !this.warehouseUuid) return;
    if (this.problems.length) {
      this.toast.add({ severity: 'warn', summary: this.labels.get('stock.fixTitle'), detail: this.labels.get('stock.fixText', { n: this.problems.length }) });
      return;
    }
    const sent = this.entered;
    const lines = sent.map(e => toServerLine(e.uuid, e.line));
    this.isSaving = true;
    this.api.save(this.draftUuid, { warehouseUuid: this.warehouseUuid, notes: this.notes || null, lines, version: this.draftUuid ? this.draftVersion : null }).subscribe({
      next: res => {
        const entry = res.result;
        if (!entry) { this.isSaving = false; return; }
        this.draftUuid = entry.uuid;
        this.draftVersion = entry.version ?? null;
        this.applyIssues(entry, sent.map(e => e.line));
        if (entry.issues.length) {
          this.isSaving = false;
          this.toast.add({ severity: 'warn', summary: this.labels.get('stock.notClean'), detail: this.labels.get('stock.notCleanText', { n: entry.issues.length }) });
          return;
        }
        if (!post) {
          this.isSaving = false;
          this.toast.add({ severity: 'success', summary: this.labels.get('stock.draftSaved'), detail: this.labels.get('stock.draftSavedText', { number: entry.entryNumber, n: lines.length }) });
          return;
        }
        this.api.post(entry.uuid).subscribe({
          next: r => {
            this.isSaving = false;
            const p = r.result;
            this.toast.add({
              severity: 'success', summary: this.labels.get('stock.saved'), life: 7000,
              detail: this.labels.get('stock.savedText', { number: p?.entryNumber ?? '', n: p?.stockLines ?? 0, products: p?.productsUpdated ?? 0 })
            });
            this.edits.clear(); this.serverIssues.clear(); this.draftUuid = null; this.draftVersion = null; this.notes = '';
            this.drafts = this.drafts.filter(d => d.value !== entry.uuid);
            this.reload();
          },
          error: err => { this.isSaving = false; this.failed(err); }
        });
      },
      error: err => { this.isSaving = false; this.failed(err); }
    });
  }

  private failed(err: { error?: { message?: string } }): void {
    this.toast.add({ severity: 'error', summary: this.labels.get('stock.notSaved'), detail: err.error?.message || this.labels.get('stock.notSavedText') });
  }

  /** The server names a problem's line by its place in the draft; lines are the screen's, in that same order. */
  private applyIssues(entry: BulkEntry, lines: BulkLineVm[]): void {
    this.serverIssues = new Map();
    for (const i of entry.issues) {
      const l = lines[i.row - 1];
      if (!l) continue;
      this.serverIssues.set(l, [...(this.serverIssues.get(l) ?? []), i.message]);
    }
  }

  /** Test ids of a further batch line end in its number. */
  sfx = (n: number) => (n ? `-${n}` : '');

  trackRow = (_: number, r: BulkGridRow) => r.variantUuid;
}
