import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { calculateOrder, round2 } from './pos-calculator';
import { PosAuth } from './pos-auth.service';
import { PosShelf } from './pos-shelf.service';
import { CatalogItem, DiscountType, POS_PERM, SyncCustomer } from './pos.models';
import { noPriceBlock, packsOf } from './pos-pharmacy';
import { mrpRefusal } from './pos-mrp';
import { PosState } from './pos-state.service';

export interface CartLine {
    localLineId: string;
    variantUuid: string;
    name: string;
    sku: string;
    barcode?: string | null;
    uomCode?: string | null;
    unitPrice: number;
    quantity: number;
    discountType: DiscountType;
    discountValue: number;
    note?: string | null;
    isWeighable: boolean;
    /** Loose sale: quantity counts units, this many to a pack (price is per unit). Absent = whole packs. */
    unitsPerPack?: number | null;
    unitLabel?: string | null;
    /** Pharmacy: strength and form ("500 mg · Tablet"), printed after the name on the receipt. */
    detail?: string | null;
}

const CART_KEY = 'sms-pos.cart';

/** A basket as kept across a reload, or put aside for later. */
export interface CartSnapshot {
    userId: number | null;
    lines: CartLine[];
    orderDiscountType: DiscountType;
    orderDiscountValue: number;
    customer: SyncCustomer | null;
    note: string;
    discountApprover?: DiscountApprover | null;
    customerRate?: boolean;
}

/** Who okayed this basket's discount, and how much of the bill (percent) they okayed. */
export interface DiscountApprover {
    userId: number;
    name: string;
    pct?: number;
}

export function newId(): string {
    return typeof crypto !== 'undefined' && 'randomUUID' in crypto
        ? crypto.randomUUID()
        : `${Date.now().toString(16)}-${Math.random().toString(16).slice(2)}-${Math.random().toString(16).slice(2)}`;
}

/** Display name of a catalog item on the till (posName wins). */
export function itemLabel(i: Pick<CatalogItem, 'posName' | 'name' | 'variantName'>): string {
    if (i.posName) return i.posName;
    return i.variantName ? `${i.name} · ${i.variantName}` : i.name;
}

/**
 * A38 §17.2 — the cart of the selling screen. Totals always come from the §1 calculator with the store's tax rate and
 * inclusive/exclusive mode. A cashier switch clears it (POS-CSH-05).
 */
@Injectable({ providedIn: 'root' })
export class PosCart {
    private readonly state = inject(PosState);
    private readonly shelf = inject(PosShelf);

    /** Why the last add or quantity change was refused (expired stock). */
    readonly refusal = signal<string | null>(null);

    readonly lines = signal<CartLine[]>([]);
    readonly orderDiscountType = signal<DiscountType>('NONE');
    readonly orderDiscountValue = signal(0);
    /** null ⇒ walk-in. */
    readonly customer = signal<SyncCustomer | null>(null);
    readonly note = signal('');
    /** The supervisor who okayed this basket's discounts when the cashier has no discount right (POS_ORDER_DISCOUNT). */
    readonly discountApprover = signal<DiscountApprover | null>(null);
    /** True while the order discount is the one saved for the customer (it leaves with them). */
    readonly customerRate = signal(false);

    readonly itemCount = computed(() => this.lines().reduce((s, l) => s + (l.isWeighable ? 1 : l.quantity), 0));
    readonly isEmpty = computed(() => this.lines().length === 0);
    readonly hasDiscount = computed(() => this.lines().some(l => l.discountType !== 'NONE' && l.discountValue > 0) || (this.orderDiscountType() !== 'NONE' && this.orderDiscountValue() > 0));

    readonly totals = computed(() =>
        calculateOrder({
            lines: this.lines(),
            orderDiscountType: this.orderDiscountType(),
            orderDiscountValue: this.orderDiscountValue(),
            taxPercent: this.state.taxPercent(),
            taxInclusive: this.state.taxInclusive()
        })
    );

    /** What is taken off the bill, line and order discounts together, before tax. */
    readonly discountGiven = computed(() => round2(this.totals().lines.reduce((s, l) => s + l.discountAmount, 0)));
    /** The same as a share of the undiscounted bill, in percent. */
    readonly discountPct = computed(() => {
        const gross = this.totals().lines.reduce((s, l) => s + l.gross, 0);
        return gross > 0 ? (this.discountGiven() / gross) * 100 : 0;
    });
    /** What this cashier may take off alone: the store's limit, or the rate the owner saved for the customer (percent). */
    readonly discountLimit = computed(() => Math.max(this.state.store()?.cashierDiscountLimitPct ?? 0, this.customer()?.defaultDiscountPct ?? 0));
    /** The discount is more than the cashier may give and nobody okayed that much. The server applies the same rule. */
    readonly needsDiscountApproval = computed(() => {
        const given = this.discountGiven();
        if (!(given > 0) || this.auth.has(POS_PERM.ORDER_DISCOUNT)) return false;
        const approver = this.discountApprover();
        const allowed = approver ? Math.max(this.discountLimit(), approver.pct ?? 100) : this.discountLimit();
        const gross = this.totals().lines.reduce((s, l) => s + l.gross, 0);
        return given > (gross * allowed) / 100 + (allowed > 0 ? 0.01 : 0);
    });

    private readonly auth = inject(PosAuth);

    constructor() {
        const auth = this.auth;
        auth.cashierChanged$.subscribe(() => this.clear());
        // A page reload (or a browser crash) must not lose the basket: it is kept for the cashier who is still signed in on
        // this tab. A different cashier PIN clears it (cashierChanged$ above); closing the tab drops it with the session.
        this.restore(auth.cashier()?.userId);
        effect(() => {
            const snapshot = this.snapshot();
            try {
                if (snapshot.lines.length) sessionStorage.setItem(CART_KEY, JSON.stringify(snapshot));
                else sessionStorage.removeItem(CART_KEY);
            } catch {
                /* storage full or blocked: the cart simply is not kept */
            }
        });
    }

    snapshot(): CartSnapshot {
        return {
            userId: this.auth.cashier()?.userId ?? null,
            lines: this.lines(),
            orderDiscountType: this.orderDiscountType(),
            orderDiscountValue: this.orderDiscountValue(),
            customer: this.customer(),
            note: this.note(),
            discountApprover: this.discountApprover(),
            customerRate: this.customerRate()
        };
    }

    /** Puts a kept basket on the till, replacing what is there. */
    load(s: CartSnapshot): void {
        this.refusal.set(null);
        this.lines.set(s.lines);
        this.orderDiscountType.set(s.orderDiscountType ?? 'NONE');
        this.orderDiscountValue.set(s.orderDiscountValue ?? 0);
        this.customer.set(s.customer ?? null);
        this.note.set(s.note ?? '');
        this.discountApprover.set(s.discountApprover ?? null);
        this.customerRate.set(!!s.customerRate);
    }

    /** Puts a customer on the sale (null = walk-in) with the discount saved for them, unless the cashier typed one. */
    setCustomer(c: SyncCustomer | null): void {
        this.customer.set(c);
        if (this.customerRate()) this.setOrderDiscount('NONE', 0);
        const rate = c?.defaultDiscountPct ?? 0;
        if (rate > 0 && this.orderDiscountType() === 'NONE') {
            this.setOrderDiscount('PERCENT', rate);
            this.customerRate.set(true);
        }
    }

    private restore(userId: number | undefined): void {
        try {
            const raw = sessionStorage.getItem(CART_KEY);
            if (!raw || userId === undefined) return;
            const s = JSON.parse(raw) as CartSnapshot;
            if (s.userId !== userId || !Array.isArray(s.lines) || !s.lines.length) return;
            this.load(s);
        } catch {
            sessionStorage.removeItem(CART_KEY);
        }
    }

    /** Stock an item takes in the cart, across its lines, in packs (loose units count as a fraction of a pack). */
    quantityOf(variantUuid: string, exceptLineId?: string): number {
        const total = this.lines().filter(l => l.variantUuid === variantUuid && l.localLineId !== exceptLineId).reduce((s, l) => s + packsOf(l.quantity, l.unitsPerPack), 0);
        return Math.round(total * 10000) / 10000;
    }

    /**
     * Adds an item; a plain (non-weighable, undiscounted) line of the same variant is incremented instead.
     * Null when it may not be sold (see {@link refusal}).
     */
    add(item: CatalogItem, quantity = 1, barcode?: string | null, loose = false): CartLine | null {
        const upp = loose && item.looseUnitsPerPack && item.looseUnitsPerPack > 1 && item.loosePrice != null ? item.looseUnitsPerPack : null;
        const unitLabel = upp ? item.looseUnitLabel || 'unit' : null;
        const price = upp ? item.loosePrice! : item.price;
        const qty = upp ? Math.max(1, Math.round(quantity)) : item.isWeighable ? round3(quantity) : Math.max(1, Math.round(quantity));
        const unpriced = noPriceBlock(item, price, itemLabel(item));
        if (unpriced) {
            this.refusal.set(unpriced);
            return null;
        }
        const overMrp = mrpRefusal(item, itemLabel(item), price, upp, this.state.taxPercent(), this.state.taxInclusive());
        if (overMrp) {
            this.refusal.set(overMrp);
            return null;
        }
        if (!this.allowed(item.variantUuid, Math.round((this.quantityOf(item.variantUuid) + packsOf(qty, upp)) * 10000) / 10000, itemLabel(item), upp, unitLabel)) return null;
        if (!item.isWeighable) {
            const existing = this.lines().find(l => l.variantUuid === item.variantUuid && !l.isWeighable && (l.unitsPerPack ?? null) === upp && l.discountType === 'NONE' && l.unitPrice === price);
            if (existing) {
                this.setQuantity(existing.localLineId, existing.quantity + qty);
                return this.lines().find(l => l.localLineId === existing.localLineId)!;
            }
        }
        const line: CartLine = {
            localLineId: newId(),
            variantUuid: item.variantUuid,
            name: itemLabel(item),
            sku: item.sku,
            barcode: barcode ?? item.barcode ?? null,
            uomCode: item.uomCode ?? null,
            unitPrice: price,
            quantity: qty,
            unitsPerPack: upp,
            unitLabel,
            discountType: 'NONE',
            discountValue: 0,
            note: null,
            isWeighable: item.isWeighable,
            detail: [item.strength, item.dosageForm].filter(Boolean).join(' · ') || null
        };
        this.lines.update(ls => [...ls, line]);
        return line;
    }

    setQuantity(localLineId: string, quantity: number): void {
        if (!(quantity > 0)) {
            this.remove(localLineId);
            return;
        }
        const line = this.lines().find(l => l.localLineId === localLineId);
        // Taking some off is always fine; only asking for more is checked.
        if (line && quantity > line.quantity && !this.allowed(line.variantUuid, Math.round((this.quantityOf(line.variantUuid, localLineId) + packsOf(quantity, line.unitsPerPack)) * 10000) / 10000, line.name, line.unitsPerPack, line.unitLabel)) return;
        this.lines.update(ls => ls.map(l => (l.localLineId === localLineId ? { ...l, quantity: l.isWeighable ? round3(quantity) : Math.round(quantity) } : l)));
    }

    increment(localLineId: string, by = 1): void {
        const l = this.lines().find(x => x.localLineId === localLineId);
        if (l) this.setQuantity(localLineId, l.quantity + by);
    }

    private allowed(variantUuid: string, quantity: number, name: string, unitsPerPack?: number | null, unit?: string | null): boolean {
        const why = this.shelf.block(variantUuid, quantity, name, unitsPerPack ? { unitsPerPack, unit: unit || 'unit' } : null);
        this.refusal.set(why);
        return why === null;
    }

    remove(localLineId: string): void {
        this.lines.update(ls => ls.filter(l => l.localLineId !== localLineId));
    }

    setLineDiscount(localLineId: string, type: DiscountType, value: number): void {
        const v = type === 'NONE' ? 0 : clampDiscount(type, value);
        this.lines.update(ls => ls.map(l => (l.localLineId === localLineId ? { ...l, discountType: v > 0 ? type : 'NONE', discountValue: v } : l)));
    }

    setLineNote(localLineId: string, note: string | null): void {
        this.lines.update(ls => ls.map(l => (l.localLineId === localLineId ? { ...l, note: note?.trim() || null } : l)));
    }

    setOrderDiscount(type: DiscountType, value: number): void {
        const v = type === 'NONE' ? 0 : clampDiscount(type, value);
        this.orderDiscountType.set(v > 0 ? type : 'NONE');
        this.orderDiscountValue.set(v);
        this.customerRate.set(false);
    }

    /** Drops every discount (used when the cashier lacks POS_ORDER_DISCOUNT after a switch-in of a restored cart). */
    clearDiscounts(): void {
        this.lines.update(ls => ls.map(l => ({ ...l, discountType: 'NONE' as DiscountType, discountValue: 0 })));
        this.setOrderDiscount('NONE', 0);
    }

    clear(): void {
        this.lines.set([]);
        this.orderDiscountType.set('NONE');
        this.orderDiscountValue.set(0);
        this.customer.set(null);
        this.note.set('');
        this.discountApprover.set(null);
        this.customerRate.set(false);
    }
}

function round3(v: number): number {
    return Math.round(v * 1000) / 1000;
}

function clampDiscount(type: DiscountType, value: number): number {
    if (!(value > 0)) return 0;
    return type === 'PERCENT' ? Math.min(100, value) : value;
}
