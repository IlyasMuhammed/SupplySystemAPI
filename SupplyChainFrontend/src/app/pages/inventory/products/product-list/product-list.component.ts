import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TableModule } from 'primeng/table';
import { ToastModule } from 'primeng/toast';
import { DropdownModule } from 'primeng/dropdown';
import { InputTextModule } from 'primeng/inputtext';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { TooltipModule } from 'primeng/tooltip';
import { InputIconModule } from 'primeng/inputicon';
import { IconFieldModule } from 'primeng/iconfield';
import { MessageService, ConfirmationService } from 'primeng/api';
import {
  InventoryService,
  ProductListItemModel,
  ProductListFilter
} from '../../../../services/inventory.service';
import { AttachmentService } from '../../../../services/attachment.service';
import { ImportService, saveDownload } from '../../../../services/import.service';
import { TenantService } from '../../../service/tenant.service';
import { AuthService } from '../../../service/auth.service';
import { FLOW } from '../../../../shared/flow';

type RouteCategoryFilter = 'STOCK' | 'MANUFACTURE';

import { DemoBadgeComponent } from '../../../../shared/components/demo-badge/demo-badge.component';
import type { LabelKey } from '../../../../layout/labels/labels.en';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';
import { StatusPipe } from '../../../../layout/labels/status.pipe';
import { SearchKeyDirective } from '../../../../shared/directives/search-key.directive';

@Component({
  selector: 'app-product-list',
  standalone: true,
  imports: [
    CommonModule, FormsModule,
    ButtonModule, TableModule, ToastModule,
    DropdownModule, InputTextModule, ConfirmDialogModule,
    TooltipModule, InputIconModule, IconFieldModule,
    DemoBadgeComponent, LabelPipe, StatusPipe, SearchKeyDirective, ...FLOW
  ],
  templateUrl: './product-list.component.html',
  styleUrls: ['./product-list.component.scss'],
  providers: [MessageService, ConfirmationService]
})
export class ProductListComponent implements OnInit {
  private readonly labels = inject(Labels);
  products: ProductListItemModel[] = [];
  categories: { label: string; value: number | null }[] = [];
  totalRecords = 0;
  currentPage = 1;
  pageSize = 20;
  isLoading = true;

  searchText = '';
  selectedCategory: number | null = null;
  selectedStatus = '';
  /** A34-PA-10 — GET api/products?routeCategory= (contract §4.3). Shown only where routes exist (MODULE_LOGISTICS). */
  selectedRouteCategory: RouteCategoryFilter | null = null;

  private readonly tenantService = inject(TenantService);

  private readonly auth = inject(AuthService);

  /** A51 — copying standard products needs STOCK_MANAGE. */
  get canImportFromCatalog(): boolean { return this.auth.hasPermission('STOCK_MANAGE'); }

  /** Uploading products from Excel uses the Data Import wizard (A40), so it needs its permission and module. */
  get canImportFromExcel(): boolean {
    return this.auth.hasPermission('IMPORT_UPLOAD') && this.tenantService.hasFeature('MODULE_DATA_IMPORT');
  }

  private readonly importApi = inject(ImportService);
  templateDownloading = false;

  openExcelImport(): void {
    this.router.navigate(['/portal/pages/settings/import/PRODUCT']);
  }

  downloadTemplate(): void {
    this.templateDownloading = true;
    this.importApi.downloadTemplate('PRODUCT').subscribe({
      next: res => { this.templateDownloading = false; saveDownload(res, 'product-import-template.xlsx'); },
      error: () => {
        this.templateDownloading = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: this.labels.get('items.templateFailed') });
      }
    });
  }

  openCatalog(): void {
    this.router.navigate(['/portal/pages/inventory/catalog']);
  }

  get routesEnabled(): boolean { return this.tenantService.hasFeature('MODULE_LOGISTICS'); }

  /** MANUFACTURE only for organizations with MODULE_MANUFACTURING (D-9). */
  get routeCategoryOptions(): { label: string; value: RouteCategoryFilter | null }[] {
    const options: { label: string; value: RouteCategoryFilter | null }[] = [
      { label: this.labels.get('items.allRoutes'), value: null }, { label: this.labels.get('items.stockRoutes'), value: 'STOCK' }
    ];
    if (this.tenantService.hasFeature('MODULE_MANUFACTURING')) options.push({ label: this.labels.get('items.makeRoutes'), value: 'MANUFACTURE' });
    return options;
  }

  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  readonly statusOptions = [{ value: '' }, { value: 'ACTIVE' }, { value: 'INACTIVE' }];

  get activeCount(): number {
    return this.products.filter(p => p.status === 'ACTIVE').length;
  }

  get inactiveCount(): number {
    return this.products.filter(p => p.status === 'INACTIVE').length;
  }

  constructor(
    private inventoryService: InventoryService,
    private messageService: MessageService,
    private confirmationService: ConfirmationService,
    private router: Router,
    private attachmentService: AttachmentService
  ) {}

  resolveImageUrl(url: string): string {
    return this.attachmentService.resolveUrl(url);
  }

  /** Only what was added while receiving stock and still needs its details. */
  toReviewOnly = inject(ActivatedRoute, { optional: true })?.snapshot?.queryParamMap?.get('review') === '1';

  ngOnInit(): void {
    this.loadCategories();
    this.loadProducts();
  }

  loadCategories(): void {
    this.inventoryService.getCategories().subscribe({
      next: (res) => {
        if (res.success && res.result) {
          const catOptions = res.result
            .filter(c => c.isActive)
            .map(c => ({ label: c.name, value: c.id as number | null }));
          this.categories = [{ label: this.labels.get('stock.allCategories'), value: null }, ...catOptions];
        }
      },
      error: () => {
        this.messageService.add({ severity: 'warn', summary: this.labels.get('list.warning'), detail: this.labels.get('items.noCategories') });
      }
    });
  }

  loadProducts(): void {
    this.isLoading = true;
    const filter: ProductListFilter = {
      page: this.currentPage,
      pageSize: this.pageSize,
      search: this.searchText || undefined,
      status: this.selectedStatus || undefined,
      needsReview: this.toReviewOnly || undefined,
      categoryId: this.selectedCategory ?? undefined,
      routeCategory: (this.routesEnabled && this.selectedRouteCategory) || undefined
    };

    this.inventoryService.getProducts(filter).subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.success && res.result) {
          this.products = res.result.data ?? [];
          this.totalRecords = res.result.totalRecords ?? 0;
        } else {
          this.products = [];
          this.totalRecords = 0;
        }
      },
      error: () => {
        this.isLoading = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: this.labels.get('list.failed') });
      }
    });
  }

  onSearchChange(): void {
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => {
      this.currentPage = 1;
      this.loadProducts();
    }, 400);
  }

  onFilterChange(): void {
    this.currentPage = 1;
    this.loadProducts();
  }

  onPageChange(event: { first: number; rows: number }): void {
    this.currentPage = Math.floor(event.first / event.rows) + 1;
    this.pageSize = event.rows;
    this.loadProducts();
  }

  resetFilters(): void {
    this.searchText = '';
    this.selectedCategory = null;
    this.selectedStatus = '';
    this.toReviewOnly = false;
    this.selectedRouteCategory = null;
    this.currentPage = 1;
    this.loadProducts();
  }

  /** The unit in plain words; one we have no word for keeps its code. */
  unit(code: string | null | undefined): string {
    const key = `unit.${code}` as LabelKey, text = code ? this.labels.get(key) : '—';
    return text === key ? code! : text;
  }

  confirmDeactivate(product: ProductListItemModel): void {
    this.confirmationService.confirm({
      message: this.labels.get('items.inactiveText', { name: `<strong>${product.name}</strong>` }),
      header: this.labels.get('items.inactiveTitle'),
      icon: 'pi pi-exclamation-triangle',
      acceptLabel: this.labels.get('list.makeInactive'), rejectLabel: this.labels.get('common.cancel'),
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => {
        this.inventoryService.deleteProduct(product.id).subscribe({
          next: (res) => {
            if (res.success) {
              this.messageService.add({ severity: 'success', summary: this.labels.get('list.done'), detail: this.labels.get('list.nowInactive', { name: product.name }) });
              this.loadProducts();
            } else {
              this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: res.message || this.labels.get('list.notInactive') });
            }
          },
          error: (err) => {
            this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err.error?.message || this.labels.get('list.notInactive') });
          }
        });
      }
    });
  }

  viewProduct(id: number): void {
    this.router.navigate(['/portal/pages/inventory/products', id]);
  }

  createProduct(): void {
    this.router.navigate(['/portal/pages/inventory/products/new']);
  }
}
