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
import { DemandService, PrListItemModel, PrListFilter } from '../../../../services/demand.service';
import { FLOW } from '../../../../shared/flow';
import type { LabelKey } from '../../../../layout/labels/labels.en';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';
import { SearchKeyDirective } from '../../../../shared/directives/search-key.directive';

/** What a requisition's department can be; the value is what is saved. */
export const DEPARTMENTS = ['Administration', 'Finance', 'Human Resources', 'Information Technology', 'Legal', 'Logistics', 'Management', 'Operations', 'Procurement', 'Sales', 'Warehouse'];

@Component({
  selector: 'app-pr-list',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule,
    TableModule, ButtonModule, InputTextModule,
    InputIconModule, IconFieldModule, 
    ToastModule, DropdownModule,
    LabelPipe, SearchKeyDirective, ...FLOW
  ],
  templateUrl: './pr-list.component.html',
  styleUrls: ['./pr-list.component.scss'],
  providers: [MessageService]
})
export class PrListComponent implements OnInit {
  private readonly labels = inject(Labels);
  prs: PrListItemModel[] = [];
  totalRecords = 0;
  currentPage = 1;
  pageSize = 20;
  isLoading = true;

  searchText = '';
  selectedStatus = '';
  selectedDepartment = '';

  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  readonly statusOptions = ['', 'DRAFT', 'SUBMITTED', 'APPROVED', 'REJECTED', 'PARTIALLY_CONVERTED', 'FULLY_CONVERTED', 'CANCELLED'];

  private readonly departments = computed(() => [{ label: this.labels.get('department.all'), value: '' }, ...DEPARTMENTS.map(value => ({ label: this.departmentName(value), value }))]);
  get departmentOptions() { return this.departments(); }
  /** The department in the reader's words; one that is not on the list is shown as it was typed. */
  departmentName(value: string | null | undefined): string {
    const key = `department.${value}` as LabelKey, text = this.labels.get(key);
    return !value ? '—' : text === key ? value : text;
  }

  constructor(private demandService: DemandService, private messageService: MessageService) {}

  get draftCount(): number  { return this.prs.filter(p => p.status === 'DRAFT').length; }
  get approvedCount(): number { return this.prs.filter(p => p.status === 'APPROVED').length; }
  get convertedCount(): number { return this.prs.filter(p => p.status === 'FULLY_CONVERTED').length; }

  statusKey(code: string): LabelKey { return `reqStatus.${code}` as LabelKey; }

  ngOnInit() { this.load(); }

  load() {
    this.isLoading = true;
    const filter: PrListFilter = {
      page: this.currentPage,
      pageSize: this.pageSize,
      search:     this.searchText    || undefined,
      status:     this.selectedStatus     || undefined,
      department: this.selectedDepartment || undefined
    };
    this.demandService.getPrs(filter).subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.success && res.result) {
          this.prs          = res.result.data ?? [];
          this.totalRecords = res.result.totalRecords ?? 0;
        } else {
          this.prs = []; this.totalRecords = 0;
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
    this.searchText = ''; this.selectedStatus = ''; this.selectedDepartment = '';
    this.currentPage = 1; this.load();
  }
}
