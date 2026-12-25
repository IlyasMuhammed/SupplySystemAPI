import { Component, OnInit, computed, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { TableModule } from 'primeng/table';
import { InputTextModule } from 'primeng/inputtext';
import { InputIconModule } from 'primeng/inputicon';
import { IconFieldModule } from 'primeng/iconfield';
import { ToastModule } from 'primeng/toast';
import { DropdownModule } from 'primeng/dropdown';
import { MessageService } from 'primeng/api';
import { TableLazyLoadEvent } from 'primeng/table';
import { FinanceService, InvoiceListItemModel, InvoiceFilter, INVOICE_MATCH_STATUSES } from '../../../../services/finance.service';
import { QboSyncBadgeComponent } from '../../../../shared/components/qbo-sync-badge/qbo-sync-badge.component';
import { QboSyncStatusStore } from '../../../../shared/components/qbo-sync-badge/qbo-sync-status.store';
import { AuthService } from '../../../service/auth.service';
import { daysUntil } from '../../../../shared/date-only';
import { FLOW } from '../../../../shared/flow';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';
import { SearchKeyDirective } from '../../../../shared/directives/search-key.directive';

@Component({
  selector: 'app-invoice-list',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule,
    TableModule, ButtonModule, InputTextModule,
    InputIconModule, IconFieldModule, 
    ToastModule, DropdownModule, QboSyncBadgeComponent,
    LabelPipe, SearchKeyDirective, ...FLOW
  ],
  templateUrl: './invoice-list.component.html',
  styleUrls: ['./invoice-list.component.scss'],
  providers: [MessageService]
})
export class InvoiceListComponent implements OnInit {
  readonly labels = inject(Labels);
  invoices: InvoiceListItemModel[] = [];
  totalRecords = 0;
  currentPage  = 1;
  pageSize     = 20;
  isLoading    = true;

  searchText      = '';
  selectedMatch   = '';
  selectedPayment = '';

  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  /** The QuickBooks column shows only for organizations with the integration and users who may see it. */
  private readonly qboStore = inject(QboSyncStatusStore);
  readonly qboAvailable = computed(() => this.qboStore.isAvailable());

  readonly matchOptions = ['', ...INVOICE_MATCH_STATUSES];

  private readonly payments = computed(() => this.labels.options('billPay', ['Unpaid', 'Scheduled', 'Partial', 'Paid', 'Overdue'], 'billPay.any'));
  get paymentOptions() { return this.payments(); }

  constructor(
    private financeService: FinanceService,
    private messageService: MessageService,
    private authService: AuthService
  ) {}

  /** Creating an invoice needs INVOICE_PROCESS on the server (and on the create route); INVOICE_VIEW only reads. */
  get canCreate(): boolean { return this.authService.hasPermission('INVOICE_PROCESS'); }

  ngOnInit() { this.load(); }

  load() {
    this.isLoading = true;
    const filter: InvoiceFilter = {
      page: this.currentPage, pageSize: this.pageSize,
      search: this.searchText || undefined,
      matchStatus: this.selectedMatch || undefined,
      paymentStatus: this.selectedPayment || undefined
    };
    this.financeService.getInvoices(filter).subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.success && res.result) {
          this.invoices     = res.result.data ?? [];
          this.totalRecords = res.result.totalRecords ?? 0;
        } else { this.invoices = []; this.totalRecords = 0; }
      },
      error: () => {
        this.isLoading = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: this.labels.get('list.failed') });
      }
    });
  }

  onSearchChange() {
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => { this.currentPage = 1; this.load(); }, 400);
  }

  onFilterChange() { this.currentPage = 1; this.load(); }

  onPageChange(event: TableLazyLoadEvent) {
    this.currentPage = Math.floor((event.first ?? 0) / (event.rows ?? this.pageSize)) + 1;
    this.pageSize    = event.rows ?? this.pageSize;
    this.load();
  }

  resetFilters() { this.searchText = ''; this.selectedMatch = ''; this.selectedPayment = ''; this.currentPage = 1; this.load(); }

  paid(inv: InvoiceListItemModel): boolean { return inv.paymentStatus === 'Paid' || inv.paymentStatus === 'FULLY_PAID'; }
  /** Days past its due date while something is still to pay. */
  lateDays(inv: InvoiceListItemModel): number { return this.paid(inv) || inv.matchStatus === 'Reversed' || inv.matchStatus === 'Rejected' || !inv.dueDate ? 0 : Math.max(0, -daysUntil(inv.dueDate)); }

  /** The pill's colour, from the same severity the invoice's own page uses. */
  matchTone(s: string): string { return ({ success: 'ok', danger: 'er', warn: 'wn' } as Record<string, string>)[this.getMatchSeverity(s)] ?? ''; }

  getMatchSeverity(s: string): 'success' | 'danger' | 'warn' | 'info' | 'secondary' | 'contrast' {
    switch (s) {
      case 'Matched':  return 'success';
      case 'Approved': return 'success';
      case 'Rejected': return 'danger';
      case 'Variance': return 'warn';
      case 'Reversed': return 'contrast';
      case 'Pending':  return 'secondary';
      default:         return 'secondary';
    }
  }

}
