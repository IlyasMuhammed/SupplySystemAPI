import { Injectable, signal } from '@angular/core';

export type StorageProtection = 'unknown' | 'persistent' | 'best-effort' | 'unsupported';

/**
 * The till keeps unsynced sales, the catalogue and stock in the browser's IndexedDB. A browser may clear "best-effort"
 * storage when the disk is low, which would lose sales that have not reached the server. Asking for persistent storage
 * stops that (Chrome grants it to an installed app or a site in regular use). This asks at start-up and reports the result.
 */
@Injectable({ providedIn: 'root' })
export class PosStorage {
    readonly protection = signal<StorageProtection>('unknown');
    readonly usedMb = signal<number | null>(null);
    readonly quotaMb = signal<number | null>(null);

    /** Requests persistent storage once the till activates; safe to call repeatedly. */
    async protect(): Promise<StorageProtection> {
        const s = typeof navigator !== 'undefined' ? navigator.storage : undefined;
        if (!s?.persist || !s.persisted) {
            this.protection.set('unsupported');
            return 'unsupported';
        }
        try {
            let ok = await s.persisted();
            if (!ok) ok = await s.persist();
            this.protection.set(ok ? 'persistent' : 'best-effort');
            if (s.estimate) {
                const e = await s.estimate();
                this.usedMb.set(e.usage != null ? Math.round(e.usage / 1048576) : null);
                this.quotaMb.set(e.quota != null ? Math.round(e.quota / 1048576) : null);
            }
        } catch {
            this.protection.set('best-effort');
        }
        return this.protection();
    }
}
