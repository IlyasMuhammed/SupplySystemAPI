import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { PosPrinter } from '../core/pos-printer.service';
import { TooltipModule } from 'primeng/tooltip';
import { PosOrders } from '../core/pos-orders.service';
import { LocalOrder } from '../core/pos.models';
import { PosLabelPipe } from './pos-money.pipe';
import { PosReceiptPaperComponent } from './pos-receipt-paper.component';

/** A38 §17.3 — the receipt (HTML, printed with window.print()); the number switches from the offline one once synced. */
@Component({
    selector: 'pos-receipt',
    standalone: true,
    imports: [TooltipModule, PosLabelPipe, PosReceiptPaperComponent],
    template: `
        <div class="pos-page">
            @if (order(); as o) {
                <div class="row wrap">
                    <span class="pos-pill" [class.ok]="o.syncStatus === 'synced'" [class.wn]="o.syncStatus === 'pending' || o.syncStatus === 'syncing'" [class.er]="o.syncStatus === 'error'" data-testid="receipt-sync">
                        {{ o.syncStatus === 'synced' ? 'Synced' : o.syncStatus === 'error' ? 'Sync failed' : 'Waiting to sync' }}
                    </span>
                    @for (f of o.flags ?? []; track f) { <span class="pos-pill wn">{{ f | posLabel }}</span> }
                    <span class="grow"></span>
                    <button class="pos-btn" type="button" (click)="print()" data-testid="receipt-print"><i class="pi pi-print"></i> Print</button>
                    <span pTooltip="Coming soon" tooltipPosition="bottom"><button class="pos-btn" type="button" disabled data-testid="receipt-email"><i class="pi pi-envelope"></i> Email</button></span>
                    <button class="pos-btn primary lg" type="button" (click)="newSale()" data-testid="receipt-new"><i class="pi pi-plus"></i> New sale</button>
                </div>
                @if (o.lastError && o.syncStatus === 'error') { <p class="err-text">{{ o.lastError }}</p> }

                <pos-receipt-paper [order]="o"></pos-receipt-paper>
            } @else {
                <p class="muted">Receipt not found on this device.</p>
                <button class="pos-btn primary" type="button" (click)="newSale()">New sale</button>
            }
        </div>
    `
})
export class PosReceiptComponent implements OnInit, OnDestroy {
    private readonly printer = inject(PosPrinter);
    private readonly route = inject(ActivatedRoute);
    private readonly router = inject(Router);
    private readonly orders = inject(PosOrders);

    readonly order = signal<LocalOrder | null>(null);
    private timer?: ReturnType<typeof setInterval>;

    ngOnInit(): void {
        const id = this.route.snapshot.paramMap.get('localId') ?? '';
        void this.load(id);
        // Pick up the server number once the background push lands.
        this.timer = setInterval(() => {
            if (this.order()?.syncStatus === 'synced') clearInterval(this.timer);
            else void this.load(id);
        }, 3000);
    }

    ngOnDestroy(): void {
        clearInterval(this.timer);
    }

    private async load(id: string): Promise<void> {
        this.order.set((await this.orders.get(id)) ?? null);
        if (this.order() && !this.autoDone) {
            this.autoDone = true;
            // let the receipt paint first, then print it
            setTimeout(() => this.printer.autoPrintIfJustCompleted(), 400);
        }
    }

    private autoDone = false;

    print(): void {
        this.printer.print();
    }

    newSale(): void {
        void this.router.navigate(['/pos/sell']);
    }
}
