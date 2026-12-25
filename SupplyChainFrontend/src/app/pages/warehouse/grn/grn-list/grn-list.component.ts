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
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { MessageService, ConfirmationService } from 'primeng/api';
import { TableLazyLoadEvent } from 'primeng/table';
import { WarehouseService, GrnListItemModel, GrnListFilter } from '../../../../services/warehouse.service';
import { FLOW } from '../../../../shared/flow';
import type { LabelKey } from '../../../../layout/labels/labels.en';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';
import { SearchKeyDirective } from '../../../../shared/directives/search-key.directive';

@Component({
  selector: 'app-grn-list',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule,
    TableModule, ButtonModule, InputTextModule,
    InputIconModule, IconFieldModule, 
    ToastModule, ConfirmDialogModule, LabelPipe, SearchKeyDirective, ...FLOW
  ],
  templateUrl: './grn-list.component.html',
  styleUrls: ['./grn-list.component.scss'],
  providers: [MessageService, ConfirmationService]
})
export class GrnListComponent implements OnInit {
  private readonly labels = inject(Labels);
  grns: GrnListItemModel[] = [];
  totalRecords = 0;
  currentPage  = 1;
  pageSize     = 20;
  isLoading    = true;

  searchText     = '';
  selectedStatus = '';

  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  readonly statusOptions = ['', 'DRAFT', 'PENDING_QC', 'PENDING_FINANCE', 'PENDING_APPROVAL', 'APPROVED', 'REJECTED'];

  constructor(
    private warehouseService: WarehouseService,
    private messageService: MessageService,
    private confirmationService: ConfirmationService
  ) {}

  get draftCount():          number { return this.grns.filter(g => g.status === 'DRAFT').length; }
  get pendingQcCount():      number { return this.grns.filter(g => g.status === 'PENDING_QC').length; }
  get pendingApprovalCount():number { return this.grns.filter(g => g.status === 'PENDING_FINANCE' || g.status === 'PENDING_APPROVAL').length; }
  get approvedCount():       number { return this.grns.filter(g => g.status === 'APPROVED').length; }


  statusKey(code: string): LabelKey { return `grnStatus.${code}` as LabelKey; }

  ngOnInit() { this.load(); }

  load() {
    this.isLoading = true;
    const filter: GrnListFilter = {
      page: this.currentPage, pageSize: this.pageSize,
      search: this.searchText || undefined,
      status: this.selectedStatus || undefined
    };
    this.warehouseService.getGrns(filter).subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.success && res.result) {
          this.grns = res.result.data ?? [];
          this.totalRecords = res.result.totalRecords ?? 0;
        } else { this.grns = []; this.totalRecords = 0; }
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

  confirmDelete(grn: GrnListItemModel) {
    this.confirmationService.confirm({
      message: this.labels.get('list.deleteFor', { name: `<strong>${grn.grnNumber}</strong>` }),
      header: this.labels.get('grns.deleteTitle'),
      icon: 'pi pi-exclamation-triangle',
      acceptLabel: this.labels.get('list.delete'), rejectLabel: this.labels.get('common.cancel'),
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.deleteGrn(grn)
    });
  }

  deleteGrn(grn: GrnListItemModel) {
    this.warehouseService.deleteGrn(grn.uuid).subscribe({
      next: () => {
        this.messageService.add({ severity: 'success', summary: this.labels.get('list.deleted'), detail: this.labels.get('list.deletedText', { name: grn.grnNumber }) });
        this.load();
      },
      error: (err) => {
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err?.error?.message || this.labels.get('list.notDeleted') });
      }
    });
  }
}
