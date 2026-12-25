import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FLOW } from '../../../shared/flow';
import { TableModule } from 'primeng/table';
import { ButtonModule } from 'primeng/button';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import { ReportsService, PoSummaryItem, SpendBySupplierItem } from '../../../services/reports.service';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { ReportDatesComponent } from '../../../shared/report-dates/report-dates.component';
import { toDateOnly } from '../../../shared/date-only';
import { PdfService } from '../../../services/pdf.service';

@Component({
  selector: 'app-po-reports',
  standalone: true,
  imports: [CommonModule, TableModule, ButtonModule, ToastModule, ReportDatesComponent, LabelPipe, ...FLOW],
  templateUrl: './po-reports.component.html',
  providers: [MessageService]
})
export class PoReportsComponent implements OnInit {
  readonly labels = inject(Labels);
  poSummary:  PoSummaryItem[]       = [];
  spendItems: SpendBySupplierItem[] = [];
  isLoadingSummary = true;
  isLoadingSpend   = true;
  dateFrom: Date | null = null;
  dateTo:   Date | null = null;

  constructor(private reports: ReportsService, private msg: MessageService, private pdf: PdfService) {}
  ngOnInit(): void { this.load(); }

  load(): void {
    const filter = {
      dateFrom: this.dateFrom ? this.toIsoDate(this.dateFrom) : undefined,
      dateTo:   this.dateTo   ? this.toIsoDate(this.dateTo)   : undefined
    };
    this.isLoadingSummary = true;
    this.isLoadingSpend   = true;

    this.reports.getPoSummary(filter).subscribe({
      next:  r => { this.isLoadingSummary = false; this.poSummary = r.success ? r.result : []; },
      error: () => { this.isLoadingSummary = false; }
    });
    this.reports.getSpendBySupplier(filter).subscribe({
      next:  r => { this.isLoadingSpend = false; this.spendItems = r.success ? r.result : []; },
      error: () => { this.isLoadingSpend = false; }
    });
  }

  downloadPoSummary(): void {
    this.pdf.downloadTableReport({
      title: this.labels.english('buyRep.byStatus'),
      fileName: 'po-summary',
      columns: [this.labels.english('rep.status'), this.labels.english('rep.orders'), this.labels.english('rep.amount')],
      rows: this.poSummary.map(r => [r.status, r.count, r.totalValue.toFixed(2)]),
      totalsRow: ['TOTAL',
        this.poSummary.reduce((s, r) => s + r.count, 0),
        this.poSummary.reduce((s, r) => s + r.totalValue, 0).toFixed(2)
      ],
      dateFilter: { from: this.dateFrom?.toLocaleDateString('en-GB') ?? '', to: this.dateTo?.toLocaleDateString('en-GB') ?? '' },
      accentColor: [59, 130, 246]
    });
  }

  downloadSpend(): void {
    this.pdf.downloadTableReport({
      title: this.labels.english('buyRep.bySupplier'),
      fileName: 'spend-by-supplier',
      columns: [this.labels.english('rep.supplier'), this.labels.english('rep.orders'), this.labels.english('rep.spent'), this.labels.english('buyRep.lastOrder')],
      rows: this.spendItems.map(r => [
        r.supplierName, r.poCount,
        r.totalSpend.toFixed(2),
        r.latestPoDate ? new Date(r.latestPoDate).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }) : '—'
      ]),
      totalsRow: ['TOTAL', this.spendItems.reduce((s, r) => s + r.poCount, 0), this.spendItems.reduce((s, r) => s + r.totalSpend, 0).toFixed(2), ''],
      dateFilter: { from: this.dateFrom?.toLocaleDateString('en-GB') ?? '', to: this.dateTo?.toLocaleDateString('en-GB') ?? '' },
      accentColor: [59, 130, 246]
    });
  }

  tone(s: string): string { return s === 'CANCELLED' ? 'er' : /PARTIAL|PENDING/.test(s) ? 'wn' : /RECEIVED|CLOSED|INVOICED/.test(s) ? 'ok' : s === 'DRAFT' ? '' : 'in'; }
  get orders(): number { return this.poSummary.reduce((s, r) => s + r.count, 0); }
  get ordersWorth(): number { return this.poSummary.reduce((s, r) => s + r.totalValue, 0); }
  get most(): SpendBySupplierItem | undefined { return this.spendItems[0]; }
  /** Spending against the supplier most was spent with: the list comes biggest first. */
  share(r: SpendBySupplierItem): number { return this.spendItems[0]?.totalSpend ? 100 * r.totalSpend / this.spendItems[0].totalSpend : 0; }

  /** The day picked, not its UTC instant: east of UTC that is the day before. */
  private toIsoDate(d: Date): string {
    return toDateOnly(d);
  }
}
