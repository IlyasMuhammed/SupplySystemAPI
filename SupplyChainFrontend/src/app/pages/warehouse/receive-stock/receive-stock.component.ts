import { Component, ElementRef, HostListener, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ConfirmationService, MessageService } from 'primeng/api';
import { AutoCompleteModule } from 'primeng/autocomplete';
import { ButtonModule } from 'primeng/button';
import { CalendarModule } from 'primeng/calendar';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { InputTextModule } from 'primeng/inputtext';
import { ToastModule } from 'primeng/toast';
import { LabelPipe, LabelValues, Labels } from '../../../layout/labels/labels';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { InventoryService } from '../../../services/inventory.service';
import { MoneyService } from '../../../services/money.service';
import { ReceiveItem, ReceiveOrder, ReceiveResult, ReceiveStockService, SavedReceipt } from '../../../services/receive-stock.service';
import { SupplierService } from '../../../services/supplier.service';
import { AttachmentListComponent } from '../../../shared/attachment-list/attachment-list.component';
import { fromDateOnly } from '../../../shared/date-only';
import { AutoCompleteOpenOnFocusDirective } from '../../../shared/directives/autocomplete-open-on-focus.directive';
import { FLOW } from '../../../shared/flow';
import { AuthService } from '../../service/auth.service';
import { ItemSearchComponent } from './item-search.component';
import { QuickItemComponent } from './quick-item.component';
import {
  Field, Problem, Row, accepted, amount, anotherBatch, arrived, expiresWithin, expiryText, matchesBill, parseExpiry, piecesPerPack, rowOfItem, rowOfOrder, rowProblems, toLine, totals
} from './receive-lines';

const LIST = '/portal/pages/warehouse/grn';
/** Bill only, chosen by the user (as opposed to not answered yet: null). */
const NO_ORDER = 'none';
const SHORT_EXPIRY_MONTHS = 6;

interface Supplier { uuid: string; name: string; }

/**
 * Receive Stock: the supplier's bill first, then what came. With an order its lines are filled in; without one the bill is enough.
 * One page for every business: only the labels differ (layout/labels).
 */
@Component({
  selector: 'app-receive-stock',
  standalone: true,
  imports: [
    CommonModule, FormsModule, AutoCompleteModule, AutoCompleteOpenOnFocusDirective, ButtonModule, CalendarModule, ConfirmDialogModule, InputTextModule, ToastModule,
    AttachmentListComponent, ItemSearchComponent, QuickItemComponent, LabelPipe, ...FLOW
  ],
  providers: [ConfirmationService, MessageService],
  templateUrl: './receive-stock.component.html',
  styleUrls: ['./receive-stock.component.scss']
})
export class ReceiveStockComponent implements OnInit {
  private readonly api = inject(ReceiveStockService);
  private readonly suppliers = inject(SupplierService);
  private readonly inventory = inject(InventoryService);
  private readonly auth = inject(AuthService);
  private readonly money = inject(MoneyService);
  private readonly labels = inject(Labels);
  private readonly toast = inject(MessageService);
  private readonly confirms = inject(ConfirmationService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly search = viewChild(ItemSearchComponent);

  /** Known before saving, so a document can be attached first. A receipt opened again keeps its own. */
  uuid: string = crypto.randomUUID();
  readonly number = signal('');
  readonly auditOn = signal(false);
  readonly canCreate = this.auth.hasPermission('STOCK_MANAGE');
  readonly canSetAudit = this.auth.hasPermission('SYSTEM_CONFIGURE');

  supplier: Supplier | null = null;
  supplierList: Supplier[] = [];
  billNumber = '';
  billTotal: number | null = null;
  readonly orders = signal<ReceiveOrder[] | null>(null);
  /** An order's uuid, NO_ORDER, or null while the question is open. */
  readonly choice = signal<string | null>(null);
  readonly order = computed(() => this.orders()?.find((o) => o.uuid === this.choice()) ?? null);
  readonly noOrder = NO_ORDER;

  rows: Row[] = [];
  readonly quick = signal<{ barcode: string; name: string } | null>(null);
  readonly menuFor = signal<number | null>(null);

  warehouses: { uuid: string; name: string }[] = [];
  warehouseUuid: string | null = null;
  receivedAt = new Date();
  deliveryNoteNo = '';
  vehicleNo = '';
  driverName = '';
  notes = '';

  readonly saving = signal<'later' | 'finish' | null>(null);
  readonly loading = signal(false);
  /** After the first try, what is missing is marked. */
  readonly checked = signal(false);
  readonly currency = computed(() => this.money.currencies().find((c) => (c.baseFor as string[] | undefined)?.includes('PURCHASE') || c.isRateCurrency)?.code ?? '');
  readonly reasons: { value: string; key: LabelKey }[] = [
    { value: 'Damaged', key: 'receive.reasonDamaged' }, { value: 'Wrong item', key: 'receive.reasonWrong' },
    { value: 'Short expiry', key: 'receive.reasonShort' }, { value: 'Over qty', key: 'receive.reasonOver' }
  ];
  private done = false;

  readonly accepted = accepted;
  readonly amount = amount;

  ngOnInit(): void {
    this.money.ensureLoaded();
    this.api.auditOn().subscribe({ next: (on) => this.auditOn.set(on), error: () => {} });
    this.inventory.getWarehouses().subscribe({
      next: (r) => {
        this.warehouses = (r.result ?? []).filter((w) => w.isActive).map((w) => ({ uuid: w.uuid, name: `${w.name} (${w.code})` }));
        this.warehouseUuid ??= this.warehouses[0]?.uuid ?? null;
      },
      error: () => this.say('error', 'receive.loadFailed', { what: this.labels.get('receive.into') })
    });
    const draft = this.route.snapshot.queryParamMap.get('draft');
    if (draft) this.open(draft);
  }

  // ── The bill ───────────────────────────────────────────────────────────────

  findSuppliers(query: string): void {
    this.suppliers.getSuppliers({ status: 'ACTIVE', search: query?.trim() || undefined, pageSize: 50 }).subscribe({
      next: (r) => { this.supplierList = (r.result?.data ?? []).map((s) => ({ uuid: s.uuid, name: s.supplierName })); },
      error: () => { this.supplierList = []; this.say('error', 'receive.loadFailed', { what: this.labels.get('receive.suppliers') }); }
    });
  }

  private lastSupplier: string | null = null;
  supplierChanged(value: Supplier | string | null): void {
    const uuid = value && typeof value === 'object' ? value.uuid : null;
    if (uuid === this.lastSupplier) return;
    this.lastSupplier = uuid;
    this.rows = this.rows.filter((r) => !r.poLineUuid);
    this.orders.set(null);
    this.choice.set(null);
    if (uuid) this.loadOrders(uuid);
  }

  private loadOrders(supplierId: string, then?: () => void): void {
    this.api.orders(supplierId).subscribe({
      next: (orders) => {
        if (this.supplier?.uuid !== supplierId) return;
        this.orders.set(orders);
        if (then) then();
        else if (!orders.length) this.choice.set(NO_ORDER);
      },
      error: () => this.say('error', 'receive.loadFailed', { what: this.labels.get('receive.orders') })
    });
  }

  /** From the question or the box: an order's uuid or NO_ORDER. */
  choose(value: string | null): void {
    const before = this.order();
    if (value === this.choice() || !value) return;
    const typed = this.rows.some((r) => r.poLineUuid && (r.batch || r.expiry || r.rejected || r.free));
    if (!before || !typed) return this.setOrder(value);
    this.ask('receive.replaceTitle', this.labels.get('receive.replaceText', { number: before.poNumber }), 'receive.replace', 'common.cancel', () => this.setOrder(value), () => {
      // The box already shows the new choice: put the old one back.
      const old = this.choice();
      this.choice.set(null);
      setTimeout(() => this.choice.set(old));
    });
  }

  private setOrder(value: string): void {
    const extras = this.rows.filter((r) => !r.poLineUuid);
    this.choice.set(value);
    const order = this.order();
    // Typed before the order was chosen, and on it: the order's line takes over what was typed.
    const lines = (order?.lines ?? []).map((l) => {
      const row = rowOfOrder(l);
      const at = extras.findIndex((x) => x.item && x.item.variantUuid === l.item?.variantUuid);
      if (at < 0) return row;
      const [x] = extras.splice(at, 1);
      return { ...row, batch: x.batch, expiry: x.expiry, quantity: x.quantity ?? row.quantity, free: x.free, rejected: x.rejected, reason: x.reason, price: x.quantity ? x.price : row.price };
    });
    this.rows = [...lines, ...extras];
    if (order?.warehouseUuid && this.warehouses.some((w) => w.uuid === order.warehouseUuid)) this.warehouseUuid = order.warehouseUuid;
    if (lines.length) this.focus(lines[0], 'batch');
    else setTimeout(() => this.search()?.focus());
  }

  // ── Items ──────────────────────────────────────────────────────────────────

  scanned(text: string): void {
    const code = text.toLowerCase();
    const row = this.rows.find((r) => r.item && [r.item.barcode, r.item.sku].some((c) => c?.toLowerCase() === code));
    if (row) return this.focus(row, 'batch');
    this.api.byBarcode(text).subscribe({
      next: ([item]) => (item ? this.add(item) : this.quick.set(/^[\w-]*\d[\w-]*$/.test(text) && text.length >= 6 ? { barcode: text, name: '' } : { barcode: '', name: text })),
      error: () => this.say('error', 'receive.loadFailed', { what: this.labels.get('receive.search') })
    });
  }

  /** An item already on the bill is not added twice: the cursor goes to it. */
  add(item: ReceiveItem): void {
    let row = this.rows.find((r) => r.item?.variantUuid === item.variantUuid);
    if (!row) this.rows.push((row = rowOfItem(item)));
    this.focus(row, 'batch');
  }

  quickAdded(e: { item: ReceiveItem; note?: string }): void {
    this.quick.set(null);
    this.add(e.item);
    if (e.note) this.toast.add({ severity: 'info', summary: e.note, life: 8000 });
  }

  closeQuick(): void { this.quick.set(null); setTimeout(() => this.search()?.focus()); }

  splitBatch(row: Row): void {
    const extra = anotherBatch(row);
    const same = (r: Row) => (row.poLineUuid ? r.poLineUuid === row.poLineUuid : r.item?.variantUuid === row.item?.variantUuid);
    const last = this.rows.reduce((at, r, i) => (same(r) ? i : at), 0);
    this.rows.splice(last + 1, 0, extra);
    this.focus(extra, 'batch');
  }

  remove(row: Row): void { this.menuFor.set(null); this.rows = this.rows.filter((r) => r !== row); }

  isExtra(row: Row): boolean { return !!this.order() && !row.poLineUuid; }
  isFirstOfItem(row: Row): boolean { return this.rows.find((r) => (row.poLineUuid ? r.poLineUuid === row.poLineUuid : r.item?.variantUuid === row.item?.variantUuid)) === row; }

  tidyExpiry(row: Row): void {
    const date = parseExpiry(row.expiry);
    if (date) row.expiry = expiryText(date);
  }

  shortExpiry(row: Row): boolean {
    const date = parseExpiry(row.expiry);
    return !!date && expiresWithin(date, SHORT_EXPIRY_MONTHS);
  }

  priceRaised(row: Row): boolean { return row.item?.lastPrice != null && row.price !== null && row.price > row.item.lastPrice; }
  belowCost(row: Row): boolean { return row.salePrice !== null && row.price !== null && row.salePrice < row.price; }

  /** What one tablet costs, free packs counted. */
  each(row: Row): number | null {
    const pieces = piecesPerPack(row.item?.packSize);
    const units = (row.quantity ?? 0) + (row.free ?? 0);
    return pieces && units && row.price ? amount(row) / (units * pieces) : null;
  }

  // ── Keyboard ───────────────────────────────────────────────────────────────

  @HostListener('document:keydown.f2', ['$event'])
  toSearch(e: Event): void { e.preventDefault(); this.search()?.focus(); }

  @HostListener('document:click')
  closeMenu(): void { this.menuFor.set(null); }

  /** Tab already goes box by box and row by row; Enter does the same. Up and down must not change a number by accident. */
  tableKey(e: KeyboardEvent): void {
    const box = e.target as HTMLElement;
    if (!box.dataset['f']) return;
    if ((e.key === 'ArrowUp' || e.key === 'ArrowDown') && box.tagName === 'INPUT') return e.preventDefault();
    if (e.key !== 'Enter') return;
    e.preventDefault();
    const boxes = [...this.host.nativeElement.querySelectorAll<HTMLElement>('[data-f], [data-after-lines]')];
    this.select(boxes[boxes.indexOf(box) + 1]);
  }

  private focus(row: Row, field: Field): void { setTimeout(() => this.select(this.host.nativeElement.querySelector<HTMLElement>(`[data-f="${row.id}-${field}"]`))); }

  private select(box: HTMLElement | null | undefined): void {
    box?.focus();
    if (box instanceof HTMLInputElement) box.select();
    box?.scrollIntoView({ block: 'nearest' });
  }

  // ── What is missing ────────────────────────────────────────────────────────

  get sums() { return totals(this.rows); }
  get matches(): boolean { return matchesBill(this.sums.amount, this.billTotal); }
  get difference(): number { return Math.round((this.sums.amount - (this.billTotal ?? 0)) * 100) / 100; }

  problem(row: Row, field: Field): string {
    // A date or price typed wrong is said at once; an empty box only after the first try.
    const p: Problem | undefined = rowProblems(row, this.rows)[field];
    if (!p || (!this.checked() && ['receive.needBatch', 'receive.needExpiry', 'receive.needReason', 'receive.needPrice', 'receive.needQuantity'].includes(p.key))) return '';
    return this.labels.get(p.key, { n: p.n ?? '', price: p.n ?? '' });
  }

  /** Everything to put right before receiving, with the box each is about. */
  missing(): { text: string; box: string }[] {
    const list: { text: string; box: string }[] = [];
    const need = (ok: unknown, key: LabelKey, box: string) => { if (!ok) list.push({ text: this.labels.get(key), box }); };
    need(this.supplier?.uuid, 'receive.needSupplier', '#rs-supplier input');
    need(this.billNumber.trim(), 'receive.needBill', '#rs-bill');
    need(this.billTotal !== null, 'receive.needTotal', '#rs-total');
    if (this.supplier?.uuid) need(this.choice(), 'receive.needOrder', '#rs-order');
    need(this.rows.some(arrived), 'receive.needLines', this.rows.length ? `[data-f="${this.rows[0].id}-quantity"]` : 'app-item-search input');
    for (const row of this.rows) for (const [field, p] of Object.entries(rowProblems(row, this.rows)))
      list.push({ text: `${row.name}: ${this.labels.get(p.key, { n: p.n ?? '', price: p.n ?? '' })}`, box: `[data-f="${row.id}-${field}"]` });
    need(this.warehouseUuid, 'receive.needPlace', '#rs-into');
    if (this.billTotal !== null && this.rows.some(arrived)) need(this.matches, 'receive.totalDiffers', '#rs-total');
    return list;
  }

  // ── Saving ─────────────────────────────────────────────────────────────────

  save(finish: boolean, sameBillAgain = false): void {
    if (this.saving()) return;
    if (!finish && !this.supplier?.uuid) {
      this.select(this.host.nativeElement.querySelector<HTMLElement>('#rs-supplier input'));
      return this.say('warn', 'receive.needSupplier');
    }
    if (finish) {
      this.checked.set(true);
      const missing = this.missing();
      if (missing.length) {
        this.toast.clear();
        this.toast.add({ severity: 'warn', summary: missing.length === 1 ? missing[0].text : this.labels.get('receive.fix', { n: missing.length, first: missing[0].text }), life: 7000 });
        return void setTimeout(() => this.select(this.host.nativeElement.querySelector<HTMLElement>(missing[0].box)));
      }
    }
    this.saving.set(finish ? 'finish' : 'later');
    const choice = this.choice();
    this.api.save({
      uuid: this.uuid, finish, sameBillAgain, supplierId: this.supplier!.uuid, supplierName: this.supplier!.name, billNumber: this.billNumber.trim() || null, billTotal: this.billTotal,
      poUuid: choice && choice !== NO_ORDER ? choice : null, warehouseUuid: this.warehouseUuid, receivedAt: (this.receivedAt ?? new Date()).toISOString(),
      deliveryNoteNo: this.deliveryNoteNo.trim() || null, vehicleNo: this.vehicleNo.trim() || null, driverName: this.driverName.trim() || null, notes: this.notes.trim() || null,
      // Only a price changed here is a new price: an audit may take days, and the item's price may move meanwhile.
      lines: this.rows.map(toLine).map((l, i) => ({ ...l, salePrice: l.salePrice === (this.rows[i].item?.salePrice ?? null) ? null : l.salePrice }))
    }).subscribe({
      next: (r) => this.finished(r),
      error: (e) => {
        this.saving.set(null);
        const message = e?.error?.message as string | undefined;
        if (e?.status === 409 && finish && !sameBillAgain && message?.startsWith('Bill '))
          return this.ask('receive.sameBillTitle', this.labels.get('receive.sameBillText', { message }), 'receive.sameBillYes', 'common.cancel', () => this.save(true, true));
        this.toast.add({ severity: 'error', summary: message || this.labels.get('receive.saveFailed'), sticky: true });
      }
    });
  }

  private finished(r: ReceiveResult): void {
    this.done = true;
    const key: LabelKey = r.status === 'DRAFT' ? 'receive.savedLater' : r.status === 'APPROVED' ? 'receive.done' : 'receive.doneAudit';
    this.say('success', key, { number: r.grnNumber });
    setTimeout(() => this.router.navigate(r.status === 'DRAFT' ? [LIST] : [LIST, r.uuid]), 1500);
  }

  // ── A receipt saved for later ──────────────────────────────────────────────

  private open(uuid: string): void {
    this.loading.set(true);
    this.api.saved(uuid).subscribe({
      next: (s) => {
        if (s.status !== 'DRAFT') return void this.router.navigate([LIST, uuid]);
        this.fill(s);
      },
      error: () => { this.loading.set(false); this.say('error', 'receive.loadFailed', { what: this.labels.get('receive.receipt') }); }
    });
  }

  private fill(s: SavedReceipt): void {
    this.uuid = s.uuid;
    this.number.set(s.grnNumber);
    this.supplier = { uuid: s.supplierId, name: s.supplierName };
    this.lastSupplier = s.supplierId;
    this.billNumber = s.billNumber ?? '';
    this.billTotal = s.billTotal ?? null;
    this.warehouseUuid = s.warehouseUuid ?? this.warehouseUuid;
    this.receivedAt = new Date(/Z|[+-]\d\d:\d\d$/.test(s.receivedAt) ? s.receivedAt : `${s.receivedAt}Z`);
    this.deliveryNoteNo = s.deliveryNoteNo ?? '';
    this.vehicleNo = s.vehicleNo ?? '';
    this.driverName = s.driverName ?? '';
    this.notes = s.notes ?? '';
    this.loadOrders(s.supplierId, () => {
      const order = this.orders()!.find((o) => o.uuid === s.poUuid);
      // Saved before the question was answered (or its order is closed by now): it is asked again.
      this.choice.set(order ? order.uuid : !this.orders()!.length ? NO_ORDER : null);
      const items = new Map(s.items.map((i) => [i.variantUuid, i]));
      this.rows = s.lines.map((l) => {
        const line = order?.lines.find((x) => x.poLineUuid === l.poLineUuid);
        const item = line?.item ?? (l.variantUuid ? items.get(l.variantUuid) : null) ?? null;
        const base = line ? rowOfOrder(line) : { ...rowOfOrder({ poLineUuid: '', description: item?.name ?? l.description, unit: l.unit, waiting: 0, price: 0, requiresInspection: false, item }), poLineUuid: null, waiting: null };
        return {
          ...base, batch: l.batchNumber ?? '', expiry: l.expiryDate ? expiryText(fromDateOnly(l.expiryDate)) : '', quantity: l.quantity || null, free: l.free || null,
          rejected: l.rejected || null, reason: l.rejectionReason ?? null, price: l.price || null, salePrice: l.salePrice ?? item?.salePrice ?? null
        };
      });
      this.loading.set(false);
    });
  }

  // ── Leaving, asking, telling ───────────────────────────────────────────────

  private get typed(): boolean { return !this.done && (!!this.billNumber || this.rows.length > 0); }

  leave(): void {
    if (!this.typed) return void this.router.navigate([LIST]);
    this.ask('common.leaveTitle', this.labels.get('common.leaveText'), 'common.leave', 'common.stay', () => { this.done = true; this.router.navigate([LIST]); });
  }

  @HostListener('window:beforeunload', ['$event'])
  closing(e: BeforeUnloadEvent): void { if (this.typed) e.preventDefault(); }

  toggleAudit(): void {
    const set = (on: boolean) => this.api.setAudit(on).subscribe({ next: (now) => this.auditOn.set(now), error: (e) => this.toast.add({ severity: 'error', summary: e?.error?.message || this.labels.get('audit.failed') }) });
    if (!this.auditOn()) set(true);
    else this.ask('audit.offTitle', this.labels.get('audit.offText'), 'audit.turnOff', 'common.cancel', () => set(false));
  }

  private ask(title: LabelKey, message: string, yes: LabelKey, no: LabelKey, accept: () => void, reject?: () => void): void {
    this.confirms.confirm({ header: this.labels.get(title), message, acceptLabel: this.labels.get(yes), rejectLabel: this.labels.get(no), rejectButtonStyleClass: 'p-button-text', accept, reject });
  }

  private say(severity: string, key: LabelKey, values?: LabelValues): void { this.toast.add({ severity, summary: this.labels.get(key, values), life: 7000 }); }
}
