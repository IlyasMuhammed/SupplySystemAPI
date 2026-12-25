import { Component, OnInit, inject, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { TableModule, TableLazyLoadEvent } from 'primeng/table';
import { ToastModule } from 'primeng/toast';
import { DropdownModule } from 'primeng/dropdown';
import { CalendarModule } from 'primeng/calendar';
import { MessageService } from 'primeng/api';
import { FinanceService, SupplierPaymentListItemModel, SupplierPaymentFilter } from '../../../../services/finance.service';
import { AuthService } from '../../../service/auth.service';
import { FLOW } from '../../../../shared/flow';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';

@Component({
  selector: 'app-supplier-payment-list',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule,
    TableModule, ButtonModule, 
    ToastModule, DropdownModule, CalendarModule,
    LabelPipe, ...FLOW
  ],
  templateUrl: './supplier-payment-list.component.html',
  styleUrls: ['./supplier-payment-list.component.scss'],
  providers: [MessageService]
})
export class SupplierPaymentListComponent implements OnInit {
  readonly labels = inject(Labels);
  payments: SupplierPaymentListItemModel[] = [];
  totalRecords = 0;
  currentPage  = 1;
  pageSize     = 20;
  isLoading    = true;

  selectedStatus = '';
  selectedMethod = '';
  dateFrom: Date | null = null;
  dateTo: Date | null = null;

  readonly statusOptions = ['', 'DRAFT', 'APPROVED', 'POSTED', 'CANCELLED', 'BOUNCED'];

  private readonly ways = computed(() => this.labels.options('payWay', ['BANK_TRANSFER', 'ONLINE_WIRE', 'CHEQUE', 'CASH'], 'payWay.any'));
  get methodOptions() { return this.ways(); }

  constructor(
    private financeService: FinanceService,
    private messageService: MessageService,
    private authService: AuthService
  ) {}

  /** The list admits PAYMENT_VIEW; recording one needs PAYMENT_PROCESS (the create route and the POST). */
  get canRecordPayment(): boolean { return this.authService.hasPermission('PAYMENT_PROCESS'); }


  ngOnInit() { this.load(); }

  load() {
    this.isLoading = true;
    const filter: SupplierPaymentFilter = {
      page: this.currentPage, pageSize: this.pageSize,
      status: this.selectedStatus || undefined,
      method: this.selectedMethod || undefined,
      dateFrom: this.dateFrom ? this.toIsoDate(this.dateFrom) : undefined,
      dateTo:   this.dateTo   ? this.toIsoDate(this.dateTo)   : undefined
    };
    this.financeService.getSupplierPayments(filter).subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.success && res.result) {
          this.payments     = res.result.data ?? [];
          this.totalRecords = res.result.totalRecords ?? 0;
        } else { this.payments = []; this.totalRecords = 0; }
      },
      error: () => {
        this.isLoading = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: this.labels.get('list.failed') });
      }
    });
  }

  onFilterChange() { this.currentPage = 1; this.load(); }

  onPageChange(event: TableLazyLoadEvent) {
    this.currentPage = Math.floor((event.first ?? 0) / (event.rows ?? this.pageSize)) + 1;
    this.pageSize    = event.rows ?? this.pageSize;
    this.load();
  }

  resetFilters() {
    this.selectedStatus = ''; this.selectedMethod = '';
    this.dateFrom = null; this.dateTo = null;
    this.currentPage = 1; this.load();
  }


  private toIsoDate(d: Date): string {
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  }
}
