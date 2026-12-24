import { Component, OnDestroy, computed, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, ParamMap, RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { CalendarModule } from 'primeng/calendar';
import { DropdownModule } from 'primeng/dropdown';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputTextModule } from 'primeng/inputtext';
import { TableLazyLoadEvent, TableModule } from 'primeng/table';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { MessageService } from 'primeng/api';
import { Subscription, catchError, map, of, skip } from 'rxjs';

import {
  POS_FLAGS, POS_ORDER_STATUSES, POS_ROUTE, PosAdminService, PosOrderListItem, PosOrderStatus, PosOrderType, posError, posFlagLabel, posFlagTone
} from '../../../services/pos-admin.service';
import { CustomerService } from '../../../services/customer.service';
import { AuthService } from '../../service/auth.service';
import { FLOW, flowTone } from '../../../shared/flow';
import { storeOptions$ } from '../shift-list/shift-list.component';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { StatusPipe } from '../../../layout/labels/status.pipe';
import { SearchKeyDirective } from '../../../shared/directives/search-key.directive';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { dayEndUtc, dayStartUtc } from '../../../shared/date-only';

interface Option<T = string> { label: string; value: T; }

/** One list row with its flags already resolved (built in load(), not in the template). */
export interface OrderRow extends PosOrderListItem {
  flagPills: { code: string; label: string; tone: string; hint: string }[];
  postingKey: LabelKey;
  postingTone: string;
}

export function orderRow(o: PosOrderListItem): OrderRow {
  const flagPills = (o.flags ?? []).map(code => ({ code, label: posFlagLabel(code), tone: posFlagTone(code), hint: POS_FLAGS[code]?.hint ?? '' }));
  const posted = o.stockPosted && o.financePosted;
  const none = !o.stockPosted && !o.financePosted;
  return {
    ...o, flagPills,
    postingKey: posted ? 'bills.posted' : none ? 'bills.notPosted' : o.stockPosted ? 'bills.stockOnly' : 'bills.financeOnly',
    postingTone: posted ? 'ok' : 'wn'
  };
}

/** A38 FSD §17.7.4 — every POS sale and return with store / terminal / date / customer / status / type / search filters. */
@Component({
  selector: 'app-pos-order-list',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule, ButtonModule, CalendarModule, DropdownModule, IconFieldModule, InputIconModule, InputTextModule,
    TableModule, ToastModule, TooltipModule, LabelPipe, StatusPipe, SearchKeyDirective, ...FLOW
  ],
  template: `
<p-toast></p-toast>

<sf-page [crumbs]="[('group.sales' | label), ((orderType === 'RETURN' ? 'bills.returnsTitle' : 'bills.title') | label)]">
  <div class="sf-body sx">
    <div class="sf-lr-head"><div><h1>{{ (orderType === 'RETURN' ? 'bills.returnsTitle' : 'bills.title') | label }} <span class="sf-count" data-testid="order-count">{{ totalRecords }}</span></h1><div class="sf-sub">{{ (orderType === 'RETURN' ? 'bills.returnsSubtitle' : 'bills.subtitle') | label }}</div></div>
      <div class="sx-act"><p-button icon="pi pi-refresh" [label]="'list.refresh' | label" [text]="true" (onClick)="load()"></p-button></div></div>
    <div class="sf-card sx-bar"><div class="sf-filters">
      <p-iconfield class="sf-search">
        <p-inputicon styleClass="pi pi-search"></p-inputicon>
        <input pInputText smsSearchKey type="text" [(ngModel)]="search" (ngModelChange)="onSearchChange()" [placeholder]="(orderType === 'RETURN' ? 'bills.searchReturn' : 'bills.search') | label"
               data-testid="search" />
      </p-iconfield>
      <span class="sx-days"><button type="button" (click)="setDays(0)" [class.on]="dayPick === 0">{{ 'bills.today' | label }}</button><button type="button" (click)="setDays(1)" [class.on]="dayPick === 1">{{ 'bills.yesterday' | label }}</button><button type="button" (click)="setDays(7)" [class.on]="dayPick === 7">{{ 'bills.week' | label }}</button></span>
      <p-calendar [(ngModel)]="dateRange" selectionMode="range" [readonlyInput]="true" [showIcon]="true" [showButtonBar]="true"
                  dateFormat="dd M yy" [placeholder]="'bills.between' | label" (ngModelChange)="onDateChange()" appendTo="body" data-testid="dates"></p-calendar>
      <p-dropdown [options]="customerOptions" [(ngModel)]="customerUuid" optionLabel="label" optionValue="value" [showClear]="true"
                  [filter]="true" filterBy="label" [placeholder]="'list.allCustomers' | label" (onChange)="applyFilters()" appendTo="body"
                  data-testid="customer-filter"></p-dropdown>
      <button type="button" class="sx-link" (click)="more = !more" data-testid="more">{{ (more ? 'list.less' : 'list.more') | label }}</button><button type="button" class="sx-link" (click)="resetFilters()" data-testid="reset">{{ 'list.clear' | label }}</button>
      </div>
      <div class="sf-filters" *ngIf="more"><p-dropdown [options]="typeOptions" [(ngModel)]="orderType" optionLabel="label" optionValue="value" (onChange)="applyFilters()"
                  appendTo="body" data-testid="type-filter"></p-dropdown><p-dropdown [options]="storeOptions" [(ngModel)]="storeUuid" optionLabel="label" optionValue="value" [showClear]="true"
                  [placeholder]="'bills.allShops' | label" (onChange)="onStoreChange()" appendTo="body" data-testid="store-filter"></p-dropdown><p-dropdown [options]="terminalOptions" [(ngModel)]="terminalUuid" optionLabel="label" optionValue="value" [showClear]="true"
                  [disabled]="!storeUuid" [placeholder]="'bills.allTills' | label" (onChange)="applyFilters()" appendTo="body" data-testid="terminal-filter"></p-dropdown></div>
<span *ngIf="shiftUuid" class="sf-chip on" data-testid="shift-filter">{{ 'bills.oneShift' | label }}
        <i class="pi pi-times" role="button" tabindex="0" [attr.aria-label]="'bills.oneShiftClear' | label" (keydown.enter)="clearShift()" (click)="clearShift()"></i></span>
      <div class="sf-filters sx-chips">
        <button type="button" class="sf-chip" [class.on]="!status" (click)="setStatus('')" data-testid="status-chip-ALL">{{ 'list.all' | label }}</button>
        <button *ngFor="let s of statuses" type="button" class="sf-chip" [class.on]="status === s"
                (click)="setStatus(s)" [attr.data-testid]="'status-chip-' + s">{{ s | status }}</button>
      </div>
    </div>
    <div class="sf-card p0">
      <p-table [value]="orders" [loading]="isLoading" [lazy]="true" [totalRecords]="totalRecords" [rows]="pageSize"
               (onLazyLoad)="onLazyLoad($event)" [paginator]="true" [rowsPerPageOptions]="[25, 50, 100]"
               [tableStyle]="{ 'min-width': '62rem' }" data-testid="order-table">
        <ng-template pTemplate="header"><tr>
          <th>{{ (orderType === 'RETURN' ? 'bills.return' : 'bills.bill') | label }}</th><th>{{ 'bills.when' | label }}</th><th>{{ 'list.customer' | label }}</th><th>{{ 'bills.cashier' | label }}</th><th>{{ 'bills.shop' | label }}</th><th class="text-right">{{ (orderType === 'RETURN' ? 'bills.refund' : 'list.total') | label }}</th>
          <th>{{ 'bills.payment' | label }}</th><th>{{ 'list.status' | label }}</th><th>{{ 'bills.check' | label }}</th>
        </tr></ng-template>
        <ng-template pTemplate="body" let-o><tr data-testid="order-row">
          <td><a class="sf-mono" [routerLink]="[route, 'orders', o.uuid]"><strong>{{ o.orderNumber }}</strong></a>
            <span *ngIf="o.orderType === 'RETURN' && orderType !== 'RETURN'" class="sf-pill vi">{{ 'bills.return' | label }}</span> <span *ngIf="o.orderType === 'EXCHANGE'" class="sf-pill te" data-testid="exchange-pill">{{ 'bills.exchange' | label }}</span></td>
          <td>{{ o.createdAt | date:'dd MMM yyyy' }}<div class="sf-mu sf-sm">{{ o.createdAt | date:'h:mm a' }}</div></td>
          <td>{{ o.customerName }}</td><td>{{ o.cashierName }}</td><td>{{ o.storeName }}<div class="sf-mu sf-sm">{{ o.terminalName }}</div></td>
          <td class="text-right" [class.sx-red]="o.grandTotal < 0"><strong>{{ o.grandTotal | number:'1.2-2' }}</strong></td>
          <td><span class="sf-pill" [ngClass]="o.paymentStatus === 'CREDIT_SALE' ? 'wn' : tone(o.paymentStatus)">{{ o.paymentStatus | status }}</span></td>
          <td><span class="sf-pill" [ngClass]="tone(o.status)" data-testid="status">{{ o.status | status }}</span></td>
          <td data-testid="flags"><span *ngFor="let f of o.flagPills" class="sf-pill" [ngClass]="f.tone" [pTooltip]="flagHint(f)" [attr.data-flag]="f.code">{{ flagName(f) }}</span>
            <span *ngIf="o.postingTone !== 'ok'" class="sf-pill wn" data-testid="posting" [pTooltip]="$any(o.postingKey + 'Hint') | label">{{ o.postingKey | label }}</span>
            <span *ngIf="o.postingTone === 'ok' && !o.flagPills.length" class="sf-mu sf-sm" data-testid="posting" [pTooltip]="'bills.postedHint' | label"><i class="pi pi-check sx-ok" aria-hidden="true"></i> {{ o.postingKey | label }}</span></td>
        </tr></ng-template>
        <ng-template pTemplate="emptymessage"><tr><td colspan="9" class="sf-empty">{{ 'bills.empty' | label }}</td></tr></ng-template>
      </p-table>
    </div>
  </div>
</sf-page>
  `,
  providers: [MessageService]
})
export class PosOrderListComponent implements OnInit, OnDestroy {
  private readonly service = inject(PosAdminService);
  private readonly customers = inject(CustomerService);
  private readonly auth = inject(AuthService);
  private readonly activated = inject(ActivatedRoute);
  private readonly messages = inject(MessageService);

  readonly route = POS_ROUTE;
  readonly statuses = POS_ORDER_STATUSES;
  readonly tone = flowTone;
  private readonly labels = inject(Labels);
  private readonly types = computed<Option<PosOrderType | ''>[]>(() => [
    { label: this.labels.get('bills.typeAll'), value: '' }, { label: this.labels.get('bills.typeSale'), value: 'SALE' },
    { label: this.labels.get('bills.typeReturn'), value: 'RETURN' }, { label: this.labels.get('bills.typeExchange'), value: 'EXCHANGE' }
  ]);
  get typeOptions(): Option<PosOrderType | ''>[] { return this.types(); }

  orders: OrderRow[] = [];
  totalRecords = 0;
  page = 1;
  pageSize = 25;
  isLoading = true;

  more = false;
  dayPick: number | null = null;
  setDays(n: number): void {
    const d = (back: number) => { const x = new Date(); x.setHours(0, 0, 0, 0); x.setDate(x.getDate() - back); return x; };
    this.dayPick = n;
    this.dateRange = n === 7 ? [d(6), d(0)] : [d(n)];
    this.applyFilters();
  }

  flagName(f: OrderRow['flagPills'][number]): string { return f.code in POS_FLAGS ? this.labels.get(`flag.${f.code}` as LabelKey) : f.label; }
  flagHint(f: OrderRow['flagPills'][number]): string { return f.code in POS_FLAGS ? this.labels.get(`flagHint.${f.code}` as LabelKey) : f.hint; }

  /** Bills opens on today. Returns, and a page opened for one shift, customer, store or number, shows every day. */
  private openingDay(params: ParamMap): void {
    const today = this.orderType !== 'RETURN' && !['shift', 'store', 'customer', 'search'].some(k => params.get(k));
    const now = new Date();
    this.dayPick = today ? 0 : null;
    this.dateRange = today ? [now] : null;
  }
  search = '';
  status: PosOrderStatus | '' = '';
  orderType: PosOrderType | '' = '';
  storeUuid: string | null = null;
  terminalUuid: string | null = null;
  customerUuid: string | null = null;
  shiftUuid: string | null = null;
  dateRange: Date[] | null = null;

  storeOptions: Option[] = [];
  terminalOptions: Option[] = [];
  customerOptions: Option[] = [];

  private paramsSub?: Subscription;
  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  ngOnInit(): void {
    const qp = this.activated.snapshot.queryParamMap;
    this.shiftUuid = qp.get('shift');
    this.storeUuid = qp.get('store');
    this.customerUuid = qp.get('customer');
    this.search = qp.get('search') ?? '';   // e.g. from a POS sales invoice: the order number
    this.orderType = this.typeFrom(qp);
    this.openingDay(qp);
    // The menu's Bills and Returns are this page with another type: moving between them keeps the component.
    this.paramsSub = this.activated.queryParamMap?.pipe(skip(1)).subscribe(params => {
      const type = this.typeFrom(params);
      if (type === this.orderType) return;
      this.orderType = type;
      this.openingDay(params);
      this.applyFilters();
    });
    storeOptions$(this.service).subscribe(o => this.storeOptions = o);
    if (this.storeUuid) this.loadTerminals();
    if (this.auth.hasPermission('CUSTOMER_VIEW')) {
      this.customers.getCustomers({ status: 'ACTIVE', page: 1, pageSize: 200 }).pipe(
        map(res => (res.result?.data ?? []).map(c => ({ label: `${c.name} (${c.code})`, value: c.uuid }))),
        catchError(() => of([] as Option[]))
      ).subscribe(o => this.customerOptions = o);
    }
  }

  ngOnDestroy(): void {
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.paramsSub?.unsubscribe();
  }

  private typeFrom(params: ParamMap): PosOrderType | '' {
    return this.typeOptions.find(o => o.value === params.get('type'))?.value ?? '';
  }

  load(): void {
    this.isLoading = true;
    const [from, to] = this.dateRange ?? [];
    this.service.getOrders({
      storeUuid: this.storeUuid, terminalUuid: this.terminalUuid, shiftUuid: this.shiftUuid, customerUuid: this.customerUuid,
      status: this.status, orderType: this.orderType, from: from ? dayStartUtc(from) : null, to: from ? dayEndUtc(to ?? from) : null,
      search: this.search.trim() || null, page: this.page, pageSize: this.pageSize
    }).subscribe({
      next: res => {
        this.isLoading = false;
        this.orders = (res.result?.data ?? []).map(orderRow);
        this.totalRecords = res.result?.totalRecords ?? 0;
      },
      error: err => {
        this.isLoading = false;
        this.orders = [];
        this.totalRecords = 0;
        this.messages.add({ severity: 'error', summary: this.labels.get('list.error'), detail: posError(err, this.labels.get('list.failed')) });
      }
    });
  }

  private loadTerminals(): void {
    this.terminalOptions = [];
    if (!this.storeUuid || !this.auth.hasAnyPermission('POS_TERMINAL_VIEW', 'POS_TERMINAL_MANAGE')) return;
    this.service.getTerminals(this.storeUuid).subscribe({
      next: res => this.terminalOptions = (res.result ?? []).map(t => ({ label: `${t.name} (${t.code})`, value: t.uuid })),
      error: () => this.terminalOptions = []
    });
  }

  onLazyLoad(event: TableLazyLoadEvent): void {
    this.pageSize = event.rows ?? this.pageSize;
    this.page = Math.floor((event.first ?? 0) / this.pageSize) + 1;
    this.load();
  }

  onStoreChange(): void {
    this.terminalUuid = null;
    this.loadTerminals();
    this.applyFilters();
  }

  onSearchChange(): void {
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.applyFilters(), 400);
  }

  onDateChange(): void {
    if (this.dateRange && this.dateRange.length === 2 && !this.dateRange[1]) return;
    this.dayPick = null;
    this.applyFilters();
  }

  applyFilters(): void { this.page = 1; this.load(); }

  setStatus(s: PosOrderStatus | ''): void { this.status = s; this.applyFilters(); }

  clearShift(): void { this.shiftUuid = null; this.applyFilters(); }

  resetFilters(): void {
    this.search = ''; this.status = ''; this.orderType = ''; this.storeUuid = null; this.terminalUuid = null;
    this.customerUuid = null; this.shiftUuid = null; this.dateRange = null; this.dayPick = null; this.terminalOptions = [];
    this.applyFilters();
  }
}
