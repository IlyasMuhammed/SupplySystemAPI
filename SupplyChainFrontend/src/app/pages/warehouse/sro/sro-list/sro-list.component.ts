import { Component, OnInit, inject, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { TableModule } from 'primeng/table';
import { ToastModule } from 'primeng/toast';
import { DropdownModule } from 'primeng/dropdown';
import { InputTextModule } from 'primeng/inputtext';
import { InputIconModule } from 'primeng/inputicon';
import { IconFieldModule } from 'primeng/iconfield';
import { MessageService } from 'primeng/api';
import { TableLazyLoadEvent } from 'primeng/table';
import { WarehouseService, SroListItemModel, SroListFilter } from '../../../../services/warehouse.service';
import { FLOW } from '../../../../shared/flow';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';
import { SearchKeyDirective } from '../../../../shared/directives/search-key.directive';

@Component({
  selector: 'app-sro-list',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule,
    TableModule, ButtonModule, 
    ToastModule, DropdownModule,
    InputTextModule, InputIconModule, IconFieldModule, LabelPipe, SearchKeyDirective, ...FLOW
  ],
  templateUrl: './sro-list.component.html',
  styleUrls: ['./sro-list.component.scss'],
  providers: [MessageService]
})
export class SroListComponent implements OnInit {
  readonly labels = inject(Labels);
  sros: SroListItemModel[] = [];
  totalRecords = 0;
  currentPage  = 1;
  pageSize     = 20;
  isLoading    = true;

  filter: SroListFilter = { page: 1, pageSize: 20 };

  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  private readonly statuses = computed(() => this.labels.options('backStatus', ['DRAFT', 'APPROVED', 'REJECTED', 'DISPATCHED', 'SUPPLIER_RECEIVED', 'AWAITING_REPLACEMENT', 'RESOLVED_CREDIT', 'RESOLVED_REPLACEMENT', 'RESOLVED_DEBIT', 'ESCALATED'], 'rets.allStatuses'));
  get statusOptions() { return this.statuses(); }

  private readonly types = computed(() => this.labels.options('backType', ['GRN_REJECTION', 'POST_RECEIPT_DEFECT', 'WRONG_ITEM', 'OVERDELIVERY'], 'rets.allTypes'));
  get typeOptions() { return this.types(); }

  constructor(
    private warehouseService: WarehouseService,
    private messageService: MessageService
  ) {}

  ngOnInit() { this.load(); }

  load() {
    this.isLoading = true;
    const f: SroListFilter = {
      page:     this.currentPage,
      pageSize: this.pageSize,
      search:   this.filter.search   || undefined,
      status:   this.filter.status   || undefined,
      sroType:  this.filter.sroType  || undefined
    };
    this.warehouseService.getSros(f).subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.success && res.result) {
          this.sros         = res.result.data         ?? [];
          this.totalRecords = res.result.totalRecords ?? 0;
        } else {
          this.sros = []; this.totalRecords = 0;
        }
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

  resetFilters() {
    this.filter      = { page: 1, pageSize: 20 };
    this.currentPage = 1;
    this.load();
  }


  /** The colour of a status: done, waiting, or needs somebody. */
  tone(s: string): string {
    return s.startsWith('RESOLVED') || s === 'APPROVED' ? 'ok' : s === 'REJECTED' || s === 'ESCALATED' ? 'er' : s === 'DRAFT' ? '' : 'wn';
  }




}
