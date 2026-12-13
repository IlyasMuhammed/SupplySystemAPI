import { Injectable, inject, signal } from '@angular/core';
import { PosDb } from './pos-db';
import { Shelf, expiredBlock, shelfOf } from './pos-pharmacy';
import { StockRow } from './pos.models';

/** What is on the shelf by batch, as the till knows it: the last stock snapshot less the sales not synced yet. */
@Injectable({ providedIn: 'root' })
export class PosShelf {
    private readonly db = inject(PosDb);

    readonly rows = signal<ReadonlyMap<string, StockRow>>(new Map());
    private readonly pending = signal<ReadonlyMap<string, number>>(new Map());

    async refresh(): Promise<void> {
        const rows = await this.db.stock.toArray();
        // Only a pharmacy's rows carry batches; without them there is nothing to work out.
        const orders = rows.some(r => r.batches) ? await this.db.orders.where('syncStatus').notEqual('synced').toArray() : [];
        const pending = new Map<string, number>();
        for (const order of orders)
            for (const line of order.payload.lines) pending.set(line.variantUuid, (pending.get(line.variantUuid) ?? 0) + line.quantity);
        this.pending.set(pending);
        this.rows.set(new Map(rows.map(r => [r.variantUuid, r])));
    }

    /** Null unless the server sent batches for the item (a pharmacy). */
    of(variantUuid: string): Shelf | null {
        return shelfOf(this.rows().get(variantUuid), this.pending().get(variantUuid) ?? 0);
    }

    /** Why this many of the item may not be sold, or null. */
    block(variantUuid: string, quantity: number, name: string): string | null {
        return expiredBlock(this.of(variantUuid), quantity, name);
    }
}
