import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { TableModule } from 'primeng/table';
import { InputTextModule } from 'primeng/inputtext';
import { InputIconModule } from 'primeng/inputicon';
import { IconFieldModule } from 'primeng/iconfield';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import { TableLazyLoadEvent } from 'primeng/table';
import { DemandService, PoListItemModel, PoListFilter } from '../../../../services/demand.service';
import { daysUntil } from '../../../../shared/date-only';
import { FLOW } from '../../../../shared/flow';

import { DemoBadgeComponent } from '../../../../shared/components/demo-badge/demo-badge.component';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';
import { StatusPipe } from '../../../../layout/labels/status.pipe';
import { SearchKeyDirective } from '../../../../shared/directives/search-key.directive';

@Component({
  selector: 'app-po-list',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule,
    TableModule, ButtonModule, InputTextModule,
    InputIconModule, IconFieldModule, 
    ToastModule, 
    DemoBadgeComponent, LabelPipe, StatusPipe, SearchKeyDirective, ...FLOW
  ],
  templateUrl: './po-list.component.html',
  styleUrls: ['./po-list.component.scss'],
  providers: [MessageService]
})
export class PoListComponent implements OnInit {
  private readonly labels = inject(Labels);
  pos: PoListItemModel[] = [];
  totalRecords = 0;
  currentPage  = 1;
  pageSize     = 20;
  isLoading    = true;

  searchText     = '';
  selectedStatus = '';

  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  readonly statusOptions = ['', 'DRAFT', 'APPROVED', 'CLOSED', 'CANCELLED'];

  constructor(private demandService: DemandService, private messageService: MessageService) {}

  get draftCount(): number    { return this.pos.filter(p => p.status === 'DRAFT').length; }
  get approvedCount(): number { return this.pos.filter(p => p.status === 'APPROVED').length; }
  get totalValue(): number    { return this.pos.reduce((s, p) => s + p.totalAmount, 0); }

  /** Days past the delivery date of an order still open. */
  lateDays(po: PoListItemModel): number {
    return po.status === 'APPROVED' && po.deliveryDate ? Math.max(0, -daysUntil(po.deliveryDate)) : 0;
  }

  ngOnInit() { this.load(); }

  load() {
    this.isLoading = true;
    const filter: PoListFilter = {
      page: this.currentPage, pageSize: this.pageSize,
      search: this.searchText || undefined,
      status: this.selectedStatus || undefined
    };
    this.demandService.getPos(filter).subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.success && res.result) {
          this.pos = res.result.data ?? []; this.totalRecords = res.result.totalRecords ?? 0;
        } else { this.pos = []; this.totalRecords = 0; }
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

  resetFilters() { this.searchText = ''; this.selectedStatus = ''; this.currentPage = 1; this.load(); }
}
