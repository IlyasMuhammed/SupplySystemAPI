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
import {
  SupplierService,
  SupplierListItemModel,
  SupplierListFilter
} from '../../../services/supplier.service';
import { FLOW } from '../../../shared/flow';

import { DemoBadgeComponent } from '../../../shared/components/demo-badge/demo-badge.component';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { SearchKeyDirective } from '../../../shared/directives/search-key.directive';

@Component({
  selector: 'app-supplier-list',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule,
    TableModule, ButtonModule, 
    InputTextModule, InputIconModule, IconFieldModule,
    ToastModule, 
    ConfirmDialogModule, DemoBadgeComponent, LabelPipe, SearchKeyDirective, ...FLOW
  ],
  templateUrl: './supplier-list.component.html',
  styleUrls: ['./supplier-list.component.scss'],
  providers: [MessageService, ConfirmationService]
})
export class SupplierListComponent implements OnInit {
  private readonly labels = inject(Labels);
  suppliers: SupplierListItemModel[] = [];
  totalRecords = 0;
  currentPage = 1;
  pageSize = 20;
  isLoading = true;

  searchText = '';
  selectedStatus = '';
  selectedCountry = '';

  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  readonly statusOptions = ['', 'PENDING', 'ACTIVE', 'INACTIVE', 'REJECTED', 'BLACKLISTED', 'SUSPENDED'];

  constructor(
    private supplierService: SupplierService,
    private messageService: MessageService,
    private confirmationService: ConfirmationService
  ) {}

  get activeSuppliersCount(): number {
    return this.suppliers.filter(s => s.status === 'ACTIVE').length;
  }

  get pendingSuppliersCount(): number {
    return this.suppliers.filter(s => s.status === 'PENDING').length;
  }


  statusKey(code: string): LabelKey { return `supplierStatus.${code}` as LabelKey; }

  ngOnInit() {
    this.loadSuppliers();
  }

  loadSuppliers() {
    this.isLoading = true;
    const filter: SupplierListFilter = {
      page: this.currentPage,
      pageSize: this.pageSize,
      search: this.searchText || undefined,
      status: this.selectedStatus || undefined,
      country: this.selectedCountry || undefined
    };

    this.supplierService.getSuppliers(filter).subscribe({
      next: (response) => {
        this.isLoading = false;
        if (response.success && response.result) {
          this.suppliers = response.result.data ?? [];
          this.totalRecords = response.result.totalRecords ?? 0;
        } else {
          this.suppliers = [];
          this.totalRecords = 0;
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
    this.searchTimer = setTimeout(() => {
      this.currentPage = 1;
      this.loadSuppliers();
    }, 400);
  }

  onFilterChange() {
    this.currentPage = 1;
    this.loadSuppliers();
  }

  onPageChange(event: { first: number; rows: number }) {
    this.currentPage = Math.floor(event.first / event.rows) + 1;
    this.pageSize = event.rows;
    this.loadSuppliers();
  }

  resetFilters() {
    this.searchText = '';
    this.selectedStatus = '';
    this.selectedCountry = '';
    this.currentPage = 1;
    this.loadSuppliers();
  }

  canDelete(supplier: SupplierListItemModel): boolean {
    return supplier.status === 'PENDING' || supplier.status === 'REJECTED';
  }

  confirmDelete(supplier: SupplierListItemModel) {
    this.confirmationService.confirm({
      message: this.labels.get('list.deleteFor', { name: supplier.supplierName }),
      header: this.labels.get('suppliers.deleteTitle'),
      icon: 'pi pi-exclamation-triangle',
      acceptLabel: this.labels.get('list.delete'), rejectLabel: this.labels.get('common.cancel'),
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => {
        this.supplierService.deleteSupplier(supplier.uuid).subscribe({
          next: (res) => {
            if (res.success) {
              this.messageService.add({ severity: 'success', summary: this.labels.get('list.deleted'), detail: this.labels.get('list.deletedText', { name: supplier.supplierName }) });
              this.loadSuppliers();
            } else {
              this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notDeleted') });
            }
          },
          error: (err) => {
            this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err?.error?.message || this.labels.get('list.notDeleted') });
          }
        });
      }
    });
  }
}
