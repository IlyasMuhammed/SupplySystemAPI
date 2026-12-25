import { Component, OnInit, computed, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule, FormBuilder, FormGroup, Validators, AbstractControl, ValidationErrors } from '@angular/forms';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { DropdownModule } from 'primeng/dropdown';
import { InputTextModule } from 'primeng/inputtext';
import { InputNumberModule } from 'primeng/inputnumber';
import { CalendarModule } from 'primeng/calendar';
import { TenantService } from '../../service/tenant.service';
import { PHARMACY_MODULE } from '../../../shared/medicine';
import { TextareaModule } from 'primeng/textarea';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { CardModule } from 'primeng/card';
import { DividerModule } from 'primeng/divider';
import { TooltipModule } from 'primeng/tooltip';
import { MessageService, ConfirmationService } from 'primeng/api';
import { forkJoin } from 'rxjs';
import {
  InventoryService,
  CreateAdjustmentRequest,
  StockAdjustmentModel,
  RejectAdjustmentRequest,
  ProductListItemModel,
  WarehouseModel,
  ShelfBatch
} from '../../../services/inventory.service';
import { ProductVariantPickerComponent, VariantPickerSelection } from '../../../shared/product-variant-picker/product-variant-picker.component';
import { FLOW } from '../../../shared/flow';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { StatusPipe } from '../../../layout/labels/status.pipe';

@Component({
  selector: 'app-stock-adjustments',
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
    CalendarModule,
    TextareaModule,
    ConfirmDialogModule,
    DialogModule,
    CardModule,
    DividerModule,
    TooltipModule,
    ProductVariantPickerComponent,
    LabelPipe, StatusPipe, ...FLOW
  ],
  templateUrl: './stock-adjustments.component.html',
  styleUrls: ['./stock-adjustments.component.scss'],
  providers: [MessageService, ConfirmationService]
})
export class StockAdjustmentsComponent implements OnInit {
  private readonly labels = inject(Labels);

  /** What another page asked to correct (Low stock): the product, its variant and the warehouse. */
  readonly asked = (q => ({ product: q?.get('product') ?? null, variant: q?.get('variant') ?? null, warehouse: q?.get('warehouse') ?? null }))(
    inject(ActivatedRoute, { optional: true })?.snapshot?.queryParamMap);

  // ── Form ──────────────────────────────────────────────────────────────────
  adjustmentForm!: FormGroup;
  isSubmitting = false;

  // ── Lookups ───────────────────────────────────────────────────────────────
  products: ProductListItemModel[] = [];
  /** A catalogue can run to thousands: what is typed in the product box is searched on the server. */
  readonly productSearch = { activeOnly: true };
  warehouseOptions: { label: string; value: number }[] = [];
  isLoadingLookups = true;

  // ── Current variant selection (from the two-level picker) ──────────────────
  selectedProductName = '';
  selectedVariantSku = '';
  selectedVariantName = '';

  /** Pharmacy: the picked product is a medicine, so the adjustment names its batch. */
  isMedicine = false;
  private medicineCheckFor: string | null = null;
  private selectedVariantUuid: string | null = null;
  private selectedProductUuid: string | null = null;

  /** What is on the shelf for the picked product in the picked warehouse (for a medicine: its batches). */
  stock: { onHand: number; reserved: number; available: number } | null = null;
  shelfBatches: ShelfBatch[] = [];
  isLoadingStock = false;
  private stockToken = 0;

  // ── Session history ────────────────────────────────────────────────────────
  recentAdjustments: StockAdjustmentModel[] = [];

  // ── Pending approvals ──────────────────────────────────────────────────────
  pendingApprovals: StockAdjustmentModel[] = [];
  isLoadingPending = false;

  // ── Adj type & reason lookups ──────────────────────────────────────────────
  private readonly types = computed(() => ['Write-off', 'Damage', 'Count', 'Transfer'].map(value => ({ label: this.word('type', value), value })));
  get adjTypeOptions(): { label: string; value: string }[] { return this.types(); }

  private readonly reasons = computed(() => ['Damage', 'Expiry', 'Theft', 'Count Variance', 'Other'].map(value => ({ label: this.word('reason', value), value })));
  get reasonOptions(): { label: string; value: string }[] { return this.reasons(); }

  /** A type or reason as people say it; the value kept and sent stays the same. One not in the list is shown as it is. */
  word(kind: 'type' | 'reason', value: string | null | undefined): string {
    const key = `${kind}.${value}`, text = value ? this.labels.get(key as LabelKey) : '';
    return text === key ? value! : text;
  }

  // ── Approve / Reject dialogs ───────────────────────────────────────────────
  showRejectDialog = false;
  rejectReason = '';
  selectedAdjustmentUuid = '';
  isActioning = false;

  // ── Private helpers ────────────────────────────────────────────────────────
  private _warehouseMap = new Map<number, string>();
  private _warehouseUuid = new Map<number, string>();

  constructor(
    private fb: FormBuilder,
    private inventoryService: InventoryService,
    private messageService: MessageService,
    private confirmationService: ConfirmationService,
    private tenantService: TenantService
  ) {}

  ngOnInit(): void {
    this.initForm();
    this.adjustmentForm.get('adjType')!.valueChanges.subscribe(t => this.onTypeChanged(t));
    this.adjustmentForm.get('warehouseId')!.valueChanges.subscribe(() => this.loadStock());
    this.loadLookups();
    this.loadPendingApprovals();
  }

  // ── Initialise reactive form ───────────────────────────────────────────────
  private initForm(): void {
    this.adjustmentForm = this.fb.group({
      variantId:    [null, Validators.required],
      warehouseId:  [null, Validators.required],
      adjType:      [null, Validators.required],
      reason:       [null, Validators.required],
      referenceDoc: [''],
      qtyAdjusted:  [null, [Validators.required, Validators.min(-999999), this.nonZeroValidator]],
      unitCost:     [null],
      notes:        [''],
      batchNumber:  [''],
      expiryDate:   [null]
    });
  }

  // ── Two-level product/variant picker selection ──────────────────────────────
  onVariantSelected(sel: VariantPickerSelection): void {
    this.selectedProductName = sel.productName ?? '';
    this.selectedVariantSku  = sel.variantSku ?? '';
    this.selectedVariantName = sel.variantName ?? '';
    this.selectedVariantUuid = sel.variantUuid;
    this.selectedProductUuid = sel.productUuid;
    this.adjustmentForm.patchValue({ variantId: sel.variantId });
    this.adjustmentForm.get('variantId')!.markAsTouched();
    if (sel.purchasePrice != null) {
      this.adjustmentForm.patchValue({ unitCost: sel.purchasePrice }, { emitEvent: false });
    }
    this.checkMedicine(sel.variantUuid);
    this.loadStock();
  }

  // ── Type → reason, quantity direction ───────────────────────────────────────
  /** A different type clears the reason the old type implied; Damage and Count have an obvious one. */
  private onTypeChanged(type: string | null): void {
    const reason = this.adjustmentForm.get('reason')!;
    const implied = type === 'Damage' ? 'Damage' : type === 'Count' ? 'Count Variance' : null;
    reason.setValue(implied);
    reason.markAsUntouched();
    this.adjustmentForm.get('qtyAdjusted')!.updateValueAndValidity();
  }

  /** Write-off and Damage only ever take stock out: the clerk types how many, the sign is added here. */
  get removesOnly(): boolean {
    const t = this.adjustmentForm?.get('adjType')?.value;
    return t === 'Write-off' || t === 'Damage';
  }

  /** The signed quantity that is sent. */
  get signedQty(): number | null {
    const q = this.adjustmentForm.get('qtyAdjusted')?.value;
    if (q === null || q === undefined || q === '') return null;
    return this.removesOnly ? -Math.abs(Number(q)) : Number(q);
  }

  /** How much can still be taken out: the batch typed for a medicine, otherwise the product's available stock here. */
  get maxRemovable(): number | null {
    if (this.isMedicine) {
      const b = (this.adjustmentForm.get('batchNumber')?.value ?? '').trim().toLowerCase();
      if (!b) return null;
      return this.shelfBatches.find(x => x.batchNumber.toLowerCase() === b)?.quantity ?? 0;
    }
    return this.stock ? this.stock.available : null;
  }

  /** Why the quantity is not acceptable, or null. */
  get qtyProblem(): string | null {
    const q = this.signedQty;
    if (q === null || q >= 0) return null;
    const max = this.maxRemovable;
    if (max === null) return null;
    if (Math.abs(q) > max) {
      return max <= 0
        ? this.labels.get(this.isMedicine ? 'adjust.batchEmpty' : 'adjust.nothing')
        : this.labels.get(this.isMedicine ? 'adjust.onlyBatch' : 'adjust.only', { n: max });
    }
    return null;
  }

  pickBatch(b: ShelfBatch): void {
    this.adjustmentForm.patchValue({ batchNumber: b.batchNumber });
  }

  private loadStock(): void {
    const token = ++this.stockToken;
    this.stock = null;
    this.shelfBatches = [];
    const warehouseId = this.adjustmentForm.get('warehouseId')?.value as number | null;
    const variant = this.selectedVariantUuid;
    if (!variant || !warehouseId) return;
    this.isLoadingStock = true;
    this.inventoryService.getVariantStock(variant).subscribe({
      next: res => {
        if (token !== this.stockToken) return;
        const row = (res.result ?? []).find(w => w.warehouseId === warehouseId);
        this.stock = row ? { onHand: row.qtyOnHand, reserved: row.qtyReserved, available: row.qtyAvailable } : { onHand: 0, reserved: 0, available: 0 };
        this.isLoadingStock = false;
      },
      error: () => { if (token === this.stockToken) this.isLoadingStock = false; }
    });
    const wuuid = this._warehouseUuid.get(warehouseId);
    if (this.selectedProductUuid && wuuid && this.tenantService.hasFeature(PHARMACY_MODULE)) {
      this.inventoryService.getShelfBatches(this.selectedProductUuid, wuuid).subscribe({
        next: res => { if (token === this.stockToken) this.shelfBatches = (res.result?.batches ?? []).filter(b => b.variantUuid === variant && b.quantity > 0); },
        error: () => undefined
      });
    }
  }

  private checkMedicine(variantUuid: string | null): void {
    this.isMedicine = false;
    this.medicineCheckFor = variantUuid;
    this.adjustmentForm.patchValue({ batchNumber: '', expiryDate: null });
    if (!variantUuid || !this.tenantService.hasFeature(PHARMACY_MODULE)) return;
    this.inventoryService.getMedicineVariants([variantUuid]).subscribe({
      next: (res) => {
        if (this.medicineCheckFor === variantUuid) this.isMedicine = !!res.result?.includes(variantUuid);
      },
      // Without the answer the server still refuses a medicine adjusted without its batch, and says why.
      error: () => {}
    });
  }

  /** The day picked, as yyyy-MM-dd: an expiry date is a calendar date, not a moment. */
  private dayText(date: Date): string {
    const p = (n: number) => String(n).padStart(2, '0');
    return `${date.getFullYear()}-${p(date.getMonth() + 1)}-${p(date.getDate())}`;
  }

  private nonZeroValidator(control: AbstractControl): ValidationErrors | null {
    if (control.value === 0) {
      return { nonZero: true };
    }
    return null;
  }

  // ── Load pending approvals from API ───────────────────────────────────────
  loadPendingApprovals(): void {
    this.isLoadingPending = true;
    this.inventoryService.getAdjustments({ status: 'PENDING_APPROVAL', pageSize: 100 }).subscribe({
      next: (res) => {
        this.isLoadingPending = false;
        if (res.success && res.result) {
          this.pendingApprovals = res.result.data;
        }
      },
      error: () => { this.isLoadingPending = false; }
    });
  }

  // ── Load products + warehouses in parallel ─────────────────────────────────
  loadLookups(): void {
    this.isLoadingLookups = true;
    forkJoin({
      products:   this.inventoryService.getProducts({ activeOnly: true, pageSize: 500 }),
      warehouses: this.inventoryService.getWarehouses()
    }).subscribe({
      next: ({ products, warehouses }) => {
        if (products.success && products.result) {
          this.products = products.result.data;
        }

        if (warehouses.success && warehouses.result) {
          this.warehouseOptions = warehouses.result
            .filter(w => w.isActive)
            .map(w => ({ label: `${w.code} – ${w.name}`, value: w.id }));
          warehouses.result.forEach(w => { this._warehouseMap.set(w.id, w.name); this._warehouseUuid.set(w.id, w.uuid); });
        }

        const place = warehouses.result?.find(w => w.isActive && w.uuid === this.asked.warehouse);
        if (place) this.adjustmentForm.patchValue({ warehouseId: place.id });

        this.isLoadingLookups = false;
      },
      error: () => {
        this.isLoadingLookups = false;
        this.messageService.add({
          severity: 'warn',
          summary: this.labels.get('list.warning'),
          detail: this.labels.get('adjust.lookups')
        });
      }
    });
  }

  // ── Submit new adjustment ──────────────────────────────────────────────────
  onSubmit(): void {
    if (this.adjustmentForm.invalid) {
      this.adjustmentForm.markAllAsTouched();
      return;
    }

    if (this.qtyProblem) {
      this.adjustmentForm.get('qtyAdjusted')!.markAsTouched();
      return;
    }

    const raw = { ...this.adjustmentForm.value, qtyAdjusted: this.signedQty };
    const payload: CreateAdjustmentRequest = {
      variantId:    raw.variantId,
      warehouseId:  raw.warehouseId,
      adjType:      raw.adjType     || undefined,
      reason:       raw.reason      || undefined,
      referenceDoc: raw.referenceDoc || undefined,
      qtyAdjusted:  raw.qtyAdjusted,
      unitCost:     raw.unitCost    || undefined,
      notes:        raw.notes       || undefined,
      batchNumber:  this.isMedicine ? raw.batchNumber?.trim() || undefined : undefined,
      expiryDate:   this.isMedicine && raw.expiryDate && raw.qtyAdjusted > 0 ? this.dayText(raw.expiryDate) : undefined
    };

    this.isSubmitting = true;
    this.inventoryService.createAdjustment(payload).subscribe({
      next: (res) => {
        this.isSubmitting = false;
        if (!res.success) {
          this.messageService.add({
            severity: 'error',
            summary: this.labels.get('list.error'),
            detail: res.message || this.labels.get('list.notSaved')
          });
          return;
        }

        const result = res.result;
        // Build a StockAdjustmentModel-compatible object for the session history
        const newEntry: StockAdjustmentModel = {
          id: result.id,
          uuid: result.uuid,
          adjNumber: result.adjNumber,
          inventoryItemId: 0,
          variantId: raw.variantId,
          variantSku: this.selectedVariantSku,
          variantName: this.selectedVariantName,
          productName: this.selectedProductName,
          batchNumber: payload.batchNumber,
          warehouseId: raw.warehouseId,
          warehouseName: this._warehouseMap.get(raw.warehouseId) ?? '',
          adjType: raw.adjType,
          reason: raw.reason,
          referenceDoc: raw.referenceDoc,
          qtyBefore: 0,
          qtyAdjusted: raw.qtyAdjusted,
          qtyAfter: 0,
          unitCost: raw.unitCost,
          notes: raw.notes,
          status: result.status,
          createdDate: new Date().toISOString(),
          createdBy: 0
        };

        this.recentAdjustments.unshift(newEntry);

        if (result.status === 'PENDING_APPROVAL') {
          this.pendingApprovals.unshift(newEntry);
          this.messageService.add({
            severity: 'warn',
            summary: this.labels.get('list.saved'),
            detail: this.labels.get('adjust.sent', { number: result.adjNumber ?? '' })
          });
        } else {
          this.messageService.add({
            severity: 'success',
            summary: this.labels.get('list.saved'),
            detail: this.labels.get('adjust.done', { number: result.adjNumber ?? '' })
          });
        }

        // Keep product & warehouse selected; reset the rest
        this.adjustmentForm.patchValue({
          adjType:      null,
          reason:       null,
          referenceDoc: '',
          qtyAdjusted:  null,
          unitCost:     null,
          notes:        '',
          batchNumber:  '',
          expiryDate:   null
        });
        ['adjType','reason','qtyAdjusted'].forEach(f => this.adjustmentForm.get(f)?.markAsUntouched());
        this.loadStock();
      },
      error: (err) => {
        this.isSubmitting = false;
        this.messageService.add({
          severity: 'error',
          summary: this.labels.get('list.error'),
          detail: err.error?.message || this.labels.get('list.notSaved')
        });
      }
    });
  }

  // ── Approve ────────────────────────────────────────────────────────────────
  approveAdjustment(uuid: string): void {
    this.confirmationService.confirm({
      message: this.labels.get('adjust.approveText'),
      header: this.labels.get('adjust.approveTitle'),
      icon: 'pi pi-check-circle',
      acceptLabel: this.labels.get('adjust.approve'), rejectLabel: this.labels.get('common.cancel'),
      acceptButtonStyleClass: 'p-button-success',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => {
        this.isActioning = true;
        this.inventoryService.approveAdjustment(uuid).subscribe({
          next: (res) => {
            this.isActioning = false;
            if (res.success) {
              this._removePending(uuid);
              this._updateRecentStatus(uuid, 'APPROVED');
              this.messageService.add({
                severity: 'success',
                summary: this.labels.get('list.done'),
                detail: this.labels.get('adjust.approved')
              });
            } else {
              this.messageService.add({
                severity: 'error',
                summary: this.labels.get('list.error'),
                detail: res.message || this.labels.get('adjust.approveFailed')
              });
            }
          },
          error: (err) => {
            this.isActioning = false;
            this.messageService.add({
              severity: 'error',
              summary: this.labels.get('list.error'),
              detail: err.error?.message || this.labels.get('adjust.approveFailed')
            });
          }
        });
      }
    });
  }

  // ── Open reject dialog ─────────────────────────────────────────────────────
  openRejectDialog(uuid: string): void {
    this.selectedAdjustmentUuid = uuid;
    this.rejectReason = '';
    this.showRejectDialog = true;
  }

  // ── Submit reject ──────────────────────────────────────────────────────────
  submitReject(): void {
    if (!this.rejectReason.trim()) { return; }

    const payload: RejectAdjustmentRequest = { reason: this.rejectReason.trim() };
    this.isActioning = true;
    this.inventoryService.rejectAdjustment(this.selectedAdjustmentUuid, payload).subscribe({
      next: (res) => {
        this.isActioning = false;
        if (res.success) {
          this._removePending(this.selectedAdjustmentUuid);
          this._updateRecentStatus(this.selectedAdjustmentUuid, 'REJECTED');
          this.showRejectDialog = false;
          this.messageService.add({
            severity: 'info',
            summary: this.labels.get('list.done'),
            detail: this.labels.get('adjust.rejected')
          });
        } else {
          this.messageService.add({
            severity: 'error',
            summary: this.labels.get('list.error'),
            detail: res.message || this.labels.get('adjust.rejectFailed')
          });
        }
      },
      error: (err) => {
        this.isActioning = false;
        this.messageService.add({
          severity: 'error',
          summary: this.labels.get('list.error'),
          detail: err.error?.message || this.labels.get('adjust.rejectFailed')
        });
      }
    });
  }

  // ── Status severity helper ─────────────────────────────────────────────────
  getStatusSeverity(status: string): 'success' | 'warn' | 'danger' | 'info' | 'secondary' {
    switch (status) {
      case 'PENDING_APPROVAL': return 'warn';
      case 'AUTO_APPROVED':    return 'success';
      case 'APPROVED':         return 'success';
      case 'REJECTED':         return 'danger';
      default:                 return 'secondary';
    }
  }

  // ── Convenience accessor ───────────────────────────────────────────────────
  get f() { return this.adjustmentForm.controls; }

  // ── Private helpers ────────────────────────────────────────────────────────
  private _removePending(uuid: string): void {
    this.pendingApprovals = this.pendingApprovals.filter(a => a.uuid !== uuid);
  }

  private _updateRecentStatus(uuid: string, status: string): void {
    const item = this.recentAdjustments.find(a => a.uuid === uuid);
    if (item) { item.status = status; }
  }
}
