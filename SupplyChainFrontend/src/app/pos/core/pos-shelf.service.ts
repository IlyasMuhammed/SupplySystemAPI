import { Injectable, inject, signal } from '@angular/core';
import { CFG, PosDb } from './pos-db';
import { Shelf, expiredBlock, outOfStockBlock, packsOf, shelfOf, todayIso } from './pos-pharmacy';
import { StockRow } from './pos.models';

/** What is on the shelf by batch, as the till knows it: the last stock snapshot less the sales not synced yet. */
@Injectable({ providedIn: 'root' })
export class PosShelf {
    private readonly db = inject(PosDb);

    readonly rows = signal<ReadonlyMap<string, StockRow>>(new Map());
    private readonly pending = signal<ReadonlyMap<string, number>>(new Map());
    /** True for a pharmacy till (the server sent batches or medicine details): only then is an empty shelf a hard stop. */
    private readonly pharmacy = signal(false);
    /** Items that hold no stock (services, prepared goods): never stopped for lack of stock. */
    /** True on a device that has never downloaded stock: an empty shelf then means nothing is known yet, not that nothing is in stock. */
    readonly awaitingStock = signal(false);
    private readonly untracked = signal<ReadonlySet<string>>(new Set());

    async refresh(): Promise<void> {
        const rows = await this.db.stock.toArray();
        const catalog = await this.db.catalog.toArray();
        // Only a pharmacy's rows carry batches / its catalogue carries salts; without them there is nothing to work out.
        const pharmacy = rows.some(r => r.batches) || catalog.some(c => !!c.genericName);
        const orders = pharmacy ? await this.db.orders.where('syncStatus').notEqual('synced').toArray() : [];
        const pending = new Map<string, number>();
        for (const order of orders)
            // Stock is in packs: five loose tablets of a 24-pack are 0.2083 of one, not five.
            for (const line of order.payload.lines) pending.set(line.variantUuid, (pending.get(line.variantUuid) ?? 0) + packsOf(line.quantity, line.unitsPerPack));
        this.pending.set(pending);
        this.untracked.set(new Set(catalog.filter(c => c.isStockable === false).map(c => c.variantUuid)));
        this.pharmacy.set(pharmacy);
        this.awaitingStock.set(pharmacy && rows.length === 0 && !(await this.db.getConfig<string>(CFG.lastStockAt)));
        this.rows.set(new Map(rows.map(r => [r.variantUuid, r])));
    }

    /** Null unless the server sent batches for the item (a pharmacy). */
    of(variantUuid: string): Shelf | null {
        return shelfOf(this.rows().get(variantUuid), this.pending().get(variantUuid) ?? 0);
    }

    /**
     * Packs that can be sold now, or null when nothing limits it (not a pharmacy, an item that holds no stock, or stock that has not
     * arrived on this till yet).
     */
    have(variantUuid: string): number | null {
        if (!this.pharmacy() || this.untracked().has(variantUuid) || this.awaitingStock()) return null;
        const shelf = this.of(variantUuid);
        return shelf ? shelf.sellable : Math.max(0, (this.rows().get(variantUuid)?.available ?? 0) - (this.pending().get(variantUuid) ?? 0));
    }

    /** Expiry date of the batch that goes out next, however far away. Null without dated batches. */
    nextExpiry(variantUuid: string): string | null {
        const today = todayIso();
        let taken = this.pending().get(variantUuid) ?? 0;
        for (const b of [...(this.rows().get(variantUuid)?.batches ?? [])].filter(x => x.expiryDate >= today).sort((x, y) => x.expiryDate.localeCompare(y.expiryDate))) {
            if (b.quantity > taken) return b.expiryDate;
            taken -= b.quantity;
        }
        return null;
    }

    /** Why this many of the item may not be sold, or null. Expired stock stops every business that has batches; an empty shelf stops a pharmacy. */
    block(variantUuid: string, quantity: number, name: string, loose?: { unitsPerPack: number; unit: string } | null): string | null {
        const shelf = this.of(variantUuid);
        const expired = expiredBlock(shelf, quantity, name, loose);
        if (expired || !this.pharmacy() || this.untracked().has(variantUuid)) return expired;
        if (this.awaitingStock()) return 'Stock is still loading on this till. Wait a moment for the first sync to finish.';
        return outOfStockBlock(this.have(variantUuid) ?? 0, quantity, name, loose);
    }
}
