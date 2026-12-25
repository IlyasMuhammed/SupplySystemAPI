import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FLOW } from '../../../shared/flow';
import { TableModule } from 'primeng/table';
import { ButtonModule } from 'primeng/button';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import {
  ReportsService,
  InvoiceAgingItem, InvoiceAgingBucketSummary,
  PaymentSummaryModel, PaymentByMethodItem,
  BudgetUtilizationItem
} from '../../../services/reports.service';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { ReportDatesComponent } from '../../../shared/report-dates/report-dates.component';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { PdfService } from '../../../services/pdf.service';
import { ONLY_APPROVED_INVOICES_PAYABLE } from '../../../services/finance.service';
import { toDateOnly } from '../../../shared/date-only';

@Component({
  selector: 'app-finance-reports',
  standalone: true,
  imports: [CommonModule, TableModule, ButtonModule, ToastModule, ReportDatesComponent, LabelPipe, ...FLOW],
  templateUrl: './finance-reports.component.html',
  providers: [MessageService]
})
export class FinanceReportsComponent implements OnInit {
  readonly labels = inject(Labels);
  agingItems:     InvoiceAgingItem[]          = [];
  agingBuckets:   InvoiceAgingBucketSummary[] = [];
  paymentSummary: PaymentSummaryModel | null  = null;
  budgetItems:    BudgetUtilizationItem[]     = [];

  isLoadingAging   = true;
  isLoadingPayment = true;
  isLoadingBudget  = true;

  dateFrom: Date | null = null;
  dateTo:   Date | null = null;

  constructor(private reports: ReportsService, private msg: MessageService, private pdf: PdfService) {}
  ngOnInit(): void { this.load(); }

  load(): void {
    const filter = {
      dateFrom: this.dateFrom ? this.toIsoDate(this.dateFrom) : undefined,
      dateTo:   this.dateTo   ? this.toIsoDate(this.dateTo)   : undefined
    };
    this.isLoadingAging   = true;
    this.isLoadingPayment = true;
    this.isLoadingBudget  = true;

    this.reports.getInvoiceAging().subscribe({
      next:  r => { this.isLoadingAging = false; if (r.success) { this.agingItems = r.result.items; this.agingBuckets = r.result.buckets; } },
      error: () => { this.isLoadingAging = false; }
    });
    this.reports.getPaymentSummary(filter).subscribe({
      next:  r => { this.isLoadingPayment = false; this.paymentSummary = r.success ? r.result : null; },
      error: () => { this.isLoadingPayment = false; }
    });
    this.reports.getBudgetUtilization(filter).subscribe({
      next:  r => { this.isLoadingBudget = false; this.budgetItems = r.success ? r.result : []; },
      error: () => { this.isLoadingBudget = false; }
    });
  }

  readonly abs = Math.abs;
  get methods(): PaymentByMethodItem[] { return this.paymentSummary?.byMethod ?? this.none; }
  private readonly none: PaymentByMethodItem[] = [];

  /** The group a late invoice is in ("31–60 days", "Current"), in words. */
  late(bucket: string): string {
    if (bucket === 'Current') return this.labels.get('late.notDue');
    if (/^90\+/.test(bucket)) return this.labels.get('late.over90');
    return this.labels.get('late.range', { days: bucket.replace(/\s*days$/, '') });
  }

  /** What was paid, what is still to go through, and what was taken back. */
  paid(p: PaymentSummaryModel): { key: LabelKey; amount: number; count: number }[] {
    return [
      { key: 'late.done', amount: p.totalProcessed, count: p.processedCount },
      { key: 'late.waiting', amount: p.totalPending, count: p.pendingCount },
      { key: 'late.back', amount: p.totalReversed, count: p.reversedCount }
    ];
  }

  downloadAgingPdf(): void {
    this.pdf.downloadTableReport({
      title: this.labels.english('late.title'),
      fileName: 'invoice-aging',
      columns: [this.labels.english('rep.invoice'), this.labels.english('late.theirNumber'), this.labels.english('rep.supplier'), this.labels.english('late.payBy'), this.labels.english('late.total'), this.labels.english('late.left'), this.labels.english('late.paid'), this.labels.english('late.pdfDays'), this.labels.english('late.group')],
      rows: this.agingItems.map(r => [
        r.invoiceNumber, r.supplierInvoiceNo ?? '—', r.supplierName,
        new Date(r.dueDate).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }),
        r.totalAmount.toFixed(2), (r.outstandingAmount ?? 0).toFixed(2), r.paymentStatus, r.daysOverdue, r.agingBucket
      ]),
      // What is aged is what is still owed; invoice totals are not summed (a part-paid one would count twice over).
      totalsRow: ['TOTAL OWED', '', '', '', '', this.agingItems.reduce((s, r) => s + (r.outstandingAmount ?? 0), 0).toFixed(2), '', '', ''],
      // No date filter in the header: the ageing is as of today and ignores the page's From/To.
      subtitle: ONLY_APPROVED_INVOICES_PAYABLE,
      accentColor: [16, 185, 129]
    });
  }

  downloadBudgetPdf(): void {
    this.pdf.downloadTableReport({
      title: this.labels.english('late.budget'),
      fileName: 'budget-utilization',
      columns: [this.labels.english('late.budget'), this.labels.english('late.dept'), this.labels.english('rep.orders'), this.labels.english('late.planned'), this.labels.english('rep.spent'), this.labels.english('rep.difference'), this.labels.english('late.percent')],
      rows: this.budgetItems.map(r => [
        r.budgetCode ?? '—', r.department ?? '—', r.poCount,
        r.estimatedAmount.toFixed(2), r.actualSpend.toFixed(2),
        r.varianceAmount.toFixed(2), r.variancePercent.toFixed(1) + '%'
      ]),
      totalsRow: ['TOTAL', '', this.budgetItems.reduce((s, r) => s + r.poCount, 0), this.budgetItems.reduce((s, r) => s + r.estimatedAmount, 0).toFixed(2), this.budgetItems.reduce((s, r) => s + r.actualSpend, 0).toFixed(2), this.budgetItems.reduce((s, r) => s + r.varianceAmount, 0).toFixed(2), ''],
      dateFilter: { from: this.dateFrom?.toLocaleDateString('en-GB') ?? '', to: this.dateTo?.toLocaleDateString('en-GB') ?? '' },
      accentColor: [16, 185, 129]
    });
  }

  /** The day picked, not its UTC instant: east of UTC, toISOString() of a picked midnight is the day before. */
  private toIsoDate(d: Date): string {
    return toDateOnly(d);
  }
}
