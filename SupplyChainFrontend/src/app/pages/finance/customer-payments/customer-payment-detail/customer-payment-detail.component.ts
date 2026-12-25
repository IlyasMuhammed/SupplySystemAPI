import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterModule } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';

import {
  CustomerPaymentService, CustomerPaymentDetailModel, CustomerPaymentAllocatedModel, ManualPaymentAllocation
} from '../../../../services/customer-payment.service';
import { SalesInvoiceService, SalesInvoiceListItemModel } from '../../../../services/sales-invoice.service';
import { AuthService } from '../../../service/auth.service';
import { formatCode } from '../../../../shared/format-code';
import { INVOICE_STATUS_SEVERITY, PAYMENT_STATUS_SEVERITY, Severity } from '../../receivables/receivables.shared';
import { PaymentAllocationEditorComponent } from '../payment-allocation-editor/payment-allocation-editor.component';
import { Labels } from '../../../../layout/labels/labels';
import { AllocationAmounts, allocationProblem, toAllocations } from '../payment-allocation-editor/payment-allocation';
import { DocCurrencyPanelComponent } from '../../../../shared/doc-currency/doc-currency-panel.component';
import { FxDifferenceComponent } from '../../../../shared/doc-currency/fx-difference.component';
import { DocCurrencyInfo, cachedDocCurrency, hasBaseAmounts } from '../../../../shared/doc-currency/doc-currency';
import { MoneyPipe } from '../../../../shared/money/money.pipe';
import { FLOW, FlowSection, FlowStage, flowStagesFrom } from '../../../../shared/flow';
import { QboSyncBadgeComponent } from '../../../../shared/components/qbo-sync-badge/qbo-sync-badge.component';
import { OnboardingTemplatesService, errorMessageOf, saveBlob } from '../../../../services/onboarding-templates.service';

@Component({
  selector: 'app-customer-payment-detail',
  standalone: true,
  imports: [
    CommonModule, RouterModule,
    TableModule, ButtonModule, TagModule, TooltipModule, ToastModule,
    PaymentAllocationEditorComponent, DocCurrencyPanelComponent, FxDifferenceComponent, MoneyPipe, QboSyncBadgeComponent,
    ...FLOW
  ],
  templateUrl: './customer-payment-detail.component.html',
  styleUrls: ['./customer-payment-detail.component.scss'],
  providers: [MessageService]
})
export class CustomerPaymentDetailComponent implements OnInit {
  uuid = '';
  payment: CustomerPaymentDetailModel | null = null;

  // ── A35-E-06: currency, rate locked at posting (sale base), realized exchange differences ──
  readonly moneyCode = { display: 'code' } as const;
  private readonly mapCurrency = cachedDocCurrency((p: CustomerPaymentDetailModel) => ({
    currencyId: p.currencyId, currencyCode: p.currencyCode, exchangeRate: p.exchangeRate,
    baseCurrencyId: p.baseCurrencyId, baseCurrencyCode: p.baseCurrencyCode, rateLockedAt: null
  }));
  get currencyInfo(): DocCurrencyInfo | null { return this.mapCurrency(this.payment); }
  /** The amount in the sale base, when the payment is in another currency and its rate is locked. */
  get showAmountBase(): boolean { return hasBaseAmounts(this.currencyInfo) && this.payment?.amountBase != null; }
  get baseCurrencyRef(): string | null { return this.payment?.baseCurrencyId || this.payment?.baseCurrencyCode || null; }
  get hasAllocationFx(): boolean {
    return (this.payment?.allocations ?? []).some(a => a.exchangeDifference !== null && a.exchangeDifference !== undefined);
  }
  isLoading = true;
  notFound = false;

  // What is left of the payment, and the invoices it could still pay.
  openInvoices: SalesInvoiceListItemModel[] = [];
  invoicesFailed = false;
  isLoadingInvoices = false;
  amounts: AllocationAmounts = {};
  isApplying = false;

  constructor(
    private route: ActivatedRoute,
    private paymentService: CustomerPaymentService,
    private invoiceService: SalesInvoiceService,
    public authService: AuthService,
    private messageService: MessageService
  ) {}

  ngOnInit() {
    this.uuid = this.route.snapshot.paramMap.get('uuid') ?? '';
    this.load();
  }

  load() {
    if (!this.uuid) { this.isLoading = false; this.notFound = true; return; }

    this.isLoading = true;

    this.paymentService.getPayment(this.uuid).subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.success && res.result) {
          this.payment = res.result;
          this.notFound = false;
          this.amounts = {};
          if (this.canApply) this.loadOpenInvoices(res.result);
          else this.openInvoices = [];
        } else {
          this.payment = null;
          this.notFound = true;
        }
      },
      error: (err) => {
        this.isLoading = false;
        this.payment = null;
        this.notFound = err?.status === 404;
        if (!this.notFound) {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load the payment.' });
        }
      }
    });
  }

  // ── What this user may do, and what the payment allows ──────────────────────

  private can(code: string): boolean { return this.authService.hasPermission(code); }

  /** Money received and not yet applied to an invoice: the only payment there is anything to apply. */
  get canApply(): boolean {
    return this.payment?.status === 'RECEIVED'
        && this.payment.unallocatedAmount > 0
        && this.can('CUSTOMER_PAYMENT_RECORD');
  }

  /** Choosing invoices means being able to see them; oldest-first needs no list. */
  get canChooseInvoices(): boolean { return this.can('SALES_INVOICE_VIEW'); }

  get canViewInvoices(): boolean { return this.can('SALES_INVOICE_VIEW'); }
  get canViewLedger(): boolean   { return this.can('CUSTOMER_LEDGER_VIEW'); }

  // ── A50 D-25 — the payment receipt PDF (CUSTOMER_PAYMENT_VIEW) ──
  private readonly templates = inject(OnboardingTemplatesService);
  private readonly labels = inject(Labels);
  isDownloadingPdf = false;
  get canDownloadReceipt(): boolean { return !!this.payment && this.can('CUSTOMER_PAYMENT_VIEW'); }

  downloadReceipt(): void {
    const p = this.payment;
    if (!p || this.isDownloadingPdf) return;
    this.isDownloadingPdf = true;
    this.templates.downloadCustomerPaymentPdf(p.uuid || this.uuid).subscribe({
      next: blob => { this.isDownloadingPdf = false; saveBlob(blob, `${p.paymentNumber || this.uuid}.pdf`); },
      error: async err => {
        this.isDownloadingPdf = false;
        this.messageService.add({ severity: 'error', summary: 'No PDF', detail: await errorMessageOf(err, 'The receipt PDF could not be generated.') });
      }
    });
  }

  /** A bounced or reversed payment keeps its allocation rows as history: none of it is applied any more. */
  get isHistoryOnly(): boolean {
    return !!this.payment && this.payment.status !== 'RECEIVED';
  }

  // ── Apply what is left ──────────────────────────────────────────────────────

  private loadOpenInvoices(payment: CustomerPaymentDetailModel) {
    this.openInvoices = [];
    this.invoicesFailed = false;
    if (!this.canChooseInvoices) return;

    this.isLoadingInvoices = true;
    this.invoiceService.getOpenInvoices(payment.partnerId, payment.currencyCode).subscribe({
      next: (open) => {
        this.isLoadingInvoices = false;
        this.openInvoices = open.invoices;
      },
      error: () => {
        this.isLoadingInvoices = false;
        this.invoicesFailed = true;
      }
    });
  }

  get allocations(): ManualPaymentAllocation[] {
    return toAllocations(this.openInvoices, this.amounts);
  }

  get problem(): string | null {
    const problem = allocationProblem(this.openInvoices, this.amounts, this.payment?.unallocatedAmount ?? 0);
    return problem && this.labels.get(problem.key, problem.values);
  }

  get canApplyChosen(): boolean {
    return this.canApply && this.allocations.length > 0 && !this.problem && !this.isApplying;
  }

  /** Oldest invoice first, decided by the server. */
  applyOldestFirst() {
    if (!this.canApply || this.isApplying) return;
    this.apply(undefined);
  }

  applyChosen() {
    if (!this.canApplyChosen) return;
    this.apply(this.allocations);
  }

  private apply(allocations: ManualPaymentAllocation[] | undefined) {
    this.isApplying = true;

    this.paymentService.allocatePayment(this.uuid, allocations).subscribe({
      next: (res) => {
        this.isApplying = false;
        this.messageService.add({ severity: 'success', summary: 'Payment applied', detail: this.describe(res.result) });
        this.load();
      },
      error: (err) => {
        this.isApplying = false;
        this.messageService.add({
          severity: 'error', summary: 'Not applied',
          // The server says why: nothing left, no unpaid invoice in this currency, a balance that has moved.
          detail: err?.error?.message ?? 'The payment could not be applied.'
        });
      }
    });
  }

  private describe(done: CustomerPaymentAllocatedModel | null | undefined): string {
    if (!done) return 'The payment has been applied.';
    const count = done.allocations.length;
    const applied = done.allocations.reduce((sum, a) => sum + a.amount, 0);
    const invoices = `${count} invoice${count === 1 ? '' : 's'}`;
    return `${applied.toFixed(2)} applied to ${invoices}; ${done.unallocatedAmount.toFixed(2)} still on account.`;
  }

  // ── SMS Flow header ─────────────────────────────────────────────────────────

  /** Received → Applying → Fully applied; a bounced or reversed payment ends red. */
  get stages(): FlowStage[] {
    const p = this.payment;
    if (!p) return [];
    if (p.status !== 'RECEIVED') return flowStagesFrom(['Received', this.formatStatus(p.status)], 1, { failed: true });
    const pct = p.amount > 0 ? Math.round((p.allocatedAmount / p.amount) * 100) : 0;
    const current = p.unallocatedAmount > 0 ? 1 : 3;
    return flowStagesFrom(['Received', 'Applying', 'Fully applied'], current, { subs: [null, current === 1 ? `${pct}% applied` : null, null] });
  }

  get sections(): FlowSection[] {
    return this.canApply ? this.applySections : this.plainSections;
  }
  private readonly plainSections: FlowSection[] = [
    { id: 'sec-applied', label: 'Applied to' },
    { id: 'sec-details', label: 'Payment' }
  ];
  private readonly applySections: FlowSection[] = [
    { id: 'sec-applied', label: 'Applied to' },
    { id: 'sec-apply', label: 'Apply what is left' },
    { id: 'sec-details', label: 'Payment' }
  ];

  // ── Display ─────────────────────────────────────────────────────────────────

  getStatusSeverity(status: string): Severity {
    return PAYMENT_STATUS_SEVERITY[status] ?? 'secondary';
  }

  getInvoiceSeverity(status: string): Severity {
    return INVOICE_STATUS_SEVERITY[status] ?? 'secondary';
  }

  formatStatus(code?: string | null): string { return formatCode(code); }
}
