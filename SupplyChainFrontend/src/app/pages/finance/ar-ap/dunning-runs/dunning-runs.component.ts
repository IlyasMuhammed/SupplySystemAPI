import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { ToastModule } from 'primeng/toast';
import { ConfirmationService, MessageService } from 'primeng/api';
import { catchError, of } from 'rxjs';

import {
  AR_AP_PERMS, ArApService, CREDIT_READ, CREDIT_ROUTE, DUNNING_PROCEDURES_ROUTE, DunningRunDetail, DunningRunItem, DunningRunSummary
} from '../../../../services/ar-ap.service';
import { AuthService } from '../../../service/auth.service';
import { FLOW, flowStagesFrom } from '../../../../shared/flow';
import { Say, arApError, money, reasonProblem, runTone, today } from '../ar-ap.shared';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';

/** REV-10 — DunningService.StuckAfter. */
export const STUCK_AFTER_MS = 15 * 60 * 1000;

/**
 * A48 C5, task 580 — `/finance/ar/dunning/runs`: preview a run for a date (a Draft run with the customers due a notice,
 * their next level, overdue amount and action), execute it (emails sent, charges raised, holds placed — BR-DN-*),
 * then the results per customer. Below, the run history; a completed run is read-only (BR-DN-008) and only one run a
 * day is allowed (BR-DN-010, the server's refusal is shown). Preview / execute need DUNNING_EXECUTE.
 */
@Component({
  selector: 'app-dunning-runs',
  standalone: true,
  imports: [LabelPipe, CommonModule, FormsModule, RouterModule, ButtonModule, ConfirmDialogModule, DialogModule, InputTextModule, TextareaModule, ToastModule, ...FLOW],
  providers: [MessageService, ConfirmationService],
  styleUrls: ['../../gl/gl.scss', '../ar-ap.scss'],
  template: `
<p-toast></p-toast>
<p-confirmDialog key="dun" [style]="{ width: '30rem', maxWidth: '96vw' }"></p-confirmDialog>
<sf-page [crumbs]="[('group.money' | label), ('remind.title' | label), run?.runNumber]">
  <div class="sf-body sx sx2">
    <div class="sf-lr-head"><div><h1>{{ 'remind.title' | label }}</h1>
      <div class="sf-sub">{{ 'remind.subtitle' | label }}</div></div><div class="sx-act">
      <p-button *ngIf="canExecute && (!run || run.status !== 'Draft')" [label]="'remind.see' | label" icon="pi pi-eye" [disabled]="busy" [loading]="previewing" (onClick)="preview()" data-testid="preview"></p-button>
      <p-button *ngIf="canExecute && run?.status === 'Draft'" [label]="'remind.send' | label" icon="pi pi-send" [disabled]="busy || !pendingCount" [loading]="executing"
      (onClick)="confirmExecute()" data-testid="execute"></p-button>
      <p-button *ngIf="run" [label]="'money.close' | label" icon="pi pi-times" [text]="true" (onClick)="run = null" data-testid="close-run"></p-button>
      <p-button *ngIf="canExecute && stuck" [label]="'remind.rest' | label" icon="pi pi-replay" [disabled]="busy" [loading]="executing" (onClick)="confirmExecute()" data-testid="resume"></p-button>
      <ng-container *ngIf="canExecute && (run?.status === 'Draft' || stuck)">
      <p-button [label]="'remind.dont' | label" icon="pi pi-ban" severity="danger" [text]="true" [disabled]="busy" (onClick)="confirmCancel()" data-testid="cancel-run"></p-button>
      </ng-container>
      <a class="p-button p-button-text" [routerLink]="proceduresRoute"><i class="pi pi-cog"></i>&nbsp;{{ 'remind.rules' | label }}</a>
    </div></div>
    <div class="gl-note er" *ngIf="error" data-testid="error"><i class="pi pi-exclamation-triangle"></i><div>{{ error }}</div></div>

    <section class="sf-card" *ngIf="canExecute && !run">
      <div class="sf-fields"><div class="sf-fld"><label for="dr-asof">{{ 'remind.lateOn' | label }}</label>
        <input pInputText id="dr-asof" type="date" [(ngModel)]="asOfDate" data-testid="as-of" /></div></div>
    </section>

    <ng-container *ngIf="run as r">
      <header class="sf-hdr sf-compact">
        <div class="sf-t"><div><div class="sf-kicker">{{ 'money.reminders' | label }}<ng-container *ngIf="r.asOfDate"> · {{ 'remind.asOf' | label: { date: (r.asOfDate | date:'dd MMM yyyy')! } }}</ng-container></div>
          <h1><span class="sf-mono">{{ r.runNumber || (r.runDate | date:'dd MMM yyyy') }}</span> <span class="sf-pill" [ngClass]="tone(r.status)" data-testid="run-status">{{ stateName(r.status) }}</span></h1></div></div>
        <sf-stages [stages]="stages"></sf-stages>
      </header>
      <div class="sf-grid sf-tiles" data-testid="run-totals">
        <div class="sf-tile"><span class="l">{{ 'money.customers' | label }}</span><span class="v">{{ r.totalCustomers }}</span></div>
        <div class="sf-tile"><span class="l">{{ 'remind.amount' | label }}</span><span class="v">{{ amount(r.totalAmount) }}</span></div>
        <div class="sf-tile"><span class="l">{{ 'remind.sent' | label }}</span><span class="v">{{ r.itemsSent }}</span><span class="s">{{ 'remind.leftOut' | label: { n: r.itemsSkipped } }}<ng-container *ngIf="r.itemsFailed"> · {{ 'money.failedN' | label: { n: r.itemsFailed } }}</ng-container></span></div>
        <div class="sf-tile" *ngIf="r.autoResetCount"><span class="l">{{ 'remind.again' | label }}</span><span class="v">{{ r.autoResetCount }}</span><span class="s">{{ 'remind.paidSince' | label }}</span></div>
      </div>
      <div class="gl-note wn" *ngIf="stuck" data-testid="stuck-note"><i class="pi pi-exclamation-triangle"></i>
        <div>{{ 'remind.stuck' | label: { date: (r.executedAt | date:'dd MMM yyyy, HH:mm')! } }}</div></div>
      <div class="gl-note" *ngIf="r.status === 'Draft'" data-testid="draft-note"><i class="pi pi-info-circle"></i>
        <div>{{ 'remind.notYet' | label }}</div></div>
      <section class="sf-card p0">
        <div class="gl-scroll">
          <table class="aa-table" style="min-width:52rem" data-testid="run-items">
            <thead><tr><th>{{ 'list.customer' | label }}</th><th>{{ 'money.reminder' | label }}</th><th class="gl-num">{{ 'remind.amount' | label }}</th><th class="gl-num">{{ 'money.invoices' | label }}</th><th>{{ 'remind.oldest' | label }}</th><th>{{ 'list.how' | label }}</th><th class="gl-num">{{ 'money.extraCharge' | label }}</th><th>{{ 'list.status' | label }}</th><th></th></tr></thead>
            <tbody>
              <tr *ngFor="let i of r.items" [attr.data-testid]="'item-' + i.uuid">
                <td><a *ngIf="canCredit; else nm" [routerLink]="[creditRoute, i.customerUuid]">{{ i.customerName }}</a><ng-template #nm>{{ i.customerName }}</ng-template>
                  <div class="sf-mu sf-sm" *ngIf="i.currencySummary || i.procedureCode">{{ i.procedureCode || '' }}<ng-container *ngIf="i.currencySummary"> · {{ i.currencySummary }}</ng-container></div></td>
                <td><b>{{ ordinal(i.dunningLevel) }}</b><span class="sf-mu sf-sm" *ngIf="i.previousLevel"> {{ 'remind.after' | label: { name: ordinal(i.previousLevel) } }}</span></td>
                <td class="gl-num">{{ amount(i.overdueAmount) }}</td>
                <td class="gl-num">{{ i.openItemCount }}</td>
                <td>{{ i.oldestDueDate ? (i.oldestDueDate | date:'dd MMM yyyy') : '' }}</td>
                <td>{{ labels.word('reminderHow', i.actionType) }}<span class="sf-mu sf-sm" *ngIf="i.sentTo"> · {{ i.sentTo }}</span></td>
                <td class="gl-num">{{ i.chargeAmount ? amount(i.chargeAmount) : '' }}<span class="sf-mu sf-sm" *ngIf="i.chargeDocumentNumber"> · {{ i.chargeDocumentNumber }}</span></td>
                <td><span class="sf-pill" [ngClass]="tone(i.status)">{{ stateName(i.status) }}</span><span class="sf-mu sf-sm" *ngIf="i.skipReason"> {{ i.skipReason }}</span>
                  <span class="aa-bad sf-sm" *ngIf="i.failureReason"> {{ i.failureReason }}</span></td>
                <td><p-button *ngIf="canExecute && r.status === 'Draft' && i.status === 'Pending'" [label]="'remind.leave' | label" [text]="true" size="small" [disabled]="busy"
                              (onClick)="openSkip(i)" [attr.data-testid]="'skip-' + i.uuid"></p-button></td>
              </tr>
              <tr *ngIf="!r.items.length"><td colspan="9" class="sf-empty" data-testid="no-items">{{ 'remind.nobody' | label }}</td></tr>
            </tbody>
          </table>
        </div>
      </section>
    </ng-container>

    <section class="sf-card p0" data-testid="history">
      <div class="sf-ch sf-pad"><h2>{{ 'remind.before' | label }} <span class="sf-count">{{ runs.length }}</span></h2></div>
      <div class="gl-scroll">
        <table class="aa-table" style="min-width:44rem">
          <thead><tr><th>{{ 'ledger.number' | label }}</th><th>{{ 'invoices.date' | label }}</th><th>{{ 'list.status' | label }}</th><th class="gl-num">{{ 'money.customers' | label }}</th><th class="gl-num">{{ 'remind.amount' | label }}</th><th class="gl-num">{{ 'remind.sent' | label }}</th><th>{{ 'money.by' | label }}</th></tr></thead>
          <tbody>
            <tr *ngFor="let h of runs" class="aa-click" (click)="openRun(h)" [attr.data-testid]="'run-' + h.uuid">
              <td class="sf-mono">{{ h.runNumber || '—' }}</td><td>{{ h.runDate | date:'dd MMM yyyy' }}</td>
              <td><span class="sf-pill" [ngClass]="tone(h.status)">{{ stateName(h.status) }}</span></td>
              <td class="gl-num">{{ h.totalCustomers }}</td><td class="gl-num">{{ amount(h.totalAmount) }}</td><td class="gl-num">{{ h.itemsSent }}</td>
              <td>{{ h.executedByName || '' }}</td>
            </tr>
            <tr *ngIf="!runs.length"><td colspan="7" class="sf-empty" data-testid="history-empty">{{ 'remind.none' | label }}</td></tr>
          </tbody>
        </table>
      </div>
      <div class="aa-actions sf-pad" *ngIf="runsTotal > runs.length"><p-button [label]="'remind.more' | label" [text]="true" size="small" (onClick)="loadHistory(runsPage + 1)" data-testid="more"></p-button></div>
    </section>
  </div>
</sf-page>

<p-dialog [visible]="skipping !== null" (visibleChange)="$event ? null : skipping = null" [modal]="true" [header]="'remind.leaveTitle' | label" [style]="{ width: '28rem', maxWidth: '96vw' }" styleClass="sdlg">
  <div class="aa-dlg-body">
    <div class="sf-mu" *ngIf="skipping">{{ 'remind.leaveText' | label: { name: skipping.customerName, n: skipping.dunningLevel, amount: amount(skipping.overdueAmount) } }}</div>
    <div class="sf-fld"><label for="dr-reason" class="sf-req">{{ 'list.reason' | label }}</label><textarea pTextarea id="dr-reason" rows="3" [(ngModel)]="reason" maxlength="200" data-testid="reason"></textarea></div>
    <div class="gl-note er" *ngIf="dialogError" data-testid="dialog-error"><i class="pi pi-exclamation-triangle"></i><div>{{ dialogError }}</div></div>
  </div>
  <ng-template pTemplate="footer">
    <p-button [label]="'money.back' | label" [text]="true" severity="secondary" (onClick)="skipping = null"></p-button>
    <p-button [label]="'remind.leave' | label" [disabled]="busy" [loading]="busy" (onClick)="skip()" data-testid="confirm-skip"></p-button>
  </ng-template>
</p-dialog>`
})
export class DunningRunsComponent implements OnInit {
  readonly labels = inject(Labels);
  /** Messages in the reader's language. */
  private readonly say: Say = (key, values) => this.labels.get(key, values);
  private readonly api = inject(ArApService);
  private readonly auth = inject(AuthService);
  private readonly confirm = inject(ConfirmationService);
  private readonly messages = inject(MessageService);

  readonly proceduresRoute = DUNNING_PROCEDURES_ROUTE;
  readonly creditRoute = CREDIT_ROUTE;

  asOfDate = today();
  run: DunningRunDetail | null = null;
  runs: DunningRunSummary[] = [];
  runsTotal = 0;
  runsPage = 1;
  error = '';
  previewing = false;
  executing = false;
  acting = false;
  skipping: DunningRunItem | null = null;
  reason = '';
  dialogError = '';

  get busy(): boolean { return this.previewing || this.executing || this.acting; }
  get canExecute(): boolean { return this.auth.hasPermission(AR_AP_PERMS.DUNNING_EXECUTE); }
  get canCredit(): boolean { return this.auth.hasAnyPermission(...CREDIT_READ); }
  /** REV-10 — a run left Processing for 15 minutes or more can be resumed (execute) or cancelled. */
  get stuck(): boolean {
    const r = this.run;
    if (r?.status !== 'Processing') return false;
    const since = Date.parse(r.executedAt ?? r.createdAt ?? '');
    return isFinite(since) && Date.now() - since >= STUCK_AFTER_MS;
  }

  get pendingCount(): number { return (this.run?.items ?? []).filter(i => i.status === 'Pending').length; }

  stateName(s: string): string { return this.labels.word('reminderState', s); }
  ordinal(n: number): string { return this.labels.word('remindOrder', String(n)); }

  get stages() {
    const s = this.run?.status;
    const idx = s === 'Draft' ? 0 : s === 'Processing' ? 1 : s === 'Completed' ? 3 : 1;
    return flowStagesFrom([this.labels.get('remind.look'), this.labels.get('remind.doSend'), this.labels.get('remind.done')], idx, { failed: s === 'Cancelled' });
  }

  ngOnInit(): void { this.loadHistory(); }

  loadHistory(page = 1): void {
    this.api.getDunningRuns(page).pipe(catchError(() => of(null))).subscribe(r => {
      if (!r) return;
      const rows = [...r.data].sort((a, b) => (b.runDate ?? '').localeCompare(a.runDate ?? ''));
      this.runs = page === 1 ? rows : [...this.runs, ...rows];
      this.runsTotal = r.totalRecords;
      this.runsPage = page;
    });
  }

  openSkip(i: DunningRunItem): void { this.skipping = i; this.reason = ''; this.dialogError = ''; }

  skip(): void {
    const i = this.skipping;
    if (!i || !this.run) return;
    this.dialogError = reasonProblem(this.reason, undefined, this.say) ?? '';
    if (this.dialogError) return;
    this.acting = true;
    this.api.skipDunningItem(this.run.uuid, i.uuid, this.reason.trim()).subscribe({
      next: r => { this.acting = false; this.skipping = null; this.run = r; },
      error: err => { this.acting = false; this.dialogError = arApError(err, this.labels.get('money.notDone')); }
    });
  }

  confirmCancel(): void {
    const r = this.run;
    if (!r) return;
    this.confirm.confirm({
      key: 'dun', header: this.labels.get('remind.dontTitle'), icon: 'pi pi-ban', acceptLabel: this.labels.get('remind.dont'), rejectLabel: this.labels.get('money.back'), acceptButtonStyleClass: 'p-button-danger',
      message: this.labels.get('remind.dontText'),
      accept: () => {
        this.acting = true;
        this.api.cancelDunningRun(r.uuid).subscribe({
          next: x => { this.acting = false; this.run = x; this.loadHistory(); },
          error: err => { this.acting = false; this.error = arApError(err, this.labels.get('money.notDone')); }
        });
      }
    });
  }

  preview(): void {
    if (!this.asOfDate) { this.error = this.labels.get('remind.needDate'); return; }
    this.previewing = true;
    this.error = '';
    this.api.previewDunningRun(this.asOfDate).subscribe({
      next: r => { this.previewing = false; this.run = r; this.loadHistory(); },
      error: err => { this.previewing = false; this.error = arApError(err, this.labels.get('money.notDone')); }
    });
  }

  confirmExecute(): void {
    const r = this.run;
    if (!r) return;
    this.confirm.confirm({
      key: 'dun', header: this.labels.get('remind.sendTitle'), icon: 'pi pi-send', acceptLabel: this.labels.get('remind.send'), rejectLabel: this.labels.get('common.cancel'),
      message: this.labels.get(this.pendingCount === 1 ? 'remind.sendOne' : 'remind.sendMany', { n: this.pendingCount, amount: money(r.totalAmount) }),
      accept: () => this.execute()
    });
  }

  execute(): void {
    if (!this.run) return;
    this.executing = true;
    this.error = '';
    this.api.executeDunningRun(this.run.uuid).subscribe({
      next: r => {
        this.executing = false;
        this.run = r;
        this.messages.add({ severity: 'success', summary: this.labels.get('remind.done'), detail: this.labels.get('remind.result', { sent: r.itemsSent, left: r.itemsSkipped, failed: r.itemsFailed }), life: 4000 });
        this.loadHistory();
      },
      error: err => { this.executing = false; this.error = arApError(err, this.labels.get('money.notDone')); }
    });
  }

  openRun(h: DunningRunSummary): void {
    this.error = '';
    this.api.getDunningRun(h.uuid).subscribe({
      next: r => this.run = r,
      error: err => this.error = arApError(err, this.labels.get('list.failed'))
    });
  }

  tone(s: string | null | undefined): string { return runTone(s); }
  amount(n: number | null | undefined): string { return money(n); }
}
