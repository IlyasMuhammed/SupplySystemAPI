import { Injectable, signal } from '@angular/core';

const KEY = 'sms-pos.print';

interface PrintPrefs {
    auto: boolean;
    copies: number;
}

/**
 * Receipt printing for the thermal printer attached to THIS till (the setting lives on the device, not on the server).
 * With "Print automatically" on, a receipt prints as soon as a sale, return or exchange completes. The page uses
 * window.print(), so for a silent print (no dialog) start the till's Chrome with `--kiosk-printing` and make the thermal printer
 * the Windows default printer; set the driver to cut the paper and open the cash drawer after each job.
 */
@Injectable({ providedIn: 'root' })
export class PosPrinter {
    readonly auto = signal(false);
    readonly copies = signal(1);

    constructor() {
        try {
            const raw = localStorage.getItem(KEY);
            if (raw) {
                const p = JSON.parse(raw) as Partial<PrintPrefs>;
                this.auto.set(p.auto === true);
                this.copies.set(clampCopies(p.copies));
            }
        } catch {
            /* defaults */
        }
    }

    setAuto(on: boolean): void {
        this.auto.set(on);
        this.save();
    }

    setCopies(n: number): void {
        this.copies.set(clampCopies(n));
        this.save();
    }

    /** Prints the receipt on screen now (manual button or auto), once per copy. */
    print(): void {
        for (let i = 0; i < this.copies(); i++) window.print();
    }

    /**
     * Auto-print for a receipt page that was just opened because a sale completed. The navigation carries
     * `state.justCompleted`; it is consumed so reloading the page or opening the receipt later from History never prints again.
     * Returns true when it printed.
     */
    autoPrintIfJustCompleted(): boolean {
        const st = history.state as { justCompleted?: boolean } | null;
        if (!st?.justCompleted) return false;
        history.replaceState({ ...st, justCompleted: false }, '');
        if (!this.auto()) return false;
        this.print();
        return true;
    }

    private save(): void {
        try {
            localStorage.setItem(KEY, JSON.stringify({ auto: this.auto(), copies: this.copies() } satisfies PrintPrefs));
        } catch {
            /* storage blocked: the choice lasts until reload */
        }
    }
}

function clampCopies(n: unknown): number {
    const v = Math.round(Number(n));
    return Number.isFinite(v) ? Math.min(3, Math.max(1, v)) : 1;
}
