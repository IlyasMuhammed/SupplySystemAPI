import { Component, ElementRef, ViewChild, computed, effect, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TooltipModule } from 'primeng/tooltip';
import { itemLabel } from '../core/pos-cart.service';
import { PosDb } from '../core/pos-db';
import { expiryLabel, saltLine, saltTerms } from '../core/pos-pharmacy';
import { PosShelf } from '../core/pos-shelf.service';
import { CatalogCategory, CatalogItem } from '../core/pos.models';
import { PosSync } from '../core/pos-sync.service';
import { PosMoneyPipe, PosQtyPipe } from './pos-money.pipe';

type CatKey = 'fav' | 'all' | number;

/** Max tiles rendered at once (search narrows further). */
const GRID_LIMIT = 240;

/** At or below this many units a tile's stock chip turns amber. */
const LOW_STOCK = 10;

/** Tile top-edge colours by category — distinct enough to tell neighbouring categories apart at a glance. */
const CATEGORY_PALETTE = ['#2563eb', '#0d9488', '#d97706', '#7c3aed', '#db2777', '#16a34a', '#0891b2', '#ea580c'];

/**
 * A38 §17.2 product grid (search by name/SKU/barcode and, for medicines, salt; categories incl. favourites, tiles with stock badges), shared by the
 * selling screen and the A39 exchange screen. Emits the tapped item; Enter with no single match emits the typed code so
 * the host can look it up as a barcode/SKU.
 */
@Component({
    selector: 'pos-product-grid',
    standalone: true,
    imports: [FormsModule, TooltipModule, PosMoneyPipe, PosQtyPipe],
    styles: [
        `
            :host { display: flex; flex-direction: column; gap: .6rem; min-height: 0; flex: 1 1 auto; }
            .searchbar { display: flex; gap: .5rem; }
            .searchwrap { position: relative; flex: 1 1 auto; min-width: 0; }
            .searchwrap .pos-input { padding-right: 2.6rem; }
            .searchwrap .clr { position: absolute; right: .25rem; top: 50%; transform: translateY(-50%); min-height: 36px; min-width: 36px; padding: 0; border-radius: 50%; }
            /* Category chips: ONE row that scrolls sideways (the wheel scrolls it too) instead of three wrapped rows that ate the
               product area; the fade on the right edge hints that there are more. Pill-shaped, never shrunk. */
            .cats {
                display: flex; flex-wrap: nowrap; gap: .4rem; flex: 0 0 auto; padding: .1rem .1rem .35rem;
                overflow-x: auto; overflow-y: hidden; scrollbar-width: thin; scroll-snap-type: x proximity;
                -webkit-mask-image: linear-gradient(to right, #000 calc(100% - 28px), transparent);
                mask-image: linear-gradient(to right, #000 calc(100% - 28px), transparent);
                .pos-btn {
                    flex: 0 0 auto; white-space: nowrap; min-height: 2.4rem; padding: .3rem .9rem; border-radius: 999px; font-size: .92rem;
                    display: inline-flex; align-items: center; gap: .35rem; scroll-snap-align: start;
                }
            }
            .grid { flex: 1 1 auto; min-height: 0; overflow: auto; display: grid; grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); grid-auto-rows: max-content; gap: .6rem; align-content: start; }
            .tile {
                min-height: 128px; display: flex; flex-direction: column; gap: .25rem; text-align: left; padding: .6rem .7rem;
                border-radius: var(--sms-radius); border: 1px solid var(--sms-border); border-top: 4px solid var(--sms-primary-soft-border);
                background: var(--sms-surface); color: var(--sms-text); font: inherit; cursor: pointer; box-shadow: var(--sms-shadow);
                touch-action: manipulation;
                &:active { transform: scale(.98); }
                img { width: 100%; height: 56px; object-fit: contain; }
                // Names wrap to three lines (they used to be cut at two: "Amoxicillin/Clavu…") and the full name is the tooltip.
                .nm { font-weight: 650; line-height: 1.22; overflow: hidden; display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; font-size: .95rem; flex: 0 0 auto; }
                .pr { margin-top: auto; font-weight: 750; font-size: 1.05rem; font-variant-numeric: tabular-nums; }
                // Stock as a small coloured chip, same height on every tile: green = fine, amber = low, red = out, grey = not tracked.
                .st { align-self: flex-start; display: inline-flex; align-items: center; gap: .3rem; font-size: .78rem; font-weight: 650; padding: .1rem .5rem; border-radius: 999px;
                      background: var(--sms-ok-soft); color: var(--sms-ok); min-height: 1.4rem; }
                .st.low { background: var(--sms-warn-soft); color: var(--sms-warn); }
                .st.na { background: var(--sms-surface-2); color: var(--sms-text-muted); font-weight: 600; }
                // Not available in stock: red edge and tint plus a bold red label, so it cannot be missed at a glance.
                &.out { background: var(--sms-danger-soft); border-color: var(--sms-danger); }
                &.out .nm { color: var(--sms-danger); }
                &.marked { outline: 3px solid var(--sms-primary); outline-offset: -1px; }
                .st.out { background: var(--sms-danger); color: #fff; font-size: .8rem; font-weight: 700; }
            }
            .loose { align-self: flex-start; font-size: .78rem; font-weight: 700; padding: .15rem .55rem; border-radius: 999px; border: 1px solid var(--sms-primary); color: var(--sms-primary); background: var(--sms-surface); cursor: pointer; }
            // One short line by default; tap the salt to read all of it.
            .salt { font-size: .76rem; line-height: 1.2; color: var(--sms-text-muted); cursor: pointer; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
            .salt.open { white-space: normal; overflow: visible; word-break: break-word; }
            .alt { align-self: flex-start; font-size: .78rem; font-weight: 700; padding: .15rem .55rem; border-radius: 999px; border: 1px solid var(--sms-primary); color: var(--sms-primary); background: var(--sms-surface); cursor: pointer; }
            .mrp { font-size: .7rem; line-height: 1.2; color: var(--sms-text-muted); font-variant-numeric: tabular-nums; }
            .empty { padding: 2rem 1rem; text-align: center; color: var(--sms-text-faint); }
            @media (max-width: 767.98px) { .grid { grid-template-columns: repeat(auto-fill, minmax(110px, 1fr)); } }
        `
    ],
    template: `
        <div class="searchbar">
            <div class="searchwrap">
                <input #searchBox class="pos-input" type="text" placeholder="Search medicine, salt, SKU or scan a barcode  (F2)" aria-label="Search products" autocomplete="off"
                    [ngModel]="search()" (ngModelChange)="search.set($event); marked.set(-1)" (keydown.arrowdown)="mark(1, $event)" (keydown.arrowup)="mark(-1, $event)" (keyup.enter)="enter()" (keyup.escape)="clearSearch()" [attr.data-testid]="testIdPrefix() + 'search'" />
                @if (search()) {
                    <button class="pos-btn ghost clr" type="button" (click)="clearSearch(); searchBox.focus()" aria-label="Clear search" [attr.data-testid]="testIdPrefix() + 'search-clear'"><i class="pi pi-times"></i></button>
                }
            </div>
            @if (showCamera()) {
                <button class="pos-btn" type="button" (click)="camera.emit()" pTooltip="Scan with the camera" aria-label="Scan with the camera" [attr.data-testid]="testIdPrefix() + 'camera'"><i class="pi pi-camera"></i></button>
            }
        </div>
        <div class="cats" role="tablist" (wheel)="wheelCats($event)">
            <button class="pos-btn" type="button" role="tab" [class.on]="activeCat() === 'fav'" (click)="activeCat.set('fav'); search.set('')" [attr.data-testid]="testIdPrefix() + 'cat-fav'"><i class="pi pi-star"></i> Favourites</button>
            <button class="pos-btn" type="button" role="tab" [class.on]="activeCat() === 'all'" (click)="activeCat.set('all'); search.set('')">All</button>
            @for (c of categories(); track c.id) {
                @if (categoryCounts().get(c.id) || activeCat() === c.id) {
                    <button class="pos-btn" type="button" role="tab" [class.on]="activeCat() === c.id" (click)="activeCat.set(c.id); search.set('')" [attr.title]="c.name + ' · ' + (categoryCounts().get(c.id) ?? 0) + ' products'">{{ c.name }}</button>
                }
            }
        </div>
        <div class="grid" [attr.data-testid]="testIdPrefix() + 'grid'">
            @for (i of filtered(); track i.variantUuid; let n = $index) {
                <button class="tile" [class.out]="isOut(i)" [class.marked]="n === marked()" type="button" (click)="picked.emit({ item: i, barcode: null })" [attr.title]="label(i)" [style.border-top-color]="isOut(i) ? 'var(--sms-danger)' : (i.color || catColor(i))" [attr.data-testid]="testIdPrefix() + 'tile-' + i.sku" [attr.data-stock]="isOut(i) ? 'out' : (isLow(i) ? 'low' : null)">
                    @if (i.imageUrl) { <img [src]="i.imageUrl" alt="" loading="lazy" /> }
                    <span class="nm">{{ label(i) }}</span>
                    <span class="pr">{{ i.price | posMoney }}@if (i.isWeighable) { <span class="faint"> / {{ i.uomCode || 'kg' }}</span> }</span>
                    @if (i.looseUnitsPerPack && i.loosePrice != null && !isOut(i)) {
                        <span class="loose" role="button" tabindex="0" (click)="$event.stopPropagation(); loosePicked.emit(i)" (keydown.enter)="$event.stopPropagation(); loosePicked.emit(i)" [attr.data-testid]="testIdPrefix() + 'loose-' + i.sku" [attr.title]="'Sell one ' + (i.looseUnitLabel || 'unit') + ' (1 of ' + i.looseUnitsPerPack + ')'">+1 {{ i.looseUnitLabel || 'unit' }} · {{ i.loosePrice | posMoney }}</span>
                    }
                    @if (i.genericName) {
                        <span class="salt" [class.open]="saltOpen().has(i.variantUuid)" role="button" tabindex="0" data-testid="pos-salt"
                            (click)="$event.stopPropagation(); toggleSalt(i)" (keydown.enter)="$event.stopPropagation(); toggleSalt(i)"
                            [attr.title]="saltOpen().has(i.variantUuid) ? 'Tap to hide the salt' : 'Tap to see the full salt'">{{ salt(i) }}</span>
                    }
                    @if (canSwap(i)) {
                        <span class="alt" role="button" tabindex="0" (click)="$event.stopPropagation(); alternativesPicked.emit(i)" (keydown.enter)="$event.stopPropagation(); alternativesPicked.emit(i)"
                            [attr.data-testid]="testIdPrefix() + 'alt-' + i.sku" title="Other makes with the same salt, strength and form"><i class="pi pi-sync"></i> Alternatives</span>
                    }
                    @if (i.mrp != null) { <span class="mrp" data-testid="pos-mrp">MRP {{ i.mrp | posMoney }}</span> }
                    @if (shelfOf(i); as sh) {
                        @if (expiredOnly(i)) { <span class="st out" data-testid="pos-expired"><i class="pi pi-ban"></i> Expired</span> }
                        @else if (sh.nearExpiry) { <span class="st low" data-testid="pos-near-expiry">Exp {{ expiry(sh.nearExpiry) }}</span> }
                    }
                    @if (expiredOnly(i)) {
                        <!-- "Expired" above says why it cannot be sold -->
                    } @else if (isOut(i)) {
                        <span class="st out" data-testid="pos-out-of-stock"><i class="pi pi-ban"></i> Out of stock</span>
                    } @else if (i.isStockable === false) {
                        <span class="st na" data-testid="pos-not-tracked">Not stock-tracked</span>
                    } @else {
                        @if (stockOf(i); as s) {
                            <span class="st" [class.low]="isLow(i)">{{ s | posQty }} in stock</span>
                        } @else {
                            <span class="st na">&nbsp;</span>
                        }
                    }
                </button>
            } @empty {
                <div class="empty">{{ search() ? 'Nothing matches "' + search() + '".' : 'No products here yet. They arrive with the next sync.' }}</div>
            }
        </div>
    `
})
export class PosProductGridComponent {
    private readonly db = inject(PosDb);
    private readonly sync = inject(PosSync);
    private readonly shelf = inject(PosShelf);
    protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

    readonly salt = saltLine;
    /** Tiles whose salt line is expanded. */
    readonly saltOpen = signal<ReadonlySet<string>>(new Set());
    toggleSalt(i: CatalogItem): void {
        const next = new Set(this.saltOpen());
        if (!next.delete(i.variantUuid)) next.add(i.variantUuid);
        this.saltOpen.set(next);
    }
    readonly expiry = expiryLabel;
    shelfOf = (i: CatalogItem) => this.shelf.of(i.variantUuid);
    /** All that is on the shelf is expired. */
    expiredOnly = (i: CatalogItem) => { const s = this.shelfOf(i); return !!s && s.expired > 0 && s.sellable <= 0; };

    readonly showCamera = input(false);
    /** data-testid prefix: the selling screen keeps the A38 ids (`pos-`). */
    readonly testIdPrefix = input('pos-');
    readonly picked = output<{ item: CatalogItem; barcode: string | null }>();
    /** One loose unit (strip / tablet) of an item sold that way. */
    readonly loosePicked = output<CatalogItem>();
    /** Enter in the search box without a single match: the host looks the text up as a barcode / SKU. */
    readonly code = output<string>();
    readonly camera = output<void>();
    /** The "Alternatives" button on a medicine tile. */
    readonly alternativesPicked = output<CatalogItem>();

    /** Medicines that have another make with the same salt, strength and form. */
    private readonly hasAlternatives = computed(() => {
        const counts = new Map<string, number>();
        for (const i of this.items()) if (i.matchKey) counts.set(i.matchKey, (counts.get(i.matchKey) ?? 0) + 1);
        return new Set([...counts].filter(([, n]) => n > 1).map(([k]) => k));
    });
    /** Only the selling screen has the alternatives dialog. */
    readonly showAlternatives = input(false);
    canSwap = (i: CatalogItem) => this.showAlternatives() && !!i.matchKey &&this.hasAlternatives().has(i.matchKey);

    @ViewChild('searchBox') searchBox?: ElementRef<HTMLInputElement>;

    readonly items = signal<CatalogItem[]>([]);
    readonly categories = signal<CatalogCategory[]>([]);
    readonly stock = signal<Map<string, number>>(new Map());
    readonly activeCat = signal<CatKey>('all');
    readonly search = signal('');
    /** The result the arrow keys stand on, -1 for none. Enter adds it. */
    readonly marked = signal(-1);

    /** Products per category, shown on the chips. */
    readonly categoryCounts = computed(() => {
        const counts = new Map<CatalogCategory['id'], number>();
        for (const i of this.items()) if (i.categoryId != null) counts.set(i.categoryId, (counts.get(i.categoryId) ?? 0) + 1);
        return counts;
    });

    readonly filtered = computed(() => this.matches().slice(0, GRID_LIMIT));

    /** Everything that matches the search box, else the chosen category. */
    protected readonly matches = computed(() => {
        const q = this.search().trim().toLowerCase();
        const cat = this.activeCat();
        let list = this.items();
        if (q) {
            const salts = saltTerms(q);
            const tokens = q.split(/\s+/).filter(Boolean);
            const hay = (i: CatalogItem) => [i.name, i.posName, i.variantName, i.genericName, i.strength, i.dosageForm, i.sku].filter(Boolean).join(' ').toLowerCase();
            list = list.filter(
                i =>
                    i.name.toLowerCase().includes(q) ||
                    (i.posName ?? '').toLowerCase().includes(q) ||
                    (i.variantName ?? '').toLowerCase().includes(q) ||
                    salts.some(s => (i.genericName ?? '').toLowerCase().includes(s)) ||
                    i.sku.toLowerCase().includes(q) ||
                    (i.barcode ?? '').toLowerCase() === q ||
                    // "paracetamol 500" / "panadol tablet": every word must be found somewhere in the name, salt, strength or form.
                    (tokens.length > 1 && tokens.every(w => saltTerms(w).some(s => hay(i).includes(s))))
            );
        } else if (cat === 'fav') list = list.filter(i => i.isFavorite);
        else if (cat !== 'all') list = list.filter(i => i.categoryId === cat);
        return list;
    });

    label = itemLabel;

    constructor() {
        effect(() => {
            this.sync.catalogVersion();
            void this.loadCatalog();
        });
        effect(() => {
            this.sync.stockVersion();
            void this.loadStock();
        });
    }

    private async loadCatalog(): Promise<void> {
        const [items, cats] = await Promise.all([this.db.catalog.toArray(), this.db.categories.toArray()]);
        items.sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0) || itemLabel(a).localeCompare(itemLabel(b)));
        this.items.set(items.filter(i => i.isActive));
        this.categories.set(cats.sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0) || a.name.localeCompare(b.name)));
        if (this.activeCat() === 'all' && items.some(i => i.isFavorite && i.isActive)) this.activeCat.set('fav');
    }

    private async loadStock(): Promise<void> {
        const rows = await this.db.stock.toArray();
        await this.shelf.refresh();
        this.stock.set(new Map(rows.map(r => [r.variantUuid, r.available])));
        this.stockLoaded.set(true);
    }

    /** Set once the stock snapshot has been read, so nothing is flagged out of stock before the numbers are known. */
    private readonly stockLoaded = signal(false);

    stockOf(i: CatalogItem): number | null {
        const v = this.stock().get(i.variantUuid);
        return v === undefined ? null : v;
    }

    /**
     * Not available in stock: a stockable item whose available quantity is zero or below — or that has no stock record at
     * all (never received). Items that hold no stock (prepared food, services) are never flagged. Selling a pharmacy item is refused (PosShelf.block); other businesses may still sell it:
     * the server books it as negative stock.
     */
    isOut(i: CatalogItem): boolean {
        if (i.isStockable === false || !this.stockLoaded() || this.shelf.awaitingStock()) return false;
        return (this.stockOf(i) ?? 0) <= 0;
    }

    /** Still in stock but running low (1 .. LOW_STOCK): shown in amber so the cashier can warn the customer. */
    isLow(i: CatalogItem): boolean {
        if (i.isStockable === false || !this.stockLoaded()) return false;
        const s = this.stockOf(i);
        return s !== null && s > 0 && s <= LOW_STOCK;
    }

    /** Top-edge colour per category (a stable pick from a small palette), unless the product has its own colour. */
    catColor(i: CatalogItem): string | null {
        if (i.categoryId == null) return null;
        const n = typeof i.categoryId === 'number' ? i.categoryId : [...String(i.categoryId)].reduce((a, c) => a + c.charCodeAt(0), 0);
        return CATEGORY_PALETTE[Math.abs(n) % CATEGORY_PALETTE.length];
    }

    /** The mouse wheel scrolls the one-row category strip sideways. */
    wheelCats(e: WheelEvent): void {
        const el = e.currentTarget as HTMLElement;
        if (el.scrollWidth <= el.clientWidth || Math.abs(e.deltaX) > Math.abs(e.deltaY)) return;
        el.scrollLeft += e.deltaY;
        e.preventDefault();
    }

    enter(): void {
        const q = this.search().trim();
        if (!q) return;
        const list = this.filtered();
        if (list.length === 1) {
            this.picked.emit({ item: list[0], barcode: null });
            this.clearSearch();
            return;
        }
        // A scanned or typed code always wins; otherwise Enter adds the marked result.
        const exact = this.items().some(i => (i.barcode ?? '').toLowerCase() === q.toLowerCase() || i.sku.toLowerCase() === q.toLowerCase());
        if (exact || list.length === 0) {
            this.code.emit(q);
            return;
        }
        const at = this.marked();
        if (at >= 0 && at < list.length) {
            this.picked.emit({ item: list[at], barcode: null });
            this.clearSearch();
            return;
        }
        // Several match and none is chosen: mark the first, so a medicine is never added by guesswork.
        this.mark(1);
    }

    /** Moves the mark through the results and keeps it in view. */
    mark(step: number, e?: Event): void {
        e?.preventDefault();
        const last = this.filtered().length - 1;
        if (last < 0 || !this.search().trim()) return;
        this.marked.set(Math.min(last, Math.max(0, this.marked() + step)));
        setTimeout(() => this.host.nativeElement.querySelector('.tile.marked')?.scrollIntoView({ block: 'nearest' }));
    }

    clearSearch(): void {
        this.search.set('');
        this.marked.set(-1);
    }
}
