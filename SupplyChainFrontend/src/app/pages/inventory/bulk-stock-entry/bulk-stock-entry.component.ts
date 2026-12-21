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
  BulkEntry, BulkGridFacets, BulkGridFilter, BulkGridRow, BulkStockEntryService
} from '../../../services/bulk-stock-entry.service';
import { AuthService } from '../../service/auth.service';
import { TenantService } from '../../service/tenant.service';
import {
  BulkLineVm, checkLine, emptyLine, fromServerLine, hasInput, summarize, toServerLine
} from './bulk-stock-entry.logic';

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
    PaginatorModule, TableModule, TagModule, ToastModule, TooltipModule, ...FLOW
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

  /** Everything typed so far, by variant. It survives a change of filter or page. */
  readonly edits = new Map<string, BulkLineVm>();
  /** Every row that has been shown, so a typed row can be checked and listed after its page is gone. */
  private readonly known = new Map<string, BulkGridRow>();
  /** Server problems of the last save, by variant. */
  serverIssues = new Map<string, string[]>();

  draftUuid: string | null = null;
  notes = '';
  isSaving = false;
  readonly day = new Date().toISOString().slice(0, 10);

  get isPharmacy(): boolean { return this.tenant.hasFeature(PHARMACY_MODULE); }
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

  /** The newest unposted draft is picked up again, so nothing typed and saved is lost. */
  private loadDraft(): void {
    this.api.list('DRAFT').subscribe({
      next: res => {
        const latest = (res.result ?? [])[0];
        if (!latest) { this.reload(true); return; }
        this.api.get(latest.uuid).subscribe({
          next: r => { if (r.result) this.restore(r.result); this.reload(true); },
          error: () => this.reload(true)
        });
      },
      error: () => this.reload(true)
    });
  }

  private restore(entry: BulkEntry): void {
    this.draftUuid = entry.uuid;
    this.warehouseUuid = entry.warehouseUuid;
    this.notes = entry.notes ?? '';
    this.edits.clear();
    for (const l of entry.lines) this.edits.set(l.variantUuid, fromServerLine(l));
    this.applyIssues(entry);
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
        this.toast.add({ severity: 'error', summary: 'Error', detail: 'Could not load the products.' });
      }
    });
  }

  onPage(e: { first?: number }): void { this.first = e.first ?? 0; this.reload(); }

  clearFilters(): void {
    this.search = ''; this.categoryId = null; this.supplierUuid = null; this.brand = null;
    this.salt = null; this.form = null; this.zeroStockOnly = false;
    this.reload(true);
  }

  get hasFilters(): boolean {
    return !!(this.search || this.categoryId || this.supplierUuid || this.brand || this.salt || this.form || this.zeroStockOnly);
  }

  /** A changed warehouse changes every on-hand figure; typed rows stay. */
  onWarehouse(): void { this.reload(true); }

  // ── Editing ─────────────────────────────────────────────────────────────────
  line(row: BulkGridRow): BulkLineVm {
    let l = this.edits.get(row.variantUuid);
    if (!l) { l = emptyLine(); this.edits.set(row.variantUuid, l); }
    return l;
  }

  /** Called after every keystroke: an untouched row leaves the draft again. */
  touched(row: BulkGridRow): void {
    const l = this.edits.get(row.variantUuid);
    if (l && !hasInput(l)) this.edits.delete(row.variantUuid);
    this.serverIssues.delete(row.variantUuid);
  }

  /** Numeric inputs hand back a string; an empty box is null. */
  num(row: BulkGridRow, key: 'quantity' | 'unitCost' | 'sellingPrice' | 'reorderLevel', value: string): void {
    const n = value.trim() === '' ? null : Number(value);
    this.line(row)[key] = n !== null && Number.isFinite(n) ? n : null;
    this.touched(row);
  }

  errors(row: BulkGridRow): string[] {
    const l = this.edits.get(row.variantUuid);
    const local = l ? checkLine(row, l, this.day) : [];
    return [...local, ...(this.serverIssues.get(row.variantUuid) ?? [])];
  }

  get changed(): number { return [...this.edits.values()].filter(hasInput).length; }
  get summary() { return summarize([...this.edits.values()]); }

  get problems(): { row: BulkGridRow; messages: string[] }[] {
    const out: { row: BulkGridRow; messages: string[] }[] = [];
    for (const [uuid, l] of this.edits) {
      const row = this.known.get(uuid);
      if (!row || !hasInput(l)) continue;
      const messages = this.errors(row);
      if (messages.length) out.push({ row, messages });
    }
    return out;
  }

  get canSave(): boolean { return !!this.warehouseUuid && this.changed > 0 && !this.isSaving; }

  discardAll(): void {
    this.confirm.confirm({
      header: 'Clear everything typed?',
      message: `This removes the ${this.changed} row(s) you have entered${this.draftUuid ? ' and discards the saved draft' : ''}.`,
      icon: 'pi pi-exclamation-triangle', acceptLabel: 'Clear', rejectLabel: 'Keep',
      accept: () => {
        const uuid = this.draftUuid;
        this.edits.clear(); this.serverIssues.clear(); this.draftUuid = null;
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
      this.toast.add({ severity: 'warn', summary: 'Fix the highlighted rows', detail: `${this.problems.length} row(s) have a problem.` });
      return;
    }
    const lines = [...this.edits.entries()].filter(([, l]) => hasInput(l)).map(([uuid, l]) => toServerLine(uuid, l));
    this.isSaving = true;
    this.api.save(this.draftUuid, { warehouseUuid: this.warehouseUuid, notes: this.notes || null, lines }).subscribe({
      next: res => {
        const entry = res.result;
        if (!entry) { this.isSaving = false; return; }
        this.draftUuid = entry.uuid;
        this.applyIssues(entry);
        if (entry.issues.length) {
          this.isSaving = false;
          this.toast.add({ severity: 'warn', summary: 'Not saved cleanly', detail: `${entry.issues.length} problem(s); see the highlighted rows.` });
          return;
        }
        if (!post) {
          this.isSaving = false;
          this.toast.add({ severity: 'success', summary: 'Draft saved', detail: `${entry.entryNumber}: ${lines.length} row(s). Nothing has moved yet.` });
          return;
        }
        this.api.post(entry.uuid).subscribe({
          next: r => {
            this.isSaving = false;
            const p = r.result;
            this.toast.add({
              severity: 'success', summary: 'Saved', life: 7000,
              detail: `${p?.entryNumber}: stock added on ${p?.stockLines ?? 0} row(s), price or reorder level changed on ${p?.productsUpdated ?? 0}. The till and warehouse are updated.`
            });
            this.edits.clear(); this.serverIssues.clear(); this.draftUuid = null; this.notes = '';
            this.reload();
          },
          error: err => { this.isSaving = false; this.failed(err); }
        });
      },
      error: err => { this.isSaving = false; this.failed(err); }
    });
  }

  private failed(err: { error?: { message?: string } }): void {
    this.toast.add({ severity: 'error', summary: 'Not saved', detail: err.error?.message || 'The sheet could not be saved.' });
  }

  private applyIssues(entry: BulkEntry): void {
    this.serverIssues = new Map();
    for (const i of entry.issues) {
      const uuid = entry.lines[i.row - 1]?.variantUuid;
      if (!uuid) continue;
      this.serverIssues.set(uuid, [...(this.serverIssues.get(uuid) ?? []), i.message]);
    }
  }

  trackRow = (_: number, r: BulkGridRow) => r.variantUuid;
}
