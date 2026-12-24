import { Component, computed, inject } from '@angular/core';
import { itemLabel } from '../core/pos-cart.service';
import { expiryLabel, receiptName, saltLine } from '../core/pos-pharmacy';
import { PosShelf } from '../core/pos-shelf.service';
import { CatalogItem } from '../core/pos.models';
import { PosMoneyPipe, PosQtyPipe } from './pos-money.pipe';
import { PosProductGridComponent } from './pos-product-grid.component';

const LIST_LIMIT = 100;

/** "42 packs", or "15 packs +11" when a pack has been opened to sell singles. */
export function stockText(packs: number, unitsPerPack?: number | null): string {
    const upp = unitsPerPack && unitsPerPack > 1 ? unitsPerPack : 0;
    if (!upp) return `${Math.floor(packs * 100) / 100} ${packs === 1 ? 'pack' : 'packs'}`;
    const units = Math.round(packs * upp);
    const whole = Math.floor(units / upp);
    const rest = units % upp;
    return `${whole} ${whole === 1 ? 'pack' : 'packs'}${rest ? ` +${rest}` : ''}`;
}

/**
 * The counter screen's medicine list: the same search as the tiles (name, salt, code), as rows with stock, expiry, pack and single
 * price, and the chosen medicine's details with other makes of it. The host drives it with the keyboard.
 */
@Component({
    selector: 'pos-medicine-list',
    standalone: true,
    imports: [PosMoneyPipe, PosQtyPipe],
    styles: [
        `
            :host { display: flex; flex-direction: column; gap: 12px; flex: 1 1 auto; min-height: 0; }
            .search { position: relative; }
            .search label { position: absolute; left: 16px; top: 50%; transform: translateY(-50%); font-size: 14px; font-weight: 600; color: var(--sms-text-muted); }
            .search input { width: 100%; height: 48px; padding: 0 16px 0 48px; border: 2px solid var(--sms-primary); border-radius: 8px; background: var(--sms-surface); color: var(--sms-text); font: inherit; font-size: 17px; }
            .search input:focus { outline: 2px solid var(--sms-primary); }
            .box { background: var(--sms-surface); border: 1px solid var(--sms-border); border-radius: 8px; }
            .list { flex: 1 1 auto; min-height: 0; overflow: auto; scroll-padding-top: 38px; padding: 0 4px 4px; }
            .cols { display: grid; grid-template-columns: minmax(0, 1fr) 92px 96px 84px 104px; align-items: center; gap: 10px; width: 100%; padding: 4px 12px; }
            .head { position: sticky; top: 0; z-index: 1; min-height: 36px; background: var(--sms-surface); border-bottom: 1px solid var(--sms-border); font-size: 13px; font-weight: 600; color: var(--sms-text-muted); }
            .r { text-align: right; font-variant-numeric: tabular-nums; }
            .row { min-height: 46px; border: 0; border-radius: 6px; background: transparent; color: var(--sms-text); font: inherit; text-align: left; cursor: pointer; }
            .row:hover { background: var(--sms-row-hover); }
            .row.marked { background: var(--sms-primary-soft); }
            .nm { min-width: 0; line-height: 1.3; }
            .nm strong, .nm small { display: block; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
            .nm strong { font-weight: 600; }
            small, .s { font-size: 13px; }
            small, .m { color: var(--sms-text-muted); }
            .ok { color: var(--sms-ok); } .low { color: var(--sms-warn); } .out { color: var(--sms-danger); font-weight: 600; }
            .empty { padding: 24px 12px; color: var(--sms-text-muted); }
            .det { flex: 0 0 auto; display: grid; grid-template-columns: minmax(0, 1.2fr) minmax(0, 1fr); gap: 20px; min-height: 118px; padding: 14px 16px; }
            .det h2 { font-size: 17px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
            .det p { margin: 4px 0 10px; font-size: 14px; color: var(--sms-text-muted); }
            .det h3 { margin: 2px 0 6px; font-size: 13px; font-weight: 600; color: var(--sms-text-muted); }
            .acts { display: flex; gap: 8px; }
            .acts button { min-height: 38px; padding: 0 12px; white-space: nowrap; border-radius: 6px; border: 1px solid var(--sms-text-faint); background: var(--sms-surface); color: var(--sms-text); font: inherit; font-size: 14px; font-weight: 600; cursor: pointer; }
            .acts button.p { background: var(--sms-primary); border-color: var(--sms-primary); color: var(--sms-on-primary); }
            .alt { display: flex; justify-content: space-between; align-items: center; gap: 12px; width: 100%; min-height: 34px; margin-bottom: 4px; padding: 0 10px; border: 0; border-radius: 6px; background: var(--sms-surface-2); color: var(--sms-text); font: inherit; font-size: 14px; cursor: pointer; }
            .alt span:first-child { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
            .alt span:last-child { flex: 0 0 auto; color: var(--sms-text-muted); }
        `
    ],
    template: `
        <div class="search">
            <label for="ctr-search">F2</label>
            <input #searchBox id="ctr-search" data-ring data-role="search" type="text" autocomplete="off" placeholder="Scan, or type a medicine or salt name" aria-label="Search medicines"
                [value]="search()" (input)="type(searchBox.value)" data-testid="pos-search" />
        </div>
        <div class="box list" tabindex="-1" data-testid="pos-list">
            <div class="cols head"><span>Medicine</span><span>In stock</span><span>Expiry</span><span class="r">Pack</span><span class="r">Single</span></div>
            @for (r of rows(); track r.item.variantUuid; let n = $index) {
                <button type="button" tabindex="-1" class="cols row" [class.marked]="n === marked()" (mousedown)="$event.preventDefault()" (click)="marked.set(n); picked.emit({ item: r.item, barcode: null })" [attr.title]="r.full" [attr.data-testid]="'pos-row-' + r.item.sku">
                    <span class="nm"><strong>{{ r.name }}</strong><small>{{ r.salt }}</small></span>
                    <span class="s" [class]="r.stockClass">{{ r.stock }}</span>
                    <span class="s" [class.low]="r.soon">{{ r.expiry }}</span>
                    <strong class="r">{{ r.item.price | posMoney }}</strong>
                    <span class="s m r">@if (r.item.looseUnitsPerPack && r.item.loosePrice != null) { {{ r.item.loosePrice | posMoney }} each } @else { pack only }</span>
                </button>
            } @empty {
                <p class="empty">{{ search() ? 'No medicine matches. Check the spelling, or search by salt.' : 'No medicines here yet. They arrive with the next sync.' }}</p>
            }
        </div>
        <section class="box det" aria-label="Chosen medicine" data-testid="pos-details">
            @if (chosen(); as r) {
                <div>
                    <h2 [attr.title]="r.full">{{ r.name }}</h2>
                    <p>{{ r.salt }}{{ r.salt ? ', ' : '' }}{{ r.stock }}{{ r.stockClass === 'out' ? '' : ' in stock' }}@if (r.item.mrp != null) { , MRP {{ r.item.mrp | posMoney }} }</p>
                    <div class="acts">
                        <button type="button" class="p" tabindex="-1" (click)="picked.emit({ item: r.item, barcode: null })">Add pack (Enter)</button>
                        @if (r.item.looseUnitsPerPack && r.item.loosePrice != null) {
                            <button type="button" tabindex="-1" (click)="loosePicked.emit(r.item)" data-testid="pos-add-loose">Add {{ r.item.looseUnitLabel || 'unit' }} (Shift+Enter)</button>
                        }
                    </div>
                </div>
                <div>
                    <h3>Same medicine, other brands</h3>
                    @for (a of others(); track a.variantUuid) {
                        <button type="button" class="alt" tabindex="-1" (click)="picked.emit({ item: a, barcode: null })" [attr.title]="label(a)"><span>{{ short(a) }}</span><span>{{ a.price | posMoney }}, {{ units(a) | posQty }} in stock</span></button>
                    } @empty { <p>No other brand in stock.</p> }
                </div>
            } @else {
                <p>Type a name, or press the down arrow, to see a medicine here with other brands of it.</p>
            }
        </section>
    `
})
export class PosMedicineListComponent extends PosProductGridComponent {
    private readonly stockShelf = inject(PosShelf);

    short = (i: CatalogItem) => receiptName(itemLabel(i));
    units = (i: CatalogItem) => this.stockShelf.have(i.variantUuid) ?? this.stockOf(i) ?? 0;

    /** What the shop has comes first, then names that start with the typed text. */
    readonly rows = computed(() => {
        const q = this.search().trim().toLowerCase();
        const stock = this.stock();
        const has = (i: CatalogItem) => i.isStockable === false || (stock.get(i.variantUuid) ?? 0) > 0;
        const starts = (i: CatalogItem) => !!q && itemLabel(i).toLowerCase().startsWith(q);
        return [...(q ? this.matches() : this.items())]
            .sort((a, b) => Number(has(b)) - Number(has(a)) || Number(starts(b)) - Number(starts(a)) || (q ? 0 : Number(b.isFavorite) - Number(a.isFavorite)))
            .slice(0, LIST_LIMIT)
            .map(item => {
                const n = this.units(item);
                const expired = this.expiredOnly(item);
                const next = this.stockShelf.nextExpiry(item.variantUuid);
                const out = item.isStockable !== false && n <= 0 && !this.stockShelf.awaitingStock();
                return {
                    item,
                    name: this.short(item),
                    full: itemLabel(item),
                    salt: saltLine(item),
                    stock: item.isStockable === false ? 'Not counted' : expired ? 'Expired' : out ? 'Out of stock' : stockText(n, item.looseUnitsPerPack),
                    stockClass: item.isStockable === false ? 'm' : out || expired ? 'out' : this.isLow(item) ? 'low' : 'ok',
                    expiry: next ? expiryLabel(next).replace(/^\d+ /, '') : '',
                    soon: !!this.stockShelf.of(item.variantUuid)?.nearExpiry
                };
            });
    });

    readonly chosen = computed(() => this.rows()[this.marked()] ?? null);
    readonly others = computed(() => {
        const at = this.chosen()?.item;
        if (!at?.matchKey) return [];
        return this.items()
            .filter(i => i.matchKey === at.matchKey && i.variantUuid !== at.variantUuid && this.units(i) > 0)
            .sort((a, b) => a.price - b.price)
            .slice(0, 2);
    });

    /** The first match stands ready while something is typed; with an empty box nothing is, so a stray Enter adds nothing. */
    type(text: string): void {
        this.search.set(text);
        this.marked.set(text.trim() ? 0 : -1);
    }

    override mark(step: number): void {
        const last = this.rows().length - 1;
        if (last < 0) return;
        this.marked.set(Math.min(last, Math.max(0, this.marked() + step)));
        setTimeout(() => this.host.nativeElement.querySelector('.row.marked')?.scrollIntoView({ block: 'nearest' }));
    }

    /** Enter in the search box: a typed code wins, then the marked medicine. */
    choose(loose: boolean): void {
        const q = this.search().trim();
        const row = this.chosen();
        const exact = !!q && this.items().some(i => (i.barcode ?? '').toLowerCase() === q.toLowerCase() || i.sku.toLowerCase() === q.toLowerCase());
        if (q && (exact || !row)) this.code.emit(q);
        else if (row && loose && row.item.looseUnitsPerPack && row.item.loosePrice != null) this.loosePicked.emit(row.item);
        else if (row) this.picked.emit({ item: row.item, barcode: null });
    }
}
