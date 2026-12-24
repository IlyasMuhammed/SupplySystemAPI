import { Component, ElementRef, HostListener, OnDestroy, ViewChild, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { MessageService } from 'primeng/api';
import { DialogModule } from 'primeng/dialog';
import { TooltipModule } from 'primeng/tooltip';
import { PosAuth } from '../core/pos-auth.service';
import { CartLine, PosCart, itemLabel } from '../core/pos-cart.service';
import { PosApi } from '../core/pos-api.service';
import { PosConnectivity } from '../core/pos-connectivity.service';
import { findByPhone, looksLikePhone, matchesCustomer } from '../core/pos-customer-phone';
import { PosDb } from '../core/pos-db';
import { errorMessage } from '../core/pos-http.service';
import { alternativesOf, expiryLabel, inStockOnly, saltLine } from '../core/pos-pharmacy';
import { PosShelf } from '../core/pos-shelf.service';
import { POS_TOAST_KEY } from '../core/pos-hub.service';
import { isWalkIn } from '../core/pos-payment-rules';
import { KeyboardWedgeDetector, hasBarcodeDetector } from '../core/pos-scanner';
import { discountCapBlock } from '../core/pos-pharmacy';
import { CatalogItem, DiscountType, POS_PERM, SyncCustomer } from '../core/pos.models';
import { PosState } from '../core/pos-state.service';
import { PosMoneyPipe, PosQtyPipe } from './pos-money.pipe';
import { PosProductGridComponent } from './pos-product-grid.component';

type MobileTab = 'products' | 'cart' | 'more';

/**
 * A38 FSD §17.2 — the selling screen: categories (incl. favourites), product tiles with stock badges, search by
 * name/SKU/barcode, keyboard-wedge + camera scanning, weighable quantities, cart with discounts (POS_ORDER_DISCOUNT),
 * customer, note and §1 totals. Phones (< 768 px) get a bottom nav: Products, Cart, Pay, More.
 */
@Component({
    selector: 'pos-sell',
    standalone: true,
    imports: [FormsModule, DialogModule, TooltipModule, PosMoneyPipe, PosQtyPipe, PosProductGridComponent],
    styleUrls: ['./pos-sell.component.scss'],
    templateUrl: './pos-sell.component.html'
})
export class PosSellComponent implements OnDestroy {
    readonly state = inject(PosState);
    readonly cart = inject(PosCart);
    readonly auth = inject(PosAuth);
    protected readonly db = inject(PosDb);
    private readonly api = inject(PosApi);
    readonly conn = inject(PosConnectivity);
    protected readonly router = inject(Router);
    protected readonly messages = inject(MessageService);
    readonly shelf = inject(PosShelf);

    // ── Pharmacy: alternatives ──
    readonly salt = saltLine;
    readonly expiry = expiryLabel;
    /** The medicine whose alternatives are shown, and the cart line a pick replaces. */
    readonly alternativesFor = signal<{ item: CatalogItem; lineId: string | null; reason: string | null } | null>(null);
    readonly alternatives = signal<CatalogItem[]>([]);
    /** Out-of-stock makes are listed only on request. */
    readonly showAllAlternatives = signal(false);
    readonly inStock = computed(() => inStockOnly(this.alternatives(), v => this.available(v)));
    readonly listedAlternatives = computed(() => (this.showAllAlternatives() ? this.alternatives() : this.inStock()));
    /** Cart lines that are medicines with at least one alternative. */
    readonly swappable = signal<ReadonlySet<string>>(new Set());

    private readonly watchCart = effect(() => void this.markSwappable(this.cart.lines()));

    private async markSwappable(lines: CartLine[]): Promise<void> {
        const found = new Set<string>();
        for (const line of lines) {
            const item = await this.db.catalog.get(line.variantUuid);
            if (item?.matchKey && (await this.db.catalog.where('matchKey').equals(item.matchKey).count()) > 1) found.add(line.variantUuid);
        }
        this.swappable.set(found);
    }

    async showAlternatives(item: CatalogItem, lineId: string | null = null, reason: string | null = null): Promise<void> {
        await this.shelf.refresh();
        const same = item.matchKey ? await this.db.catalog.where('matchKey').equals(item.matchKey).toArray() : [];
        this.alternatives.set(alternativesOf(item, same, v => this.available(v)));
        this.showAllAlternatives.set(false);
        this.alternativesFor.set({ item, lineId, reason });
    }

    async lineAlternatives(line: CartLine): Promise<void> {
        const item = await this.db.catalog.get(line.variantUuid);
        if (item) await this.showAlternatives(item, line.localLineId);
    }

    /** Units that can be sold now. */
    available(variantUuid: string): number {
        return this.shelf.of(variantUuid)?.sellable ?? this.shelf.rows().get(variantUuid)?.available ?? 0;
    }

    pickAlternative(item: CatalogItem): void {
        const target = this.alternativesFor();
        const replaced = target?.lineId ? this.cart.lines().find(l => l.localLineId === target.lineId) : null;
        this.alternativesFor.set(null);
        // A loose line stays loose: five tablets are swapped for five tablets, never for five packs.
        const loose = !!replaced?.unitsPerPack;
        if (loose) {
            const unit = replaced!.unitLabel || 'unit';
            if (!item.looseUnitsPerPack || item.loosePrice == null || (item.looseUnitLabel || 'unit').toLowerCase() !== unit.toLowerCase()) {
                this.toast('error', 'Cannot swap', `${itemLabel(item)} is not set up to be sold by the ${unit}. Add it as a pack, or set its loose units first.`);
                return;
            }
        }
        const added = this.cart.add(item, replaced?.quantity ?? 1, null, loose);
        if (!added) {
            this.toast('error', 'Cannot sell', this.cart.refusal()!);
            return;
        }
        if (replaced) this.cart.remove(replaced.localLineId);
    }

    /** Adds to the cart, saying why when it may not be sold and offering what may be instead. */
    /** The "Loose" button on a tile: one strip / tablet. */
    tapLoose(item: CatalogItem): void {
        this.addToCart(item, 1, null, true);
    }

    protected addToCart(item: CatalogItem, quantity: number, barcode?: string | null, loose = false): void {
        const added = this.cart.add(item, quantity, barcode, loose);
        if (!added) {
            const why = this.cart.refusal()!;
            if (item.matchKey) void this.showAlternatives(item, null, why);
            else this.toast('error', 'Cannot sell', why);
            return;
        }
        const soon = this.shelf.of(item.variantUuid)?.nearExpiry;
        if (soon) this.toast('warn', 'Expires soon', `${itemLabel(item)}: this batch expires on ${expiryLabel(soon)}.`);
    }

    more(line: CartLine): void {
        this.cart.increment(line.localLineId, 1);
        const why = this.cart.refusal();
        if (why) this.toast('error', 'Cannot sell', why);
    }

    @ViewChild('video') video?: ElementRef<HTMLVideoElement>;

    @ViewChild(PosProductGridComponent) grid?: PosProductGridComponent;

    readonly mobileTab = signal<MobileTab>('products');

    /** Everyone with a signed-in till may ask for a discount; without the right it needs a supervisor's PIN. */
    readonly canDiscount = computed(() => !!this.auth.cashier());
    readonly ownsDiscount = computed(() => this.auth.has(POS_PERM.ORDER_DISCOUNT));
    /** The discount just asked for is more than this cashier may give: the dialog shows the PIN box. */
    readonly needsApprovalPin = signal(false);
    discountPin = '';
    readonly discountError = signal<string | null>(null);
    /** A39: returns / exchanges start from the selling screen too. */
    readonly canReturn = computed(() => this.auth.has(POS_PERM.ORDER_RETURN) && this.state.features().returns);
    readonly cameraSupported = hasBarcodeDetector();
    readonly currency = this.state.currency;

    // dialogs
    readonly weighItem = signal<CatalogItem | null>(null);
    weighQty: number | null = null;
    readonly qtyLine = signal<CartLine | null>(null);
    qtyValue: number | null = null;
    readonly discountTarget = signal<CartLine | 'order' | null>(null);
    discountType: DiscountType = 'PERCENT';
    discountValue: number | null = null;
    readonly customerOpen = signal(false);
    customerQuery = '';
    readonly customerResults = signal<SyncCustomer[]>([]);
    readonly noteOpen = signal(false);
    noteText = '';
    readonly cameraOpen = signal(false);
    readonly cameraError = signal<string | null>(null);

    protected readonly wedge = new KeyboardWedgeDetector();
    private stream: MediaStream | null = null;
    private scanTimer?: ReturnType<typeof setInterval>;

    ngOnDestroy(): void {
        this.stopCamera();
        clearTimeout(this.confirmTimer);
    }

    label = itemLabel;

    startReturn(): void {
        void this.router.navigate(['/pos/return']);
    }

    // ── adding items ────────────────────────────────────────────────────────

    tap(item: CatalogItem, barcode?: string | null): void {
        if (item.isWeighable) {
            this.weighItem.set(item);
            this.weighQty = null;
            return;
        }
        this.addToCart(item, 1, barcode);
    }

    confirmWeight(): void {
        const item = this.weighItem();
        if (item && this.weighQty && this.weighQty > 0) this.addToCart(item, this.weighQty);
        this.weighItem.set(null);
    }

    /** Barcode from the wedge scanner, the camera or Enter in the search box. Barcode first, then SKU. */
    async handleCode(code: string): Promise<boolean> {
        const c = code.trim();
        if (!c) return false;
        let item = await this.db.catalog.where('barcode').equals(c).first();
        if (!item) item = await this.db.catalog.where('sku').equalsIgnoreCase(c).first();
        if (!item) {
            this.toast('warn', 'Not found', `No product with barcode or SKU "${c}".`);
            return false;
        }
        if (!item.isActive) {
            this.toast('warn', 'Not available', `${itemLabel(item)} is not available for sale at the POS.`);
            return false;
        }
        this.tap(item, item.barcode === c ? c : null);
        return true;
    }

    /** Enter in the grid's search box without a single match: try it as a barcode / SKU. */
    async searchCode(q: string): Promise<void> {
        if (await this.handleCode(q)) this.grid?.clearSearch();
    }

    @HostListener('document:keydown', ['$event'])
    onKeydown(e: KeyboardEvent): void {
        if (this.anyDialogOpen()) return;
        // Shortcuts: F2 = search / scan, F8 = pay.
        if (e.key === 'F2') {
            e.preventDefault();
            this.grid?.searchBox?.nativeElement.focus();
            return;
        }
        if (e.key === 'F8') {
            e.preventDefault();
            this.pay();
            return;
        }
        const code = this.wedge.handle(e.key, e.timeStamp || performance.now());
        if (!code) return;
        e.preventDefault();
        // The scan may have typed into a focused input: take it back out.
        const el = document.activeElement as HTMLInputElement | null;
        if (el && el.tagName === 'INPUT' && typeof el.value === 'string' && el.value.endsWith(code)) {
            el.value = el.value.slice(0, -code.length);
            if (this.grid && el === this.grid.searchBox?.nativeElement) this.grid.search.set(el.value);
        }
        void this.handleCode(code);
    }

    protected anyDialogOpen(): boolean {
        return !!(this.weighItem() || this.qtyLine() || this.discountTarget() || this.alternativesFor() || this.customerOpen() || this.noteOpen() || this.cameraOpen());
    }

    // ── cart lines ──────────────────────────────────────────────────────────

    lineTotal(index: number): number {
        return this.cart.totals().lines[index]?.lineTotal ?? 0;
    }

    lineDiscount(index: number): number {
        return this.cart.totals().lines[index]?.discountAmount ?? 0;
    }

    /** The quantity box on a cart line: a typed number replaces the quantity; zero or less is refused and the old value comes back. */
    commitQty(line: CartLine, event: Event): void {
        const input = event.target as HTMLInputElement;
        const typed = Number(input.value);
        if (input.value.trim() === '' || !Number.isFinite(typed) || typed <= 0) {
            input.value = String(line.quantity);
            if (input.value.trim() !== '' && typed < 0) this.toast('warn', 'Quantity', 'Quantity cannot be negative. Use the bin to remove the line.');
            return;
        }
        if (typed === line.quantity) return;
        this.cart.refusal.set(null);
        this.cart.setQuantity(line.localLineId, typed);
        const why = this.cart.refusal();
        if (why) {
            this.toast('error', 'Cannot sell', why);
            input.value = String(line.quantity);
        }
    }

    /** Order discount typed in the totals: % or amount. */
    readonly orderMode = signal<DiscountType>('PERCENT');
    readonly orderModeShown = computed<DiscountType>(() => (this.cart.orderDiscountType() === 'AMOUNT' ? 'AMOUNT' : this.cart.orderDiscountType() === 'PERCENT' ? 'PERCENT' : this.orderMode()));

    toggleOrderMode(): void {
        const next: DiscountType = this.orderModeShown() === 'PERCENT' ? 'AMOUNT' : 'PERCENT';
        this.orderMode.set(next);
        const current = this.cart.orderDiscountValue();
        if (current > 0) this.commitOrderDiscount(String(current), next);
        else this.cart.setOrderDiscount('NONE', 0);
    }

    commitOrderDiscount(raw: string, type: DiscountType = this.orderModeShown()): void {
        const value = raw.trim() === '' ? 0 : Number(raw);
        this.discountType = type;
        this.discountValue = value;
        this.discountPin = '';
        this.needsApprovalPin.set(false);
        this.discountError.set(null);
        this.discountTarget.set('order');
        // An invalid value, or one that needs a supervisor's PIN, leaves the dialog open with the reason.
        void this.applyDiscount(value === 0);
    }

    /** Line discount typed on the cart line itself: which line and whether it is a % or an amount. */
    readonly lineDisc = signal<{ id: string; type: DiscountType } | null>(null);
    readonly lineDiscError = signal<string | null>(null);

    lineDiscIs(line: CartLine, type: DiscountType): boolean {
        const d = this.lineDisc();
        return d ? d.id === line.localLineId && d.type === type : line.discountType === type && line.discountValue > 0;
    }

    toggleLineDisc(line: CartLine, type: DiscountType): void {
        const d = this.lineDisc();
        this.lineDiscError.set(null);
        this.lineDisc.set(d && d.id === line.localLineId && d.type === type ? null : { id: line.localLineId, type });
    }

    async commitLineDisc(line: CartLine, raw: string): Promise<void> {
        const d = this.lineDisc();
        if (!d) return;
        const value = raw.trim() === '' ? 0 : Number(raw);
        this.discountType = d.type;
        this.discountValue = value;
        this.discountPin = '';
        this.needsApprovalPin.set(false);
        this.discountError.set(null);
        this.lineDiscError.set(null);
        this.discountTarget.set(line);
        await this.applyDiscount(value === 0);
        if (!this.discountTarget()) {
            this.lineDisc.set(null);
            return;
        }
        // Still open: a supervisor's PIN is needed (the dialog asks for it); any other reason is shown on the line.
        if (!this.needsApprovalPin()) {
            this.lineDiscError.set(this.discountError());
            this.discountTarget.set(null);
        }
    }

    /** The most a discount may be: the line's amount, or the order subtotal. */
    discountCap(): number {
        const t = this.discountTarget();
        const cap = t && t !== 'order' ? t.unitPrice * t.quantity : this.cart.totals().subtotal;
        return Math.round(cap * 100) / 100;
    }

    editQty(line: CartLine): void {
        this.qtyLine.set(line);
        this.qtyValue = line.quantity;
    }

    confirmQty(): void {
        const line = this.qtyLine();
        if (line && this.qtyValue !== null) {
            this.cart.refusal.set(null);
            this.cart.setQuantity(line.localLineId, this.qtyValue);
            const why = this.cart.refusal();
            if (why) this.toast('error', 'Cannot sell', why);
        }
        this.qtyLine.set(null);
    }

    openDiscount(target: CartLine | 'order'): void {
        if (!this.canDiscount()) return;
        this.discountPin = '';
        this.needsApprovalPin.set(false);
        this.discountError.set(null);
        this.discountTarget.set(target);
        if (target === 'order') {
            this.discountType = this.cart.orderDiscountType() === 'AMOUNT' ? 'AMOUNT' : 'PERCENT';
            this.discountValue = this.cart.orderDiscountValue() || null;
        } else {
            this.discountType = target.discountType === 'AMOUNT' ? 'AMOUNT' : 'PERCENT';
            this.discountValue = target.discountValue || null;
        }
    }

    approvalText(): string {
        const limit = this.cart.discountLimit();
        return limit > 0 ? `You can give up to ${limit}%. For more, a supervisor enters their PIN.` : 'A supervisor must enter their PIN for a discount.';
    }

    /** A supervisor's PIN okays the discount now on the bill, up to that share of it. Null when accepted, else why not. */
    protected async approveDiscount(pin: string): Promise<string | null> {
        const res = await this.auth.verifyStaffPinOffline(pin.trim());
        if (!res.ok) return res.message;
        if (!res.staff.permissions.includes(POS_PERM.ORDER_DISCOUNT)) return `${res.staff.name} cannot approve discounts.`;
        this.cart.discountApprover.set({ userId: res.staff.userId, name: res.staff.name, pct: this.cart.discountPct() });
        return null;
    }

    async applyDiscount(remove = false): Promise<void> {
        const t = this.discountTarget();
        const type: DiscountType = remove ? 'NONE' : this.discountType;
        const value = remove ? 0 : (this.discountValue ?? 0);
        this.discountError.set(null);
        if (!remove) {
            if (!Number.isFinite(value) || value < 0) { this.discountError.set('A discount cannot be negative.'); return; }
            if (type === 'PERCENT' && (value > 99 || !Number.isInteger(value))) { this.discountError.set('Percentage must be a whole number from 0 to 99.'); return; }
            const cap = this.discountCap();
            if (type === 'AMOUNT' && value > cap) { this.discountError.set(`Discount cannot be more than ${cap.toFixed(2)}${t === 'order' ? ' (the subtotal)' : ' (the line amount)'}.`); return; }
        }
        const prev = t === 'order'
            ? { type: this.cart.orderDiscountType(), value: this.cart.orderDiscountValue() }
            : t ? { type: t.discountType, value: t.discountValue } : null;
        if (t === 'order') this.cart.setOrderDiscount(type, value);
        else if (t) this.cart.setLineDiscount(t.localLineId, type, value);
        const totals = this.cart.totals();
        const undo = () => {
            if (!prev) return;
            if (t === 'order') this.cart.setOrderDiscount(prev.type, prev.value);
            else if (t) this.cart.setLineDiscount(t.localLineId, prev.type, prev.value);
        };
        const why = discountCapBlock(totals.discountAmount, totals.subtotal);
        if (why && prev) {
            undo();
            this.discountError.set(why);
            return;
        }
        if (!remove && this.cart.needsDiscountApproval()) {
            const asked = this.needsApprovalPin();
            this.needsApprovalPin.set(true);
            const refused = asked ? await this.approveDiscount(this.discountPin) : this.approvalText();
            if (refused) {
                undo();
                this.discountError.set(refused);
                return;
            }
        }
        if (!this.cart.hasDiscount() && !this.ownsDiscount()) this.cart.discountApprover.set(null);
        this.discountTarget.set(null);
    }

    // ── customer / note ─────────────────────────────────────────────────────

    async openCustomer(): Promise<void> {
        this.customerOpen.set(true);
        this.customerQuery = '';
        this.newCustomerName = '';
        this.phoneNotFound.set(false);
        this.customerError.set(null);
        await this.searchCustomers();
    }

    /** A whole phone number was typed and no customer on this device has it — offer to look it up on the server or add it. */
    readonly phoneNotFound = signal(false);
    readonly customerBusy = signal(false);
    readonly customerError = signal<string | null>(null);
    newCustomerName = '';
    private searchSeq = 0;

    async searchCustomers(): Promise<void> {
        const seq = ++this.searchSeq;
        const q = this.customerQuery.trim();
        this.customerError.set(null);
        const all = (await this.db.customers.toArray()).filter(c => c.isActive && !isWalkIn(c));
        const hits = all.filter(c => matchesCustomer(c, q)).sort((a, b) => a.name.localeCompare(b.name)).slice(0, 40);
        if (seq !== this.searchSeq) return;
        this.customerResults.set(hits);
        this.phoneNotFound.set(false);
        if (!looksLikePhone(q) || findByPhone(all, q)) return;

        // Not on this device: another counter may have added them since the last sync, so ask the server (online only).
        if (this.conn.online()) {
            try {
                const found = await this.api.customerByPhone(q);
                if (seq !== this.searchSeq) return;
                if (found && found.isActive) {
                    await this.db.customers.put(found);
                    this.customerResults.set([found, ...hits.filter(h => h.uuid !== found.uuid)]);
                    return;
                }
            } catch {
                /* a failed lookup just leaves the add form below */
            }
        }
        if (seq === this.searchSeq) this.phoneNotFound.set(true);
    }

    /** Creates the customer from the name and the phone typed in the search box, then puts them on the sale. */
    async addCustomer(): Promise<void> {
        const name = this.newCustomerName.trim();
        if (!name || this.customerBusy()) return;
        this.customerBusy.set(true);
        this.customerError.set(null);
        try {
            const r = await this.api.quickAddCustomer(name, this.customerQuery.trim());
            await this.db.customers.put(r.customer);
            this.newCustomerName = '';
            this.pickCustomer(r.customer);
            this.messages.add({
                key: POS_TOAST_KEY, severity: 'success',
                summary: r.created ? 'Customer added' : 'Customer already on file',
                detail: r.created ? r.customer.name : `${r.customer.name} already has that number.`
            });
        } catch (e) {
            this.customerError.set(errorMessage(e, 'The customer could not be added.'));
        } finally {
            this.customerBusy.set(false);
        }
    }

    pickCustomer(c: SyncCustomer | null): void {
        this.cart.setCustomer(c);
        this.customerOpen.set(false);
    }

    openNote(): void {
        this.noteText = this.cart.note();
        this.noteOpen.set(true);
    }

    saveNote(): void {
        this.cart.note.set(this.noteText.trim());
        this.noteOpen.set(false);
    }

    /** Units in the cart (a weighed item counts once). */
    readonly itemCount = computed(() => this.cart.lines().reduce((n, l) => n + (l.isWeighable ? 1 : l.quantity), 0));

    /** True for a few seconds after the first tap on Clear when the cart holds more than two lines: the second tap clears. */
    readonly confirmClear = signal(false);
    private confirmTimer?: ReturnType<typeof setTimeout>;

    clearCart(): void {
        if (this.cart.lines().length > 2 && !this.confirmClear()) {
            this.confirmClear.set(true);
            clearTimeout(this.confirmTimer);
            this.confirmTimer = setTimeout(() => this.confirmClear.set(false), 3000);
            return;
        }
        clearTimeout(this.confirmTimer);
        this.confirmClear.set(false);
        this.cart.clear();
    }

    pay(): void {
        if (this.cart.isEmpty()) return;
        void this.router.navigate(['/pos/payment']);
    }

    /** The one-tap buttons offered here: the store's own methods, limited to those that settle a whole total in one go. */
    readonly quickMethods = computed(() => this.state.paymentMethods().filter(m => m === 'CASH' || m === 'CARD'));

    /** Cash exact / Card: the payment page adds the whole total as that tender and completes the sale (every rule still runs there). */
    quickPay(method: 'CASH' | 'CARD'): void {
        if (this.cart.isEmpty()) return;
        void this.router.navigate(['/pos/payment'], { queryParams: { quick: method } });
    }

    // ── camera scanning (BarcodeDetector) ───────────────────────────────────

    async openCamera(): Promise<void> {
        this.cameraError.set(null);
        this.cameraOpen.set(true);
        try {
            this.stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } });
            setTimeout(() => this.startDetecting(), 0);
        } catch {
            this.cameraError.set('The camera could not be opened. Allow camera access in the browser.');
        }
    }

    private startDetecting(): void {
        const video = this.video?.nativeElement;
        if (!video || !this.stream) return;
        video.srcObject = this.stream;
        void video.play();
        const Detector = (window as unknown as { BarcodeDetector: new () => { detect(src: CanvasImageSource): Promise<{ rawValue: string }[]> } }).BarcodeDetector;
        const detector = new Detector();
        let busy = false;
        this.scanTimer = setInterval(async () => {
            if (busy || video.readyState < 2) return;
            busy = true;
            try {
                const codes = await detector.detect(video);
                if (codes.length && codes[0].rawValue) {
                    this.closeCamera();
                    await this.handleCode(codes[0].rawValue);
                }
            } catch {
                /* keep trying */
            } finally {
                busy = false;
            }
        }, 300);
    }

    closeCamera(): void {
        this.cameraOpen.set(false);
        this.stopCamera();
    }

    private stopCamera(): void {
        clearInterval(this.scanTimer);
        this.stream?.getTracks().forEach(t => t.stop());
        this.stream = null;
    }

    protected toast(severity: 'warn' | 'info' | 'error', summary: string, detail: string): void {
        this.messages.add({ key: POS_TOAST_KEY, severity, summary, detail, life: 4000 });
    }
}
