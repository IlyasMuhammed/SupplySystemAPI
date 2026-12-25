import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterModule } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';

import {
  AR_AP_PERMS, AP_ROUTE, ArApService, CashFlowForecast, PAYMENT_RUNS_ROUTE, PaymentSchedule
} from '../../../../services/ar-ap.service';
import { AuthService } from '../../../service/auth.service';
import { FLOW } from '../../../../shared/flow';
import { Say, addDays, arApError, dueText, money, reasonProblem, scheduleTone, today } from '../ar-ap.shared';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';

export type ScheduleView = 'upcoming' | 'discounts' | 'cashflow';

/**
 * A48 C10 / C15 — `/finance/ap/payment-schedules[?view=]`: the approved, unpaid supplier invoices by due date (D-8),
 * the early-payment discount opportunities (pay by the discount date, BR-EP-001), block / unblock a payment with a
 * reason (blocked items stay out of payment runs, BR-PR-002 — AP_EXECUTE) and the weekly payables cash-flow forecast.
 */
@Component({
  selector: 'app-payment-schedules',
  standalone: true,
  imports: [LabelPipe, CommonModule, FormsModule, RouterModule, ButtonModule, DialogModule, InputNumberModule, InputTextModule, TextareaModule, ToastModule, ...FLOW],
  providers: [MessageService],
  styleUrls: ['../../gl/gl.scss', '../ar-ap.scss'],
  template: `
<p-toast></p-toast>
<sf-page [crumbs]="[('group.money' | label), ('schedule.title' | label)]">
  <div class="sf-body sx sx2">
    <div class="sf-lr-head"><div><h1>{{ 'schedule.title' | label }}</h1>
      <div class="sf-sub">{{ 'schedule.subtitle' | label }}</div></div><div class="sx-act">
      <a *ngIf="canPropose" class="p-button" [routerLink]="[runsRoute, 'new']" data-testid="go-run"><i class="pi pi-plus"></i>&nbsp;{{ 'money.newRun' | label }}</a>
      <a class="p-button p-button-text" [routerLink]="apRoute"><i class="pi pi-arrow-left"></i>&nbsp;{{ 'money.goSuppliers' | label }}</a>
      <p-button [label]="'list.refresh' | label" icon="pi pi-refresh" [text]="true" (onClick)="load()" data-testid="refresh"></p-button>
    </div></div>

    <div class="sf-card sx-bar"><div class="sf-filters">
        <button type="button" class="sf-chip" [class.on]="view === 'upcoming'" (click)="setView('upcoming')" data-testid="view-upcoming">{{ 'schedule.toPay' | label }}</button>
        <button type="button" class="sf-chip" [class.on]="view === 'discounts'" (click)="setView('discounts')" data-testid="view-discounts">{{ 'schedule.early' | label }}</button>
        <button type="button" class="sf-chip" [class.on]="view === 'cashflow'" (click)="setView('cashflow')" data-testid="view-cashflow">{{ 'schedule.weeks' | label }}</button>
      <ng-container *ngIf="view === 'upcoming'">
        <label class="sf-mu sf-sm" for="ps-from">{{ 'invoices.from' | label }}</label><input pInputText id="ps-from" type="date" [(ngModel)]="from" (change)="load()" data-testid="from" />
        <label class="sf-mu sf-sm" for="ps-to">{{ 'invoices.to' | label }}</label><input pInputText id="ps-to" type="date" [(ngModel)]="to" (change)="load()" data-testid="to" />
      </ng-container>
      <ng-container *ngIf="view === 'discounts'">
        <label class="sf-mu sf-sm" for="ps-look">{{ 'schedule.within' | label }}</label>
        <p-inputNumber inputId="ps-look" [(ngModel)]="lookAhead" [min]="1" [max]="90" [suffix]="' ' + ('money.days' | label)" (onBlur)="load()" data-testid="look-ahead"></p-inputNumber>
      </ng-container>
      <ng-container *ngIf="view === 'cashflow'">
        <label class="sf-mu sf-sm" for="ps-weeks">{{ 'schedule.howMany' | label }}</label>
        <p-inputNumber inputId="ps-weeks" [(ngModel)]="weeks" [min]="1" [max]="26" (onBlur)="load()" data-testid="weeks"></p-inputNumber>
      </ng-container>
    </div></div>

    <div class="gl-note er" *ngIf="loadError" data-testid="load-error"><i class="pi pi-exclamation-triangle"></i><div>{{ loadError }}</div></div>
    <div class="sf-card sf-empty" *ngIf="loading"><i class="pi pi-spin pi-spinner"></i> {{ 'stock.loading' | label }}</div>

    <ng-container *ngIf="!loading && view !== 'cashflow'">
      <div class="sf-grid sf-tiles" data-testid="totals">
        <div class="sf-tile"><span class="l">{{ 'money.invoices' | label }}</span><span class="v">{{ rows.length }}</span></div>
        <div class="sf-tile"><span class="l">{{ 'invoices.stillToPay' | label }}</span><span class="v">{{ amount(totalRemaining) }}</span></div>
        <div class="sf-tile" *ngIf="view === 'discounts'"><span class="l">{{ 'schedule.canSave' | label }}</span><span class="v">{{ amount(totalDiscount) }}</span></div>
        <div class="sf-tile" *ngIf="view === 'upcoming'"><span class="l">{{ 'money.stopped' | label }}</span><span class="v">{{ blockedCount }}</span></div>
      </div>
      <section class="sf-card p0">
        <div class="gl-scroll">
          <table class="aa-table" style="min-width:58rem" data-testid="schedules">
            <thead><tr><th>{{ 'list.supplier' | label }}</th><th>{{ 'invoices.invoice' | label }}</th><th>{{ 'invoices.due' | label }}</th><th class="gl-num">{{ 'schedule.total' | label }}</th><th class="gl-num">{{ 'invoices.stillToPay' | label }}</th>
              <th>{{ 'schedule.discount' | label }}</th><th>{{ 'schedule.priority' | label }}</th><th>{{ 'list.status' | label }}</th><th style="width:7rem"></th></tr></thead>
            <tbody>
              <tr *ngFor="let s of rows" [class.aa-blocked]="s.paymentBlock" [attr.data-testid]="'sched-' + s.uuid">
                <td>{{ s.vendorName }}</td>
                <td><a class="sf-mono" [routerLink]="['/portal/pages/finance/invoices', s.invoiceUuid]">{{ s.invoiceNumber }}</a>
                  <span class="sf-mu sf-sm" *ngIf="s.supplierInvoiceNo"> · {{ s.supplierInvoiceNo }}</span></td>
                <td class="sf-nowrap">{{ s.dueDate | date:'dd MMM yyyy' }} <span class="aa-mark late" *ngIf="(s.daysUntilDue ?? 0) < 0">{{ due(s.daysUntilDue) }}</span></td>
                <td class="gl-num">{{ amount(s.originalAmount) }} <span class="sf-mu sf-sm">{{ s.currencyCode || '' }}</span></td>
                <td class="gl-num">{{ amount(s.amountRemaining) }}</td>
                <td><span class="aa-mark disc" *ngIf="s.discountAmount">{{ 'schedule.by' | label: { amount: amount(s.discountAmount), date: (s.discountDate | date:'dd MMM')! } }}</span></td>
                <td>{{ labels.word('priority', s.paymentPriority) }}</td>
                <td><span class="sf-pill" [ngClass]="tone(s.paymentBlock ? 'Blocked' : s.status)">{{ stateName(s.paymentBlock ? 'Blocked' : s.status) }}</span>
                  <div class="sf-mu sf-sm" *ngIf="s.paymentBlock && s.blockReason">{{ s.blockReason }}</div>
                  <div class="sf-mu sf-sm" *ngIf="s.reservedByRunNumber" data-testid="in-run">{{ 'schedule.inRun' | label: { number: s.reservedByRunNumber } }}</div>
                  <div class="sf-mu sf-sm" *ngIf="s.paidInRunNumber">{{ 'schedule.paidIn' | label: { number: s.paidInRunNumber } }}</div></td>
                <td><ng-container *ngIf="canExecute">
                  <p-button *ngIf="!s.paymentBlock" [label]="'money.stop' | label" icon="pi pi-lock" [text]="true" size="small" severity="danger" (onClick)="openBlock(s)" [attr.data-testid]="'block-' + s.uuid"></p-button>
                  <p-button *ngIf="s.paymentBlock" [label]="'money.allow' | label" icon="pi pi-lock-open" [text]="true" size="small" [disabled]="busy" (onClick)="unblock(s)" [attr.data-testid]="'unblock-' + s.uuid"></p-button>
                </ng-container></td>
              </tr>
              <tr *ngIf="!rows.length"><td colspan="9" class="sf-empty" data-testid="empty">{{ (view === 'discounts' ? 'schedule.noDiscount' : 'schedule.nothing') | label }}</td></tr>
            </tbody>
          </table>
        </div>
      </section>
    </ng-container>

    <section class="sf-card" *ngIf="!loading && view === 'cashflow' && forecast as f" data-testid="cashflow">
      <div class="sf-ch"><h2>{{ 'schedule.byWeek' | label }}</h2><span class="sf-end sf-mu sf-sm" data-testid="cashflow-total">{{ amount(f.totalDue) }} {{ f.baseCurrencyCode || '' }}
        <ng-container *ngIf="f.overdueAmount"> · {{ 'schedule.alreadyLate' | label: { amount: amount(f.overdueAmount), n: f.overdueCount } }}</ng-container>
        <ng-container *ngIf="f.laterAmount"> · {{ 'schedule.later' | label: { amount: amount(f.laterAmount) } }}</ng-container>
        <ng-container *ngIf="f.totalDiscountAvailable"> · {{ 'schedule.saved' | label: { amount: amount(f.totalDiscountAvailable) } }}</ng-container></span></div>
      <div class="aa-bars">
        <div class="aa-bar-row" *ngFor="let w of f.weekRows" [attr.data-testid]="'week-' + w.weekStart">
          <span>{{ w.weekStart | date:'dd MMM' }} – {{ w.weekEnd | date:'dd MMM' }}</span>
          <span class="aa-bar-track"><span class="aa-bar" [style.display]="'block'" [style.width.%]="barWidth(w.dueAmount)"></span></span>
          <span class="gl-num">{{ amount(w.dueAmount) }} <span class="sf-mu sf-sm">({{ w.itemCount }}<ng-container *ngIf="w.blockedAmount">, {{ 'schedule.stoppedAmount' | label: { amount: amount(w.blockedAmount) } }}</ng-container>)</span></span>
        </div>
        <div class="sf-empty" *ngIf="!f.weekRows.length">{{ 'schedule.noWeeks' | label }}</div>
      </div>
    </section>
  </div>
</sf-page>

<p-dialog [(visible)]="blockOpen" [modal]="true" [header]="'schedule.stopTitle' | label" [style]="{ width: '28rem', maxWidth: '96vw' }" styleClass="sdlg">
  <div class="aa-dlg-body">
    <div class="sf-mu" *ngIf="blocking">{{ blocking.invoiceNumber }} · {{ blocking.vendorName }} · {{ amount(blocking.amountRemaining) }}</div>
    <div class="sf-fld"><label for="ps-reason" class="sf-req">{{ 'list.reason' | label }}</label><textarea pTextarea id="ps-reason" rows="3" [(ngModel)]="reason" maxlength="200" data-testid="reason"></textarea></div>
    <div class="gl-note er" *ngIf="dialogError" data-testid="dialog-error"><i class="pi pi-exclamation-triangle"></i><div>{{ dialogError }}</div></div>
  </div>
  <ng-template pTemplate="footer">
    <p-button [label]="'common.cancel' | label" [text]="true" severity="secondary" (onClick)="blockOpen = false"></p-button>
    <p-button [label]="'money.stop' | label" severity="danger" [disabled]="busy" [loading]="busy" (onClick)="block()" data-testid="confirm-block"></p-button>
  </ng-template>
</p-dialog>`,
  styles: [`.sf-nowrap { white-space: nowrap; }`]
})
export class PaymentSchedulesComponent implements OnInit {
  readonly labels = inject(Labels);
  /** Messages in the reader's language. */
  private readonly say: Say = (key, values) => this.labels.get(key, values);
  private readonly api = inject(ArApService);
  private readonly auth = inject(AuthService);
  private readonly messages = inject(MessageService);
  private readonly route = inject(ActivatedRoute, { optional: true });

  readonly apRoute = AP_ROUTE;
  readonly runsRoute = PAYMENT_RUNS_ROUTE;

  view: ScheduleView = 'upcoming';
  from = today();
  to = addDays(today(), 30);
  lookAhead = 7;
  weeks = 8;

  rows: PaymentSchedule[] = [];
  forecast: CashFlowForecast | null = null;
  loading = false;
  loadError = '';

  blockOpen = false;
  blocking: PaymentSchedule | null = null;
  reason = '';
  dialogError = '';
  busy = false;

  get canExecute(): boolean { return this.auth.hasPermission(AR_AP_PERMS.AP_EXECUTE); }
  get canPropose(): boolean { return this.auth.hasPermission(AR_AP_PERMS.PAYMENT_RUN_PROPOSE); }
  get totalRemaining(): number { return this.rows.reduce((s, r) => s + Number(r.amountRemaining || 0), 0); }
  get totalDiscount(): number { return this.rows.reduce((s, r) => s + Number(r.discountAmount || 0), 0); }
  get blockedCount(): number { return this.rows.filter(r => r.paymentBlock).length; }

  ngOnInit(): void {
    const v = this.route?.snapshot?.queryParamMap?.get('view');
    if (v === 'discounts' || v === 'cashflow') this.view = v;
    this.load();
  }

  setView(v: ScheduleView): void { if (this.view !== v) { this.view = v; this.load(); } }

  private seq = 0;

  load(): void {
    const seq = ++this.seq;
    this.loading = true;
    this.loadError = '';
    const fail = (err: unknown) => { if (seq !== this.seq) return; this.loading = false; this.rows = []; this.forecast = null; this.loadError = arApError(err, this.labels.get('list.failed')); };
    if (this.view === 'cashflow') {
      this.api.getCashFlow(today(), this.weeks || 8).subscribe({ next: f => { if (seq !== this.seq) return; this.loading = false; this.forecast = f; }, error: fail });
      return;
    }
    const call = this.view === 'discounts' ? this.api.getDiscountOpportunities(today(), this.lookAhead || 7) : this.api.getUpcomingPayments(this.from || null, this.to || null);
    const key = (s: PaymentSchedule) => (this.view === 'discounts' ? s.discountDate ?? s.dueDate : s.dueDate) ?? '';
    call.subscribe({
      next: list => { if (seq !== this.seq) return; this.loading = false; this.rows = [...list].sort((a, b) => key(a).localeCompare(key(b))); },
      error: fail
    });
  }

  openBlock(s: PaymentSchedule): void { this.blocking = s; this.reason = ''; this.dialogError = ''; this.blockOpen = true; }

  block(): void {
    const s = this.blocking;
    if (!s) return;
    this.dialogError = reasonProblem(this.reason, undefined, this.say) ?? '';
    if (this.dialogError) return;
    this.busy = true;
    this.api.blockSchedule(s.uuid, this.reason.trim()).subscribe({
      next: () => { this.busy = false; this.blockOpen = false; this.toast('success', this.labels.get('schedule.nowStopped', { name: s.invoiceNumber })); this.load(); },
      error: err => { this.busy = false; this.dialogError = arApError(err, this.labels.get('money.notDone')); }
    });
  }

  unblock(s: PaymentSchedule): void {
    this.busy = true;
    this.api.unblockSchedule(s.uuid).subscribe({
      next: () => { this.busy = false; this.toast('success', this.labels.get('schedule.nowAllowed', { name: s.invoiceNumber })); this.load(); },
      error: err => { this.busy = false; this.toast('error', arApError(err, this.labels.get('money.notDone'))); }
    });
  }

  barWidth(n: number): number {
    const max = Math.max(...(this.forecast?.weekRows ?? []).map(w => Number(w.dueAmount || 0)), 0);
    return max > 0 ? Math.max(1, Math.round((Number(n || 0) / max) * 100)) : 0;
  }

  stateName(s: string): string { return this.labels.word('scheduleState', s); }
  due(d: number | null | undefined): string { return dueText(d, this.say); }
  tone(s: string | null | undefined): string { return scheduleTone(s); }
  amount(n: number | null | undefined): string { return money(n); }

  private toast(severity: 'success' | 'error', detail: string): void {
    this.messages.add({ severity, summary: severity === 'success' ? 'Done' : 'Error', detail, life: severity === 'error' ? 8000 : 3000 });
  }
}
