import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FLOW } from '../../../shared/flow';
import { TableModule } from 'primeng/table';
import { ButtonModule } from 'primeng/button';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import { ReportsService, SupplierPerformanceItem } from '../../../services/reports.service';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { ReportDatesComponent } from '../../../shared/report-dates/report-dates.component';
import { toDateOnly } from '../../../shared/date-only';
import { PdfService } from '../../../services/pdf.service';

@Component({
  selector: 'app-supplier-performance',
  standalone: true,
  imports: [CommonModule, TableModule, ButtonModule, ToastModule, ReportDatesComponent, LabelPipe, ...FLOW],
  templateUrl: './supplier-performance.component.html',
  providers: [MessageService]
})
export class SupplierPerformanceComponent implements OnInit {
  readonly labels = inject(Labels);
  items: SupplierPerformanceItem[] = [];
  isLoading = true;
  dateFrom: Date | null = null;
  dateTo:   Date | null = null;

  constructor(private reports: ReportsService, private msg: MessageService, private pdf: PdfService) {}
  ngOnInit(): void { this.load(); }

  load(): void {
    this.isLoading = true;
    this.reports.getSupplierPerformance({
      dateFrom: this.dateFrom ? this.toIsoDate(this.dateFrom) : undefined,
      dateTo:   this.dateTo   ? this.toIsoDate(this.dateTo)   : undefined
    }).subscribe({
      next:  r => { this.isLoading = false; this.items = r.success ? r.result : []; },
      error: () => { this.isLoading = false; this.msg.add({ severity: 'error', summary: this.labels.get('rep.error'), detail: this.labels.get('rep.loadFailed') }); }
    });
  }

  downloadPdf(): void {
    this.pdf.downloadTableReport({
      title: 'Supplier Performance',
      fileName: 'supplier-performance',
      columns: [this.labels.english('rep.supplier'), this.labels.english('rep.orders'), this.labels.english('perf.spent'), this.labels.english('perf.onTime'), this.labels.english('perf.good'), this.labels.english('perf.deliveries'), this.labels.english('perf.refused')],
      rows: this.items.map(r => [
        r.supplierName, r.poCount, r.totalSpend.toFixed(2),
        r.onTimeDeliveryRate.toFixed(1) + '%',
        r.qualityScore.toFixed(1) + '%',
        r.grnCount, r.rejectedGrnCount
      ]),
      dateFilter: { from: this.dateFrom?.toLocaleDateString('en-GB') ?? '', to: this.dateTo?.toLocaleDateString('en-GB') ?? '' },
      accentColor: [20, 184, 166]
    });
  }

  /** The day picked, not its UTC instant: east of UTC that is the day before. */
  private toIsoDate(d: Date): string {
    return toDateOnly(d);
  }
}
