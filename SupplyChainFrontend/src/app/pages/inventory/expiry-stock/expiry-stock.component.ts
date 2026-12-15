import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { DropdownModule } from 'primeng/dropdown';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../service/auth.service';
import { environment } from '../../../../environments/environment';

export interface ExpiryStockRow {
    inventoryItemId: number;
    sku: string;
    productName: string;
    genericName?: string | null;
    strength?: string | null;
    warehouseName: string;
    batchNumber?: string | null;
    expiryDate: string;
    daysLeft: number;
    quantity: number;
    value: number;
    grnNumber?: string | null;
    grnUuid?: string | null;
}

export interface ExpiryStockReport {
    days: number;
    expiredCount: number;
    expiredValue: number;
    expiringCount: number;
    expiringValue: number;
    rows: ExpiryStockRow[];
}

/** Pharmacy module — batches that have expired or are about to: what to take off the shelf and send back. */
@Component({
    selector: 'app-expiry-stock',
    standalone: true,
    imports: [CommonModule, FormsModule, RouterModule, ButtonModule, DropdownModule, TableModule, TagModule],
    template: `
        <div class="card">
            <div class="flex align-items-center justify-content-between flex-wrap gap-2 mb-3">
                <div>
                    <h4 class="m-0">Expiry Stock</h4>
                    <small class="text-secondary">Expired batches are blocked at the till. Send them back to the supplier from the goods receipt, or write them off.</small>
                </div>
                <div class="flex gap-2">
                    <p-dropdown [options]="ranges" [(ngModel)]="days" (onChange)="load()" data-testid="expiry-range"></p-dropdown>
                    <p-button *ngIf="canWriteOff" label="Write off" icon="pi pi-minus-circle" [outlined]="true" routerLink="/portal/pages/inventory/stock-adjustments"></p-button>
                </div>
            </div>

            <div class="flex gap-4 mb-3" *ngIf="report">
                <div data-testid="expiry-expired-total"><strong class="text-red-500">{{ report.expiredCount }}</strong> expired batches · {{ report.expiredValue | number:'1.0-2' }} at cost</div>
                <div *ngIf="days > 0"><strong>{{ report.expiringCount }}</strong> expiring within {{ days }} days · {{ report.expiringValue | number:'1.0-2' }} at cost</div>
            </div>
            <div class="text-red-500 mb-2" *ngIf="error">{{ error }}</div>

            <p-table [value]="report?.rows ?? []" [loading]="loading" [paginator]="(report?.rows?.length ?? 0) > 50" [rows]="50">
                <ng-template pTemplate="header">
                    <tr>
                        <th pSortableColumn="productName">Medicine</th><th>Warehouse</th><th>Batch</th>
                        <th pSortableColumn="expiryDate">Expiry</th><th class="text-right">Quantity</th><th class="text-right">Value at cost</th><th>Received on</th>
                    </tr>
                </ng-template>
                <ng-template pTemplate="body" let-r>
                    <tr [attr.data-testid]="'expiry-row-' + r.batchNumber">
                        <td>{{ r.productName }}<div class="text-secondary text-sm" *ngIf="r.genericName">{{ r.genericName }} {{ r.strength }}</div></td>
                        <td>{{ r.warehouseName }}</td>
                        <td>{{ r.batchNumber || '—' }}</td>
                        <td>
                            {{ r.expiryDate | date:'dd MMM yyyy' }}
                            <p-tag [severity]="r.daysLeft < 0 ? 'danger' : 'warn'" [value]="r.daysLeft < 0 ? 'Expired' : r.daysLeft + ' days'"></p-tag>
                        </td>
                        <td class="text-right">{{ r.quantity | number:'1.0-4' }}</td>
                        <td class="text-right">{{ r.value | number:'1.2-2' }}</td>
                        <td>
                            <a *ngIf="r.grnUuid && canOpenGrn" [routerLink]="['/portal/pages/warehouse/grn', r.grnUuid]">{{ r.grnNumber }}</a>
                            <span *ngIf="!r.grnUuid">—</span>
                            <span *ngIf="r.grnUuid && !canOpenGrn">{{ r.grnNumber }}</span>
                        </td>
                    </tr>
                </ng-template>
                <ng-template pTemplate="emptymessage">
                    <tr><td colspan="7" class="text-center text-secondary">Nothing {{ days > 0 ? 'expired or expiring in this period' : 'expired' }}.</td></tr>
                </ng-template>
            </p-table>
        </div>
    `
})
export class ExpiryStockComponent implements OnInit {
    private readonly http = inject(HttpClient);
    private readonly authService = inject(AuthService);

    // The write-off page needs STOCK_ADJUST and the receipt page one of the GRN permissions: the buttons follow their routes.
    get canWriteOff(): boolean { return this.authService.hasPermission('STOCK_ADJUST'); }
    get canOpenGrn(): boolean {
        return this.authService.hasAnyPermission('GOODS_RECEIVE', 'GRN_APPROVE', 'GRN_FINANCE_APPROVE', 'GRN_QC_CONFIRM');
    }

    readonly ranges = [
        { label: 'Expired only', value: 0 },
        { label: 'Next 30 days', value: 30 },
        { label: 'Next 90 days', value: 90 },
        { label: 'Next 180 days', value: 180 }
    ];
    days = 90;
    report: ExpiryStockReport | null = null;
    loading = false;
    error: string | null = null;

    ngOnInit(): void {
        this.load();
    }

    load(): void {
        this.loading = true;
        this.error = null;
        this.http.get<{ result: ExpiryStockReport }>(`${environment.apiUrl}/pharmacy/expiry-stock`, { params: { days: this.days } }).subscribe({
            next: r => {
                this.report = r.result;
                this.loading = false;
            },
            error: e => {
                this.report = null;
                this.loading = false;
                this.error = e?.error?.message ?? 'The expiry stock could not be loaded.';
            }
        });
    }
}
