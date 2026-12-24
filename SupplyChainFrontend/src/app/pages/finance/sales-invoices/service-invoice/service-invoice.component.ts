import { Component, DestroyRef, ElementRef, HostListener, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router, RouterModule } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { SelectModule } from 'primeng/select';
import { Subject, catchError, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';

import { FLOW } from '../../../../shared/flow';
import { HrmApi, rowsOf } from '../../../hrm/core/hrm.api';
import { Field, cleanBody, formDefaults, formProblem } from '../../../hrm/core/hrm-form.component';
import { Opt, hrmError, money, today } from '../../../hrm/core/hrm.shared';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';
import type { LabelKey } from '../../../../layout/labels/labels.en';

const FIELDS: Field[] = [
  { key: 'invoiceDate', label: 'Invoice date', type: 'date', required: true, def: today() },
  { key: 'dueDate', label: 'Due date', type: 'date', check: (d, v) => d && v['invoiceDate'] && d < v['invoiceDate'] ? 'The due date cannot be before the invoice date.' : null },
  { key: 'currencyCode', label: 'Currency', maxLength: 3, hint: 'Empty uses the organization currency.' },
  { key: 'lines', label: 'Lines', type: 'rows', required: true, def: [{ description: null, quantity: 1, unitPrice: null, taxCode: null }], rows: [
    { key: 'description', label: 'Description', required: true, maxLength: 300 }, { key: 'quantity', label: 'Qty', type: 'number', required: true, min: 0.0001, def: 1 },
    { key: 'unitPrice', label: 'Unit price', type: 'number', required: true, min: 0 }, { key: 'taxCode', label: 'Tax code', maxLength: 20 }
  ] }
];

/**
 * A49 E-13 (A-14, contract §10.9) — an invoice with no sale order and no delivery, for an organization that has no sales module (P2-S).
 * The server creates the normal invoice and posts it the usual way; this page then opens it.
 */
@Component({
  selector: 'app-service-invoice',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule, ButtonModule, SelectModule, LabelPipe, ...FLOW],
  styleUrls: ['../../gl/gl.scss', '../../../hrm/core/hrm.scss'],
  template: `
<sf-page [crumbs]="[('group.sales' | label), ('service.title' | label)]">
  <header class="sf-hdr sf-compact"><div><h1>{{ 'service.title' | label }}</h1><div class="sf-meta">{{ 'service.subtitle' | label }}</div></div></header>
  <div class="sf-body sx">
    <div class="gl-note er" *ngIf="error" role="alert" data-testid="error"><i class="pi pi-exclamation-triangle"></i><div>{{ error }}</div></div>
<section class="sf-card sx-form">
      <label class="w2">{{ 'list.customer' | label }} *<p-select inputId="si-customer" [options]="customers" optionLabel="label" optionValue="value" [(ngModel)]="customerUuid" [filter]="true" filterBy="label" (onFilter)="onCustomerFilter($event.filter)" [placeholder]="'service.choose' | label" appendTo="body" data-testid="customer" [style]="{ width: '100%' }"></p-select></label>
      <label>{{ 'service.date' | label }} *<input class="p-inputtext" type="date" [(ngModel)]="values['invoiceDate']" /></label>
      <label>{{ 'service.due' | label }}<input class="p-inputtext" type="date" [(ngModel)]="values['dueDate']" /></label>
      <label>{{ 'service.currency' | label }}<input class="p-inputtext" maxlength="3" [placeholder]="'service.currencyHint' | label" [(ngModel)]="values['currencyCode']" /></label>
    </section>
    <section class="sf-card p0">
      <table class="sx-lines"><thead><tr><th>{{ 'service.service' | label }} *</th><th class="n">{{ 'service.quantity' | label }} *</th><th class="n">{{ 'service.price' | label }} *</th><th>{{ 'service.taxCode' | label }}</th><th class="n">{{ 'service.amount' | label }}</th><th></th></tr></thead>
        <tbody><tr *ngFor="let l of values['lines']; let i = index">
          <td><input class="p-inputtext" maxlength="300" [placeholder]="'service.serviceHint' | label" [attr.data-line]="i" [attr.aria-label]="'service.service' | label" [(ngModel)]="l.description" /></td><td class="n"><input class="p-inputtext" type="number" min="0" step="any" [attr.aria-label]="'service.quantity' | label" [(ngModel)]="l.quantity" /></td>
          <td class="n"><input class="p-inputtext" type="number" min="0" step="any" [attr.aria-label]="'service.price' | label" [(ngModel)]="l.unitPrice" /></td><td><input class="p-inputtext" maxlength="20" [attr.aria-label]="'service.taxCode' | label" [(ngModel)]="l.taxCode" /></td>
          <td class="n"><strong>{{ (l.quantity || 0) * (l.unitPrice || 0) | number:'1.2-2' }}</strong></td>
          <td class="n"><button type="button" class="sf-ib" tabindex="-1" [attr.aria-label]="'common.remove' | label" (click)="values['lines'].splice(i, 1)"><i class="pi pi-times"></i></button></td>
        </tr></tbody></table>
      <button type="button" class="sx-link sx-add" (click)="addLine()" data-testid="add-line"><i class="pi pi-plus"></i> {{ 'service.add' | label }}</button>
    </section>
  </div>
  <div class="sf-fbar"><span>{{ 'service.totalBeforeTax' | label }} <b class="sx-total" data-testid="total">{{ total }}</b></span>
    <span class="sf-end"><a class="p-button p-button-text" [routerLink]="listRoute">{{ 'common.cancel' | label }}</a><p-button [label]="'service.create' | label" icon="pi pi-check" [loading]="busy" [disabled]="busy" (onClick)="save()" data-testid="save"></p-button></span>
  </div>
</sf-page>`
})
export class ServiceInvoiceComponent implements OnInit {
  private readonly api = inject(HrmApi);
  private readonly router = inject(Router);
  private readonly labels = inject(Labels);
  private readonly host: ElementRef<HTMLElement> = inject(ElementRef);
  private readonly destroyRef = inject(DestroyRef);
  private readonly search$ = new Subject<string>();

  readonly listRoute = '/portal/pages/finance/sales-invoices';
  customers: Opt[] = [];
  customerUuid: string | null = null;
  values = formDefaults(FIELDS);
  busy = false;
  error = '';

  get total(): string {
    return money(((this.values['lines'] ?? []) as any[]).reduce((s, l) => s + Number(l.quantity || 0) * Number(l.unitPrice || 0), 0));
  }

  /**
   * REV49B-10: the customer master (`api/customers`, MODULE_CUSTOMERS + CUSTOMER_VIEW), not `partners` (MODULE_SUPPLIERS), because
   * this page is for an organization with customers and no sales module (P2-S). The list caps at 100 per page, so beyond the
   * first page the picker searches the server (`customers/search`, at most 50) from two typed characters.
   */
  ngOnInit(): void {
    this.api.get<any>('customers', { pageSize: 100 }).subscribe({
      next: r => { this.customers = this.toOpts(rowsOf<any>(r)); },
      error: err => { this.error = hrmError(err, this.labels.get('service.customersFailed')); }
    });
    this.search$.pipe(debounceTime(300), distinctUntilChanged(), switchMap(q => this.api.get<any>('customers/search', { q, limit: 50 }).pipe(catchError(() => of(null)))), takeUntilDestroyed(this.destroyRef)).subscribe({
      next: r => {
        if (r === null) return;
        const found = this.toOpts(rowsOf<any>(r));
        const keep = this.customers.filter(o => o.value === this.customerUuid && !found.some(f => f.value === o.value));
        this.customers = [...keep, ...found];
      }
    });
  }

  onCustomerFilter(term: string | null | undefined): void {
    const q = (term ?? '').trim();
    if (q.length >= 2) this.search$.next(q);
  }

  private toOpts(rows: any[]): Opt[] {
    return rows.filter(c => c.isActive !== false).map(c => ({ label: c.code ? `${c.name} (${c.code})` : c.name, value: c.uuid }));
  }

  @HostListener('document:keydown.f2', ['$event'])
  addLine(event?: Event): void {
    event?.preventDefault();
    const lines = this.values['lines'] as unknown[];
    lines.push({ description: null, quantity: 1, unitPrice: null, taxCode: null });
    setTimeout(() => this.host.nativeElement.querySelector<HTMLInputElement>(`[data-line="${lines.length - 1}"]`)?.focus());
  }

  /** The first thing missing, in the person's language. The lengths are left to formProblem. */
  private problem(): string {
    const say = (key: LabelKey, n = 0) => this.labels.get(key, { n });
    const { invoiceDate, dueDate, lines } = this.values;
    if (!this.customerUuid) return say('service.needCustomer');
    if (!invoiceDate) return say('service.needDate');
    if (dueDate && dueDate < invoiceDate) return say('service.dueEarly');
    if (!lines.length) return say('service.needLine');
    for (const [i, l] of (lines as { description?: string | null; quantity?: number | null; unitPrice?: number | null }[]).entries()) {
      if (!l.description?.trim()) return say('service.needService', i + 1);
      if (!(Number(l.quantity) > 0)) return say('service.needQuantity', i + 1);
      if (l.unitPrice === null || l.unitPrice === undefined || Number(l.unitPrice) < 0) return say('service.needPrice', i + 1);
    }
    return '';
  }

  save(): void {
    this.error = this.problem() || (formProblem(FIELDS, this.values) ?? '');
    if (this.error) return;
    this.busy = true;
    this.api.post<any>('sales-invoices/service', { customerUuid: this.customerUuid, ...cleanBody(FIELDS, this.values) }).subscribe({
      next: inv => { this.busy = false; this.router.navigate([this.listRoute, inv.uuid]); },
      error: err => { this.busy = false; this.error = hrmError(err, this.labels.get('service.failed')); }
    });
  }
}
