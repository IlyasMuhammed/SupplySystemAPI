import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { DropdownModule } from 'primeng/dropdown';
import { InputTextModule } from 'primeng/inputtext';
import { InputNumberModule } from 'primeng/inputnumber';
import { TextareaModule } from 'primeng/textarea';
import { DialogModule } from 'primeng/dialog';
import { CardModule } from 'primeng/card';
import { TooltipModule } from 'primeng/tooltip';
import { MessageService } from 'primeng/api';
import {
  InventoryService,
  ReorderAlertModel,
  CreateAdjustmentRequest
} from '../../../services/inventory.service';
import { PHARMACY_MODULE } from '../../../shared/medicine';
import { TenantService } from '../../service/tenant.service';
import { FLOW } from '../../../shared/flow';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { SearchKeyDirective } from '../../../shared/directives/search-key.directive';

export type UrgencyLevel = 'critical' | 'low' | 'normal';

@Component({
  selector: 'app-reorder-alerts',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    FormsModule,
    ButtonModule,
    TableModule,
    TagModule,
    ToastModule,
    DropdownModule,
    InputTextModule,
    InputNumberModule,
    TextareaModule,
    DialogModule,
    CardModule,
    TooltipModule,
    LabelPipe, SearchKeyDirective, ...FLOW
  ],
  templateUrl: './reorder-alerts.component.html',
  styleUrls: ['./reorder-alerts.component.scss'],
  providers: [MessageService]
})
export class ReorderAlertsComponent implements OnInit {
  private readonly labels = inject(Labels);
  private readonly tenants = inject(TenantService);

  // ── Alerts data ────────────────────────────────────────────────────────────
  alerts: ReorderAlertModel[] = [];
  isLoading = true;
  searchText = '';
  urgencyFilter: 'all' | UrgencyLevel = 'all';

  // ── Adjustment dialog ──────────────────────────────────────────────────────
  showAdjustmentDialog = false;
  adjustmentForm!: FormGroup;
  isSavingAdjustment = false;
  selectedAlert: ReorderAlertModel | null = null;

  constructor(
    private fb: FormBuilder,
    private inventoryService: InventoryService,
    private messageService: MessageService,
    private router: Router
  ) {}

  ngOnInit(): void {
    this.initForm();
    this.loadAlerts();
  }

  // ── Form ──────────────────────────────────────────────────────────────────
  private initForm(): void {
    this.adjustmentForm = this.fb.group({
      variantId:        [null, Validators.required],
      warehouseId:      [null, Validators.required],
      qtyAdjusted:      [null, [Validators.required, Validators.min(1)]],
      unitCost:         [null],
      adjustmentReason: ['']
    });
  }

  // ── Load reorder alerts ────────────────────────────────────────────────────
  loadAlerts(): void {
    this.isLoading = true;
    this.inventoryService.getReorderAlerts().subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.success && res.result) {
          // Sort: critical first, then low, then normal
          this.alerts = res.result.sort((a, b) => {
            const rank = (x: ReorderAlertModel) => {
              if (x.qtyAvailable <= 0)                                  return 0;
              if (x.qtyAvailable <= x.reorderPoint * 0.5)               return 1;
              return 2;
            };
            return rank(a) - rank(b);
          });
        } else {
          this.alerts = [];
        }
      },
      error: () => {
        this.isLoading = false;
        this.messageService.add({
          severity: 'error',
          summary: this.labels.get('list.error'),
          detail: this.labels.get('list.failed')
        });
      }
    });
  }

  // ── Filtered alerts ────────────────────────────────────────────────────────
  get filteredAlerts(): ReorderAlertModel[] {
    let list = this.alerts;
    if (this.urgencyFilter !== 'all') {
      list = list.filter(a => this.getUrgencyLevel(a) === this.urgencyFilter);
    }
    const s = this.searchText.trim().toLowerCase();
    if (s) {
      list = list.filter(a =>
        a.productName.toLowerCase().includes(s) ||
        a.variantSku.toLowerCase().includes(s) ||
        (a.categoryName?.toLowerCase().includes(s) ?? false) ||
        a.warehouseName.toLowerCase().includes(s)
      );
    }
    return list;
  }

  setUrgencyFilter(level: 'all' | UrgencyLevel): void {
    this.urgencyFilter = this.urgencyFilter === level ? 'all' : level;
  }

  // ── Computed counts ────────────────────────────────────────────────────────
  get criticalCount(): number {
    return this.alerts.filter(a => a.qtyAvailable <= 0).length;
  }

  get lowCount(): number {
    return this.alerts.filter(a => a.qtyAvailable > 0 && a.qtyAvailable <= a.reorderPoint * 0.5).length;
  }

  // ── Stock-level gauge (visual % of reorder point currently on hand) ────────
  stockGaugePct(alert: ReorderAlertModel): number {
    if (alert.reorderPoint <= 0) return alert.qtyAvailable > 0 ? 100 : 0;
    return Math.max(0, Math.min(100, Math.round((alert.qtyAvailable / alert.reorderPoint) * 100)));
  }

  // ── Urgency classification ─────────────────────────────────────────────────
  getUrgencyLevel(alert: ReorderAlertModel): UrgencyLevel {
    if (alert.qtyAvailable <= 0)                                 return 'critical';
    if (alert.qtyAvailable <= alert.reorderPoint * 0.5)          return 'low';
    return 'normal';
  }

  // ── Open create-adjustment dialog ──────────────────────────────────────────
  /**
   * A medicine is kept by batch, which this small dialog does not ask for, so the server would refuse it. A pharmacy corrects its stock
   * on the Stock Adjustments page, opened with this one filled in.
   */
  openAdjustmentDialog(alert: ReorderAlertModel): void {
    if (this.tenants.hasFeature(PHARMACY_MODULE)) {
      this.router.navigate(['/portal/pages/inventory/stock-adjustments'], {
        queryParams: { product: alert.productUuid, variant: alert.variantUuid, warehouse: alert.warehouseUuid }
      });
      return;
    }
    this.selectedAlert = alert;
    const suggestedQty = alert.reorderQty ?? alert.reorderPoint;
    this.adjustmentForm.patchValue({
      variantId:        alert.variantId,
      warehouseId:      alert.warehouseId,
      qtyAdjusted:      suggestedQty > 0 ? suggestedQty : alert.reorderPoint,
      unitCost:         null,
      adjustmentReason: this.labels.get('low.for', { name: alert.productName })
    });
    this.adjustmentForm.markAsUntouched();
    this.showAdjustmentDialog = true;
  }

  // ── Save adjustment from dialog ────────────────────────────────────────────
  saveAdjustment(): void {
    if (this.adjustmentForm.invalid) {
      this.adjustmentForm.markAllAsTouched();
      return;
    }

    const raw = this.adjustmentForm.value;
    const payload: CreateAdjustmentRequest = {
      variantId:   raw.variantId,
      warehouseId: raw.warehouseId,
      adjType:     'Count',
      reason:      'Count Variance',
      qtyAdjusted: raw.qtyAdjusted,
      unitCost:    raw.unitCost   || undefined,
      notes:       raw.adjustmentReason || undefined
    };

    this.isSavingAdjustment = true;
    this.inventoryService.createAdjustment(payload).subscribe({
      next: (res) => {
        this.isSavingAdjustment = false;
        if (res.success) {
          const status = res.result?.status ?? '';
          const detail = status === 'PENDING_APPROVAL'
            ? this.labels.get('low.waiting')
            : this.labels.get('low.adjusted');

          this.messageService.add({
            severity: status === 'PENDING_APPROVAL' ? 'warn' : 'success',
            summary: this.labels.get('list.saved'),
            detail
          });

          this.showAdjustmentDialog = false;
          this.loadAlerts();
        } else {
          this.messageService.add({
            severity: 'error',
            summary: this.labels.get('list.error'),
            detail: res.message || this.labels.get('list.notSaved')
          });
        }
      },
      error: (err) => {
        this.isSavingAdjustment = false;
        this.messageService.add({
          severity: 'error',
          summary: this.labels.get('list.error'),
          detail: err.error?.message || this.labels.get('list.notSaved')
        });
      }
    });
  }

  // ── Navigate to product detail ─────────────────────────────────────────────
  viewProduct(productId: number): void {
    this.router.navigate(['/portal/pages/inventory/products', productId]);
  }

  // ── Navigate to PO create pre-filled with this product ───────────────────
  placeOrder(alert: ReorderAlertModel): void {
    const qty = (alert.reorderQty && alert.reorderQty > 0) ? alert.reorderQty : alert.reorderPoint;
    this.router.navigate(['/portal/pages/demand/purchase-orders/create'], {
      queryParams: {
        productId:    alert.productUuid,
        qty:          qty > 0 ? qty : 1,
        productName:  alert.productName,
        warehouseId:  alert.warehouseUuid,
        warehouseName: alert.warehouseName
      }
    });
  }

  // ── Accessor ───────────────────────────────────────────────────────────────
  get f() { return this.adjustmentForm.controls; }
}
