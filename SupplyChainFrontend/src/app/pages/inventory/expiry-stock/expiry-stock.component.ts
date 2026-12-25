import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TableModule } from 'primeng/table';
import { AuthService } from '../../service/auth.service';
import { FLOW } from '../../../shared/flow';
import { environment } from '../../../../environments/environment';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { SearchKeyDirective } from '../../../shared/directives/search-key.directive';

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
    imports: [CommonModule, FormsModule, RouterModule, ButtonModule, TableModule, InputTextModule, LabelPipe, SearchKeyDirective, ...FLOW],
    template: `
<sf-page [crumbs]="[('group.items' | label), ('expiry.title' | label)]">
  <div class="sf-body sx">
    <div class="sf-lr-head"><div><h1>{{ 'expiry.title' | label }} <span class="sf-count">{{ shown.length }}</span></h1><div class="sf-sub">{{ 'expiry.subtitle' | label }}</div></div><div class="sx-act"><p-button *ngIf="canWriteOff" [label]="'expiry.writeOff' | label" icon="pi pi-minus-circle" [outlined]="true" routerLink="/portal/pages/inventory/stock-adjustments"></p-button></div></div>
    <div class="sf-card sx-bar"><div class="sf-filters">
      <span class="p-inputwrapper sf-search"><input pInputText smsSearchKey style="width:100%" [placeholder]="'expiry.search' | label" [(ngModel)]="text" /></span>
      <span class="sx-days"><button *ngFor="let r of ranges" type="button" [class.on]="days === r" (click)="days = r; load()" [attr.data-testid]="'expiry-range-' + r">{{ r ? ('expiry.next' | label: { n: r }) : ('expiry.expiredOnly' | label) }}</button></span></div></div>
    <div class="sx-two" *ngIf="report">
      <div class="sf-card sx-sum er" data-testid="expiry-expired-total"><strong>{{ report.expiredCount }}</strong><span>{{ 'expiry.expiredCount' | label }}<small>{{ 'expiry.atCost' | label: { amount: (report.expiredValue | number:'1.0-2')! } }}</small></span></div>
      <div class="sf-card sx-sum wn" *ngIf="days > 0"><strong>{{ report.expiringCount }}</strong><span>{{ 'expiry.soonCount' | label: { n: days } }}<small>{{ 'expiry.atCost' | label: { amount: (report.expiringValue | number:'1.0-2')! } }}</small></span></div>
    </div>
    <div class="sx-red" *ngIf="error">{{ error }}</div>
    <div class="sf-card p0"><p-table [value]="shown" [loading]="loading" [paginator]="shown.length > 50" [rows]="50">
      <ng-template pTemplate="header"><tr><th pSortableColumn="productName">{{ 'stock.item' | label }} <p-sortIcon field="productName"></p-sortIcon></th><th>{{ 'stock.batch' | label }}</th><th pSortableColumn="expiryDate">{{ 'expiry.title' | label }} <p-sortIcon field="expiryDate"></p-sortIcon></th><th>{{ 'expiry.left' | label }}</th><th class="text-right">{{ 'stock.inStock' | label }}</th><th class="text-right">{{ 'expiry.value' | label }}</th><th>{{ 'list.warehouse' | label }}</th><th>{{ 'expiry.cameWith' | label }}</th><th></th></tr></ng-template>
      <ng-template pTemplate="body" let-r><tr [attr.data-testid]="'expiry-row-' + r.batchNumber">
        <td><strong>{{ r.productName }}</strong><div class="sf-mu sf-sm" *ngIf="r.genericName">{{ r.genericName }} {{ r.strength }}</div></td><td class="sf-mono">{{ r.batchNumber || '—' }}</td><td>{{ r.expiryDate | date:'dd MMM yyyy' }}</td>
        <td><span class="sf-pill" [ngClass]="r.daysLeft < 0 ? 'er' : r.daysLeft <= 30 ? 'wn' : ''">{{ left(r.daysLeft) }}</span></td>
        <td class="text-right">{{ r.quantity | number:'1.0-4' }}</td><td class="text-right">{{ r.value | number:'1.2-2' }}</td><td>{{ r.warehouseName }}</td>
        <td><a *ngIf="r.grnUuid && canOpenGrn" class="sf-mono" [routerLink]="['/portal/pages/warehouse/grn', r.grnUuid]">{{ r.grnNumber }}</a><span *ngIf="!r.grnUuid">—</span><span *ngIf="r.grnUuid && !canOpenGrn">{{ r.grnNumber }}</span></td>
        <td class="text-right"><a *ngIf="canWriteOff" class="sx-link" routerLink="/portal/pages/inventory/stock-adjustments">{{ 'expiry.writeOff' | label }}</a></td>
      </tr></ng-template>
      <ng-template pTemplate="emptymessage"><tr><td colspan="9" class="sf-empty">{{ (text ? 'list.noMatch' : days > 0 ? 'expiry.empty' : 'expiry.emptyExpired') | label }}</td></tr></ng-template>
    </p-table></div>
  </div>
</sf-page>
`
})
export class ExpiryStockComponent implements OnInit {
    private readonly labels = inject(Labels);
    private readonly http = inject(HttpClient);
    private readonly authService = inject(AuthService);

    // The write-off page needs STOCK_ADJUST and the receipt page one of the GRN permissions: the buttons follow their routes.
    get canWriteOff(): boolean { return this.authService.hasPermission('STOCK_ADJUST'); }
    get canOpenGrn(): boolean {
        return this.authService.hasAnyPermission('GOODS_RECEIVE', 'GRN_APPROVE', 'GRN_FINANCE_APPROVE', 'GRN_QC_CONFIRM');
    }

    readonly ranges = [0, 30, 90, 180];

    /** How long until it expires, in words. */
    left(days: number): string {
        if (days < 0) return days === -1 ? this.labels.get('expiry.agoOne') : this.labels.get('expiry.ago', { n: -days });
        return days === 0 ? this.labels.get('expiry.today') : days === 1 ? this.labels.get('expiry.oneDay') : this.labels.get('expiry.days', { n: days });
    }
    days = 90;
    text = '';
    get shown(): ExpiryStockRow[] {
        const t = this.text.trim().toLowerCase();
        return (this.report?.rows ?? []).filter(r => !t || [r.productName, r.genericName, r.batchNumber].some(x => x?.toLowerCase().includes(t)));
    }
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
                this.error = e?.error?.message ?? this.labels.get('expiry.failed');
            }
        });
    }
}
