import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FLOW } from '../../../shared/flow';
import { TableModule } from 'primeng/table';
import { ButtonModule } from 'primeng/button';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import { ReportsService, PendingApprovalItem } from '../../../services/reports.service';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { RouterModule } from '@angular/router';
import { daysUntil } from '../../../shared/date-only';
import { PdfService } from '../../../services/pdf.service';

@Component({
  selector: 'app-pending-approvals',
  standalone: true,
  imports: [CommonModule, TableModule, ButtonModule, ToastModule, RouterModule, LabelPipe, ...FLOW],
  templateUrl: './pending-approvals.component.html',
  providers: [MessageService]
})
export class PendingApprovalsComponent implements OnInit {
  readonly labels = inject(Labels);
  items: PendingApprovalItem[] = [];
  isLoading = true;

  constructor(private reports: ReportsService, private msg: MessageService, private pdf: PdfService) {}
  ngOnInit(): void { this.load(); }

  load(): void {
    this.isLoading = true;
    this.reports.getPendingApprovals().subscribe({
      next: r => { this.isLoading = false; this.setItems(r.success ? r.result : []); },
      error: () => { this.isLoading = false; this.msg.add({ severity: 'error', summary: this.labels.get('rep.error'), detail: this.labels.get('rep.loadFailed') }); }
    });
  }

  kind = '';
  /** What waits, by kind, with how many of each. */
  kinds: { type: string; count: number }[] = [];
  shown: PendingApprovalItem[] = [];

  private setItems(items: PendingApprovalItem[]): void {
    this.items = items;
    const types = [...new Set(items.map(i => i.entityType))];
    this.kinds = [{ type: '', count: items.length }, ...types.map(type => ({ type, count: items.filter(i => i.entityType === type).length }))];
    this.pick(types.includes(this.kind) ? this.kind : '');
  }

  pick(kind: string): void {
    this.kind = kind;
    this.shown = kind ? this.items.filter(i => i.entityType === kind) : this.items;
  }

  /** Whole days since it was made. */
  days(i: PendingApprovalItem): number { return Math.max(0, -daysUntil(i.createdDate)); }

  /** Where the document opens. */
  link(i: PendingApprovalItem): string[] {
    const page = ({ 'Purchase Requisition': 'demand/requisitions', 'Purchase Order': 'demand/purchase-orders', 'Goods Receipt': 'warehouse/grn' } as Record<string, string>)[i.entityType] ?? 'finance/invoices';
    return ['/portal/pages/' + page, i.entityUuid];
  }

  downloadPdf(): void {
    this.pdf.downloadTableReport({
      title: 'Waiting for Approval',
      fileName: 'pending-approvals',
      columns: [this.labels.english('wait.part'), this.labels.english('wait.what'), this.labels.english('wait.number'), this.labels.english('wait.for'), this.labels.english('wait.made'), this.labels.english('wait.about')],
      rows: this.items.map(r => [
        r.module, r.entityType, r.entityNumber, r.status,
        new Date(r.createdDate).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }),
        r.description ?? '—'
      ]),
      accentColor: [168, 85, 247]
    });
  }
}
