import { Component, ElementRef, OnInit, ViewChild, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { DialogModule } from 'primeng/dialog';
import { Tender, addTender, round2 } from '../core/pos-calculator';
import { CartLine, CartSnapshot, itemLabel, newId } from '../core/pos-cart.service';
import { PosCredit } from '../core/pos-credit.service';
import { errorMessage } from '../core/pos-http.service';
import { PosOrders } from '../core/pos-orders.service';
import { discountCapBlock, expiryLabel, looseSlack, pluralUnit, receiptName } from '../core/pos-pharmacy';
import { PosPrinter } from '../core/pos-printer.service';
import { CatalogItem, DiscountType, HeldSale, LocalOrder, PaymentMethod, Shortage, SyncCustomer } from '../core/pos.models';
import { PosMedicineListComponent } from './pos-medicine-list.component';
import { PosMoneyPipe, PosQtyPipe, codeLabel, formatPosMoney } from './pos-money.pipe';
import { PosReceiptPaperComponent } from './pos-receipt-paper.component';
import { PosSellComponent } from './pos-sell.component';

/** Payment methods settled right on this screen; anything else, and split payments, use the payment page. */
const HERE: PaymentMethod[] = ['CASH', 'CARD', 'MOBILE', 'ON_ACCOUNT'];

interface ShortOf {
    item: CatalogItem;
    /** How many the shop had, and how many are still missing, in what is being sold (packs or loose units). */
    have: number;
    missing: number;
    loose: boolean;
}

/** "5%" is a percentage, "100" is money. Null when it is neither. */
export function parseDiscount(text: string): { type: DiscountType; value: number } | null {
    const t = text.replace(/\s/g, '');
    if (!t) return { type: 'NONE', value: 0 };
    const m = /^(\d+(?:\.\d*)?|\.\d+)(%?)$/.exec(t);
    if (!m) return null;
    const value = Number(m[1]);
    return value > 0 ? { type: m[2] ? 'PERCENT' : 'AMOUNT', value } : { type: 'NONE', value: 0 };
}

/**
 * The pharmacy's counter screen: medicine list on the left, the bill and its payment on the right, worked from the keyboard.
 * Every rule (stock, expiry, prices, discounts, credit, sync) is the selling screen's own; this only lays it out differently.
 */
@Component({
    selector: 'pos-counter',
    standalone: true,
    imports: [FormsModule, DatePipe, DialogModule, PosMoneyPipe, PosQtyPipe, PosMedicineListComponent, PosReceiptPaperComponent],
    styleUrls: ['./pos-counter.component.scss'],
    templateUrl: './pos-counter.component.html'
})
export class PosCounterComponent extends PosSellComponent implements OnInit {
    private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
    private readonly credit = inject(PosCredit);
    private readonly orders = inject(PosOrders);
    private readonly printer = inject(PosPrinter);

    @ViewChild(PosMedicineListComponent) list?: PosMedicineListComponent;

    /** The bill line worked on last: F7 acts on it. */
    readonly current = signal<string | null>(null);

    ngOnInit(): void {
        void this.shelf.refresh();
        void this.loadHeld();
        void this.loadShortages();
        this.focusOn('search');
    }

    // ── focus ───────────────────────────────────────────────────────────────

    private el(role: string): HTMLInputElement | null {
        return this.host.nativeElement.querySelector<HTMLInputElement>(`[data-role="${role}"]`);
    }

    /** After the view has caught up. */
    focusOn(role: string): void {
        setTimeout(() => {
            const el = this.el(role);
            el?.focus();
            el?.select?.();
            el?.scrollIntoView({ block: 'nearest' });
        });
    }

    /** A dialog opens with the cursor where the typing goes, not on its close button. */
    focusDialog(): void {
        setTimeout(() => {
            const el = this.host.nativeElement.querySelector<HTMLElement>('.p-dialog [data-first]') ?? document.querySelector<HTMLElement>('.p-dialog [data-first]');
            el?.focus();
        });
    }

    private focusQty(lineId: string): void {
        this.current.set(lineId);
        this.focusOn(`qty-${lineId}`);
    }

    /** Tab stays in the selling area: search, customer, quantities, discount, payment, and round again. */
    private step(back: boolean): void {
        const ring = [...this.host.nativeElement.querySelectorAll<HTMLElement>('[data-ring]')].filter(e => !e.hasAttribute('disabled'));
        if (!ring.length) return;
        const at = ring.indexOf(document.activeElement as HTMLElement);
        const next = at < 0 ? ring[0] : ring[(at + (back ? ring.length - 1 : 1)) % ring.length];
        next.focus();
        if (next instanceof HTMLInputElement) next.select();
        next.scrollIntoView({ block: 'nearest' });
    }

    // ── keyboard ────────────────────────────────────────────────────────────

    override onKeydown(e: KeyboardEvent): void {
        if (this.anyDialogOpen()) {
            if (/^F\d+$/.test(e.key) && e.key !== 'F5' && e.key !== 'F12') e.preventDefault();
            if (e.key === 'F9' && this.pinOpen()) void this.hold();
            return;
        }
        const target = e.target instanceof HTMLElement ? e.target : null;
        const role = target?.dataset?.['role'] ?? '';

        const code = this.wedge.handle(e.key, e.timeStamp || performance.now());
        if (code) {
            e.preventDefault();
            // The scanner typed into whatever had the cursor: put that box back as it was.
            const box = target as HTMLInputElement | null;
            if (box && box.tagName === 'INPUT') {
                if (role.startsWith('qty-')) box.value = String(this.cart.lines().find(l => `qty-${l.localLineId}` === role)?.quantity ?? '');
                else if (box.value.endsWith(code)) {
                    box.value = box.value.slice(0, -code.length);
                    box.dispatchEvent(new Event('input'));
                }
            }
            void this.handleCode(code);
            return;
        }
        if (e.ctrlKey && e.key.toLowerCase() === 'p') {
            e.preventDefault();
            this.printLast();
            return;
        }
        if (e.ctrlKey || e.altKey || e.metaKey) return;

        const keys: Record<string, () => void> = {
            F2: () => this.focusOn('search'),
            F3: () => { if (this.canReturn()) this.startReturn(); },
            F4: () => this.focusOn('customer'),
            F6: () => this.focusOn('discount'),
            F7: () => this.toggleUnit(this.cart.lines().find(l => l.localLineId === this.current()) ?? this.cart.lines().at(-1)),
            F8: () => this.focusOn('pay'),
            F9: () => void this.hold()
        };
        if (keys[e.key]) {
            e.preventDefault();
            keys[e.key]();
            return;
        }
        if (e.key === 'Tab') {
            e.preventDefault();
            // A quantity the shop does not have opens the other brands; the cursor goes there.
            if (role.startsWith('qty-') && this.commit(role.slice(4), target as HTMLInputElement, true)) return;
            this.step(e.shiftKey);
            return;
        }
        const arrow = e.key === 'ArrowDown' ? 1 : e.key === 'ArrowUp' ? -1 : 0;
        const does = (what: () => void) => { e.preventDefault(); what(); };

        if (role === 'search') {
            if (arrow) does(() => this.list?.mark(arrow));
            else if (e.key === 'Enter') does(() => this.list?.choose(e.shiftKey));
            else if (e.key === 'Escape') does(() => this.list?.type(''));
        } else if (role.startsWith('qty-')) {
            const id = role.slice(4);
            if (e.key === 'Enter') does(() => { if (!this.commit(id, target as HTMLInputElement, true)) this.focusOn('search'); });
            else if (e.key === 'Delete') does(() => { this.cart.remove(id); this.focusOn('search'); });
            else if (arrow) e.preventDefault(); // a number box would count up and down
        } else if (role === 'customer') {
            const n = this.customerResults().length;
            if (arrow && n) does(() => { this.customerList.set(true); this.customerMark.set((this.customerMark() + arrow + n) % n); });
            else if (e.key === 'Enter') does(() => this.enterCustomer());
            else if (e.key === 'Escape') does(() => this.pickCustomer(null));
        } else if (role === 'new-customer') {
            if (e.key === 'Enter') does(() => void this.addCustomer());
            else if (e.key === 'Escape') does(() => this.pickCustomer(null));
        } else if (role.startsWith('alt-') || role === 'skip') {
            if (arrow) does(() => {
                const all = [...this.host.nativeElement.querySelectorAll<HTMLElement>('[data-short]')];
                all[(all.indexOf(target!) + arrow + all.length) % all.length]?.focus();
            });
            else if (e.key === 'Escape') does(() => void this.skipShort());
        } else if (role === 'discount') {
            if (e.key === 'Enter') does(() => { if (!this.discountError()) this.cart.needsDiscountApproval() ? this.askPin() : this.focusOn('pay'); });
        } else if (role === 'pay') {
            if (arrow) does(() => this.nextMethod(arrow));
            else if (e.key === 'Enter') does(() => void this.finish());
        }
    }

    protected override anyDialogOpen(): boolean {
        return super.anyDialogOpen() || this.pinOpen() || this.heldOpen() || this.shortagesOpen();
    }

    // ── adding, quantities, units ───────────────────────────────────────────

    /** Units of a line (packs, or loose units) the shop can still give, or null when nothing limits it. */
    private room(variantUuid: string, unitsPerPack: number | null | undefined, exceptLineId?: string): number | null {
        const have = this.shelf.have(variantUuid);
        if (have === null) return null;
        const free = have - this.cart.quantityOf(variantUuid, exceptLineId);
        return Math.max(0, unitsPerPack ? Math.floor((free + looseSlack({ unitsPerPack })) * unitsPerPack + 1e-6) : Math.floor(free + 1e-6));
    }

    protected override addToCart(item: CatalogItem, quantity: number, barcode?: string | null, loose = false): void {
        this.done.set(null);
        this.list?.type('');
        const upp = loose ? item.looseUnitsPerPack : null;
        const room = item.isWeighable ? null : this.room(item.variantUuid, upp);
        if (room !== null && room < quantity) {
            const onBill = this.cart.lines().find(l => l.variantUuid === item.variantUuid && (l.unitsPerPack ?? null) === (upp ?? null));
            void this.openShort({ item, have: onBill?.quantity ?? 0, missing: quantity - room, loose: !!upp });
            return;
        }
        const added = this.cart.add(item, quantity, barcode, loose);
        if (!added) {
            this.toast('error', 'Cannot sell', this.cart.refusal()!);
            this.focusOn('search');
            return;
        }
        this.focusQty(added.localLineId);
    }

    /**
     * Takes the typed quantity. More than the shop has keeps what there is and offers other brands for the rest; true then.
     */
    commit(lineId: string, box: HTMLInputElement, move: boolean): boolean {
        const line = this.cart.lines().find(l => l.localLineId === lineId);
        if (!line) return false;
        const typed = line.isWeighable ? Number(box.value) : Math.round(Number(box.value));
        if (!box.value.trim() || !Number.isFinite(typed) || typed <= 0) {
            box.value = String(line.quantity);
            return false;
        }
        if (typed === line.quantity) return false;
        const room = line.isWeighable ? null : this.room(line.variantUuid, line.unitsPerPack, line.localLineId);
        if (room !== null && typed > room) {
            const give = Math.max(room, Math.min(line.quantity, typed));
            this.cart.setQuantity(lineId, give);
            box.value = String(give);
            void this.db.catalog.get(line.variantUuid).then(item => {
                if (item) void this.openShort({ item, have: give, missing: typed - give, loose: !!line.unitsPerPack }, move);
            });
            return true;
        }
        this.cart.setQuantity(lineId, typed);
        const why = this.cart.refusal();
        if (why) {
            this.toast('error', 'Cannot sell', why);
            box.value = String(line.quantity);
            this.cart.refusal.set(null);
        }
        return false;
    }

    /** Packs to loose units and back, for a medicine sold both ways. */
    async toggleUnit(line: CartLine | undefined): Promise<void> {
        if (!line) return;
        const item = await this.db.catalog.get(line.variantUuid);
        if (!item?.looseUnitsPerPack || item.loosePrice == null) return;
        const before = this.cart.lines();
        const at = before.findIndex(l => l.localLineId === line.localLineId);
        this.cart.remove(line.localLineId);
        const added = this.cart.add(item, line.quantity, line.barcode, !line.unitsPerPack);
        if (!added) {
            this.cart.lines.set(before);
            this.toast('error', 'Cannot sell', this.cart.refusal()!);
            return;
        }
        // Keep its place on the bill.
        this.cart.lines.update(ls => {
            const rest = ls.filter(l => l.localLineId !== added.localLineId);
            return before.some(l => l.localLineId === added.localLineId) ? ls : [...rest.slice(0, at), added, ...rest.slice(at)];
        });
        this.focusQty(added.localLineId);
    }

    readonly shortName = (l: { name: string }) => receiptName(l.name);

    /** The small line under a medicine on the bill: price each and expiry (orange when near). */
    lineNote(l: CartLine): { price: string; text: string; warn: boolean } {
        const price = `${formatPosMoney(l.unitPrice)} each`;
        const wanted = this.noted().get(l.variantUuid);
        if (wanted) return { price, text: `${wanted} more noted for order`, warn: false };
        const near = this.shelf.of(l.variantUuid)?.nearExpiry;
        const next = near ?? this.shelf.nextExpiry(l.variantUuid);
        return { price, text: next ? `${near ? 'Ends' : 'Exp'} ${expiryLabel(next).replace(/^\d+ /, '')}` : '', warn: !!near };
    }

    unitName(l: CartLine): string {
        const u = l.unitsPerPack ? l.unitLabel || 'unit' : 'pack';
        return u.charAt(0).toUpperCase() + u.slice(1);
    }

    // ── not enough on the shelf ─────────────────────────────────────────────

    readonly short = signal<ShortOf | null>(null);
    readonly brands = signal<{ item: CatalogItem; price: number; stock: number; take: number }[]>([]);
    /** What was noted for the next order during this sale, by medicine. */
    readonly noted = signal<ReadonlyMap<string, number>>(new Map());

    unitOf(s: ShortOf, n: number): string {
        return pluralUnit(s.loose ? s.item.looseUnitLabel || 'unit' : 'pack', n);
    }

    private async openShort(s: ShortOf, move = true): Promise<void> {
        const same = s.item.matchKey ? await this.db.catalog.where('matchKey').equals(s.item.matchKey).toArray() : [];
        const unit = (s.item.looseUnitLabel || 'unit').toLowerCase();
        this.brands.set(
            same
                .filter(i => i.isActive && i.variantUuid !== s.item.variantUuid)
                // Tablets are only made up with tablets of another brand, never with packs.
                .filter(i => !s.loose || (!!i.looseUnitsPerPack && i.loosePrice != null && (i.looseUnitLabel || 'unit').toLowerCase() === unit))
                .map(item => {
                    const room = this.room(item.variantUuid, s.loose ? item.looseUnitsPerPack : null) ?? 0;
                    return { item, price: s.loose ? item.loosePrice! : item.price, stock: room, take: Math.min(room, s.missing) };
                })
                .filter(b => b.take > 0 && b.price > 0)
                .sort((a, b) => b.take - a.take || a.price - b.price)
                .slice(0, 2)
        );
        this.short.set(s);
        // The panel takes room from the bill: keep the medicine it speaks of in sight.
        setTimeout(() => this.host.nativeElement.querySelector('.line.marked')?.scrollIntoView({ block: 'nearest' }));
        if (move) this.focusOn(this.brands().length ? 'alt-0' : 'skip');
    }

    takeBrand(b: { item: CatalogItem; take: number }): void {
        const s = this.short();
        if (!s) return;
        const added = this.cart.add(b.item, b.take, null, s.loose);
        if (!added) {
            this.toast('error', 'Cannot sell', this.cart.refusal()!);
            return;
        }
        const missing = s.missing - b.take;
        if (missing > 0) {
            void this.openShort({ ...s, missing });
            return;
        }
        this.short.set(null);
        // Nothing was on the bill yet: the quantity still has to be typed.
        if (s.have > 0) {
            this.current.set(added.localLineId);
            this.focusOn('search');
        } else this.focusQty(added.localLineId);
    }

    /** Sells without the missing ones and notes them for the next purchase order. */
    async skipShort(): Promise<void> {
        const s = this.short();
        if (!s) return;
        this.short.set(null);
        this.noted.update(m => new Map(m).set(s.item.variantUuid, s.missing));
        await this.db.shortages.put({
            id: newId(), at: new Date().toISOString(), variantUuid: s.item.variantUuid, name: itemLabel(s.item), sku: s.item.sku,
            quantity: s.missing, unit: s.loose ? s.item.looseUnitLabel || 'unit' : 'pack', cashierName: this.auth.cashier()?.name ?? ''
        });
        await this.loadShortages();
        this.focusOn('search');
    }

    readonly shortagesOpen = signal(false);
    readonly shortages = signal<Shortage[]>([]);
    /** One row per medicine and unit, most wanted first. */
    readonly toOrder = computed(() => {
        const rows = new Map<string, { key: string; name: string; sku: string; unit: string; quantity: number; times: number; last: string; ids: string[] }>();
        for (const s of this.shortages()) {
            const key = `${s.variantUuid}|${s.unit}`;
            const r = rows.get(key) ?? { key, name: receiptName(s.name), sku: s.sku, unit: s.unit, quantity: 0, times: 0, last: s.at, ids: [] };
            r.quantity += s.quantity;
            r.times++;
            r.ids.push(s.id);
            if (s.at > r.last) r.last = s.at;
            rows.set(key, r);
        }
        return [...rows.values()].sort((a, b) => b.times - a.times || b.quantity - a.quantity);
    });
    readonly plural = pluralUnit;

    private async loadShortages(): Promise<void> {
        this.shortages.set(await this.db.shortages.toArray());
    }

    async clearShortage(ids: string[]): Promise<void> {
        await this.db.shortages.bulkDelete(ids);
        await this.loadShortages();
    }

    // ── customer ────────────────────────────────────────────────────────────

    readonly customerList = signal(false);
    readonly customerMark = signal(0);
    readonly customerText = signal<string | null>(null);

    typeCustomer(text: string): void {
        if (this.cart.customer()) this.cart.setCustomer(null);
        this.customerText.set(text);
        this.customerQuery = text;
        this.customerMark.set(0);
        this.phoneNotFound.set(false);
        this.customerList.set(!!text.trim());
        if (text.trim()) void this.searchCustomers();
    }

    private enterCustomer(): void {
        const hit = this.customerResults()[this.customerMark()];
        if (this.customerList() && hit && this.customerText()?.trim()) this.pickCustomer(hit);
        else if (this.customerList() && this.phoneNotFound() && this.conn.online()) this.focusOn('new-customer');
        else if (!this.customerText()?.trim()) this.focusOn('search');
    }

    override pickCustomer(c: SyncCustomer | null): void {
        super.pickCustomer(c);
        this.customerText.set(null);
        this.customerList.set(false);
        this.phoneNotFound.set(false);
        this.payError.set(null);
        // A credit sale waits for its customer in the payment box; otherwise carry on selling.
        this.focusOn(c && this.method() === 'ON_ACCOUNT' ? 'pay' : 'search');
    }

    /** Leaving the box without choosing anyone: back to what is on the bill. */
    leaveCustomer(e: FocusEvent): void {
        const to = e.relatedTarget as HTMLElement | null;
        if (to?.closest('.cust')) return;
        this.customerText.set(null);
        this.customerList.set(false);
    }

    // ── discount ────────────────────────────────────────────────────────────

    /** What is being typed, or null when the box shows the discount on the bill. */
    readonly discountText = signal<string | null>(null);
    readonly discountShown = computed(() => {
        const typed = this.discountText();
        if (typed !== null) return typed;
        const v = this.cart.orderDiscountValue();
        return this.cart.orderDiscountType() === 'PERCENT' ? `${v}%` : this.cart.orderDiscountType() === 'AMOUNT' ? String(v) : '';
    });
    readonly discountNote = computed(() => {
        const t = this.cart.totals();
        if (!(t.discountAmount > 0)) return '';
        return this.cart.orderDiscountType() === 'PERCENT' ? `${formatPosMoney(t.discountAmount)} off` : `= ${round2((t.discountAmount / t.subtotal) * 100)}%`;
    });
    readonly discountState = computed(() => {
        if (this.cart.needsDiscountApproval()) return 'Needs a PIN';
        if (!(this.cart.discountGiven() > 0)) return '';
        const by = this.cart.discountApprover();
        return by ? `Approved by ${by.name}` : this.cart.customerRate() ? 'Customer’s rate' : '';
    });

    typeDiscount(text: string): void {
        this.discountText.set(text);
        this.discountError.set(null);
        const d = parseDiscount(text);
        const subtotal = this.cart.totals().subtotal;
        let why: string | null = null;
        if (!d) why = 'Type 5% or an amount such as 100.';
        else if (d.type === 'PERCENT' && !Number.isInteger(d.value)) why = 'A percentage must be a whole number.';
        else why = discountCapBlock(d.type === 'PERCENT' ? (subtotal * d.value) / 100 : d.value, subtotal);
        this.discountError.set(why);
        if (d && !why) this.cart.setOrderDiscount(d.type, d.value);
        else this.cart.setOrderDiscount('NONE', 0);
        if (!this.cart.hasDiscount()) this.cart.discountApprover.set(null);
    }

    leaveDiscount(): void {
        this.discountText.set(null);
        this.discountError.set(null);
    }

    readonly pinOpen = signal(false);
    readonly pinError = signal<string | null>(null);
    pin = '';

    askPin(): void {
        this.pin = '';
        this.pinError.set(null);
        this.pinOpen.set(true);
    }

    async approve(): Promise<void> {
        const why = await this.approveDiscount(this.pin);
        this.pin = '';
        this.pinError.set(why);
        if (why) return;
        this.pinOpen.set(false);
        this.focusOn('pay');
    }

    /** Without a PIN the bill gets the most this cashier may give. */
    refusePin(): void {
        if (!this.pinOpen()) return;
        this.pinOpen.set(false);
        const limit = Math.floor(this.cart.discountLimit());
        const onLines = this.cart.lines().some(l => l.discountValue > 0);
        this.cart.setOrderDiscount(limit > 0 && !onLines ? 'PERCENT' : 'NONE', limit);
        this.focusOn('discount');
    }

    // ── bills on hold ───────────────────────────────────────────────────────

    readonly heldOpen = signal(false);
    readonly held = signal<HeldSale[]>([]);

    private async loadHeld(): Promise<void> {
        this.held.set(await this.db.heldSales.orderBy('at').toArray());
    }

    /** F9: puts the bill aside; on an empty bill, shows those put aside. */
    async hold(): Promise<void> {
        this.pinOpen.set(false);
        if (this.cart.isEmpty()) {
            if (this.held().length) this.heldOpen.set(true);
            return;
        }
        await this.putAside();
        this.reset();
        this.done.set({ text: 'The bill is on hold. Press F9 on an empty bill to bring it back.', change: null });
        this.focusOn('search');
    }

    private async putAside(): Promise<void> {
        await this.db.heldSales.put({
            id: newId(), at: new Date().toISOString(), cashierName: this.auth.cashier()?.name ?? '',
            customerName: this.cart.customer()?.name ?? 'Walk-in', lineCount: this.cart.lines().length,
            total: this.cart.totals().grandTotal, cart: this.cart.snapshot()
        });
        this.cart.clear();
        await this.loadHeld();
    }

    async bringBack(h: HeldSale): Promise<void> {
        this.heldOpen.set(false);
        if (!this.cart.isEmpty()) await this.putAside();
        this.reset();
        this.cart.load(h.cart as CartSnapshot);
        await this.db.heldSales.delete(h.id);
        await this.loadHeld();
        this.focusOn('search');
    }

    async dropHeld(h: HeldSale): Promise<void> {
        await this.db.heldSales.delete(h.id);
        await this.loadHeld();
        if (!this.held().length) this.closeDialogs();
    }

    closeDialogs(): void {
        this.heldOpen.set(false);
        this.shortagesOpen.set(false);
        this.focusOn('search');
    }

    // ── payment ─────────────────────────────────────────────────────────────

    readonly methodsHere = computed(() => HERE.filter(m => this.state.paymentMethods().includes(m)));
    readonly method = signal<PaymentMethod>('CASH');
    readonly payText = signal('');
    readonly payError = signal<string | null>(null);
    readonly busy = signal(false);
    readonly total = computed(() => this.cart.totals().grandTotal);
    readonly received = computed(() => (this.payText().trim() ? Number(this.payText()) || 0 : this.total()));
    readonly change = computed(() => round2(this.received() - this.total()));
    readonly methodName = (m: PaymentMethod) => (m === 'ON_ACCOUNT' ? 'Credit' : codeLabel(m));
    readonly payLabel = computed(
        () => ({ CASH: 'Received', CARD: 'Approval code', MOBILE: 'Transaction ID', ON_ACCOUNT: 'Reference' } as Record<string, string>)[this.method()] ?? 'Reference'
    );
    /** The sale just made, kept so its receipt can be printed from here. */
    readonly last = signal<LocalOrder | null>(null);
    readonly done = signal<{ text: string; change: number | null } | null>(null);

    /** The sale is one the server or the till would refuse as it stands: say so on the button. */
    readonly payButton = computed(() => {
        if (this.cart.isEmpty()) return 'No medicines';
        if (this.method() === 'ON_ACCOUNT' && !this.cart.customer()) return 'Choose a customer';
        return this.cart.needsDiscountApproval() ? 'Get approval' : 'Complete sale';
    });

    private readonly keepMethod = effect(() => {
        const list = this.methodsHere();
        if (list.length && !list.includes(this.method())) this.method.set(list[0]);
    });

    setMethod(m: PaymentMethod): void {
        this.method.set(m);
        this.payText.set('');
        this.payError.set(null);
        this.focusOn(m === 'ON_ACCOUNT' && !this.cart.customer() ? 'customer' : 'pay');
    }

    private nextMethod(step: number): void {
        const list = this.methodsHere();
        const m = list[(list.indexOf(this.method()) + step + list.length) % list.length];
        // Stay in the box, so the arrows can pass over Credit.
        this.method.set(m);
        this.payText.set('');
        this.payError.set(null);
        this.focusOn('pay');
    }

    typePay(text: string, box: HTMLInputElement): void {
        const clean = this.method() === 'CASH' ? text.replace(/[^0-9.]/g, '') : text;
        if (clean !== text) box.value = clean;
        this.payText.set(clean);
        this.payError.set(null);
    }

    async finish(): Promise<void> {
        if (this.busy()) return;
        if (this.cart.isEmpty()) return this.focusOn('search');
        if (this.short()) return this.focusOn(this.brands().length ? 'alt-0' : 'skip');
        if (this.cart.needsDiscountApproval()) return this.askPin();
        const m = this.method();
        const total = this.total();
        const text = this.payText().trim();
        const stop = (why: string, role = 'pay') => { this.payError.set(why); this.focusOn(role); };
        if (!(total > 0)) return stop('The total is zero. Check the prices on the bill.', 'search');
        if (m === 'ON_ACCOUNT' && !this.cart.customer()) return stop('Choose the customer who will pay later.', 'customer');
        if (m === 'CARD' && !text) return stop('Type the approval code from the card machine’s slip.');
        if (m === 'CASH' && this.change() < 0) return stop(`${formatPosMoney(-this.change())} is still to pay.`);

        this.busy.set(true);
        this.payError.set(null);
        try {
            let offlineCredit = false;
            if (m === 'ON_ACCOUNT') {
                const credit = await this.credit.check(this.cart.customer(), total);
                if (!credit.ok) return stop(credit.message ?? 'Credit is not possible.');
                if (credit.requiresId && !text) return stop('This customer must show an ID for credit. Type its number.');
                offlineCredit = !!credit.offline;
            }
            const paid = addTender(total, [], m, m === 'CASH' ? this.received() : total, newId(), m === 'CASH' ? null : text || null);
            if ('error' in paid) return stop(paid.error);
            const tenders: Tender[] = paid.tenders;
            const who = this.cart.customer()?.name;
            const order = await this.orders.completeSale({ tenders, offlineCredit });
            this.reset();
            this.last.set(order);
            this.done.set(m === 'ON_ACCOUNT' ? { text: `Sale saved on ${who}’s account.`, change: null } : { text: 'Sale saved.', change: m === 'CASH' ? tenders[0].changeGiven : null });
            if (this.printer.auto()) setTimeout(() => this.printer.print(), 300);
            this.focusOn('search');
        } catch (e) {
            stop(errorMessage(e, 'The sale could not be completed.'));
        } finally {
            this.busy.set(false);
        }
    }

    printLast(): void {
        if (this.last()) this.printer.print();
    }

    /** Clears what belongs to one bill, for the next. */
    private reset(): void {
        this.short.set(null);
        this.noted.set(new Map());
        this.payText.set('');
        this.payError.set(null);
        this.discountText.set(null);
        this.discountError.set(null);
        this.customerText.set(null);
        this.method.set(this.methodsHere()[0] ?? 'CASH');
        this.current.set(null);
        this.done.set(null);
    }

    override clearCart(): void {
        super.clearCart();
        if (this.cart.isEmpty()) {
            this.reset();
            this.focusOn('search');
        }
    }

    readonly totalNote = computed(() => {
        const n = this.cart.lines().length;
        const t = this.cart.totals();
        const parts = [`${n} ${n === 1 ? 'medicine' : 'medicines'}`];
        if (t.discountAmount > 0) parts.push(`${formatPosMoney(t.subtotal)} before discount`);
        if (t.taxTotal > 0) parts.push(`tax ${formatPosMoney(t.taxTotal)}${this.state.taxInclusive() ? ' included' : ''}`);
        return parts.join(', ');
    });
}
