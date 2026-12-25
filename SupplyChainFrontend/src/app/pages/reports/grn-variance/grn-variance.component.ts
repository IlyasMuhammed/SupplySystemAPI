import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FLOW } from '../../../shared/flow';
import { TableModule } from 'primeng/table';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import { ReportsService, GrnVarianceItem } from '../../../services/reports.service';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { ReportDatesComponent } from '../../../shared/report-dates/report-dates.component';
import { toDateOnly } from '../../../shared/date-only';
import { PdfService } from '../../../services/pdf.service';

@Component({
  selector: 'app-grn-variance',
  standalone: true,
  imports: [CommonModule, TableModule, ButtonModule, InputTextModule, ToastModule, ReportDatesComponent, LabelPipe, ...FLOW],
  templateUrl: './grn-variance.component.html',
  providers: [MessageService]
})
export class GrnVarianceComponent implements OnInit {
  readonly labels = inject(Labels);
  items: GrnVarianceItem[] = [];
  isLoading = true;
  dateFrom: Date | null = null;
  dateTo: Date | null = null;

  constructor(private reports: ReportsService, private msg: MessageService, private pdf: PdfService) {}

  ngOnInit(): void { this.load(); }

  load(): void {
    this.isLoading = true;
    this.reports.getGrnVariance({
      dateFrom: this.dateFrom ? this.toIsoDate(this.dateFrom) : undefined,
      dateTo:   this.dateTo   ? this.toIsoDate(this.dateTo)   : undefined
    }).subscribe({
      next:  r => { this.isLoading = false; this.items = r.success ? r.result : []; },
      error: () => {
        this.isLoading = false;
        this.msg.add({ severity: 'error', summary: this.labels.get('rep.error'), detail: this.labels.get('rep.loadFailed') });
      }
    });
  }

  readonly abs = Math.abs;
  tone(s: string): string { return s === 'APPROVED' ? 'ok' : s === 'REJECTED' ? 'er' : 'wn'; }

  downloadPdf(): void {
    this.pdf.downloadTableReport({
      title: 'Receiving Differences',
      fileName: 'grn-variance',
      columns: [this.labels.english('rep.receipt'), this.labels.english('rep.order'), this.labels.english('rep.supplier'), this.labels.english('came.at'), this.labels.english('came.ordered'), this.labels.english('came.came'), this.labels.english('came.accepted'), this.labels.english('came.refused'), this.labels.english('rep.difference'), this.labels.english('rep.status')],
      rows: this.items.map(r => [
        r.grnNumber, r.poNumber, r.supplierName,
        new Date(r.receivedAt).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false }),
        r.totalOrdered, r.totalReceived, r.totalAccepted, r.totalRejected, r.varianceQty, r.status
      ]),
      dateFilter: { from: this.dateFrom?.toLocaleDateString('en-GB') ?? '', to: this.dateTo?.toLocaleDateString('en-GB') ?? '' },
      accentColor: [245, 158, 11]
    });
  }

  /** The day picked, not its UTC instant: east of UTC that is the day before. */
  private toIsoDate(d: Date): string {
    return toDateOnly(d);
  }
}
