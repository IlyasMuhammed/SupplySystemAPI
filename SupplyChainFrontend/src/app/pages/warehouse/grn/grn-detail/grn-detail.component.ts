import { Component, OnInit } from '@angular/core';
import { toDateOnly, fromDateOnly } from '../../../../shared/date-only';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { FormsModule, ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { TableModule } from 'primeng/table';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { InputNumberModule } from 'primeng/inputnumber';
import { ToggleButtonModule } from 'primeng/togglebutton';
import { MessageModule } from 'primeng/message';
import { TextareaModule } from 'primeng/textarea';
import { TooltipModule } from 'primeng/tooltip';
import { DropdownModule } from 'primeng/dropdown';
import { CalendarModule } from 'primeng/calendar';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { MessageService, ConfirmationService } from 'primeng/api';
import {
  WarehouseService, GrnDetailModel, GrnLineModel, UpdateGrnLineRequest, InspectGrnLineRequest
} from '../../../../services/warehouse.service';
import { InventoryService, WarehouseModel, ProductListItemModel } from '../../../../services/inventory.service';
import { ReportsService, AuditLogItemModel } from '../../../../services/reports.service';
import { ProgressSpinnerModule } from 'primeng/progressspinner';
import { TimelinePanelComponent } from '../../../../shared/timeline-panel/timeline-panel.component';
import { AttachmentListComponent } from '../../../../shared/attachment-list/attachment-list.component';
import { AttachmentService } from '../../../../services/attachment.service';
import { ProductVariantPickerComponent, VariantPickerSelection } from '../../../../shared/product-variant-picker/product-variant-picker.component';
import { AllocationService, AllocationRunResult } from '../../../../services/allocation.service';
import { AuthService } from '../../../service/auth.service';
import { firstValueFrom } from 'rxjs';
import { FLOW, FlowSection, FlowStage, flowStagesFrom } from '../../../../shared/flow';

export interface InspectionRowState {
  lineUuid: string;
  inspectionResult: string;
  qtyAccepted: number;
  qtyRejected: number;
  rejectionReason: string | null;
  inspectorRemarks: string;
  isSaving: boolean;
  isDirty: boolean;
}

@Component({
  selector: 'app-grn-detail',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule, ReactiveFormsModule,
    ButtonModule, TagModule, ToastModule, TableModule, DialogModule, MessageModule,
    InputTextModule, InputNumberModule, ToggleButtonModule,
    TextareaModule, TooltipModule, DropdownModule, CalendarModule, ConfirmDialogModule, ProgressSpinnerModule,
    TimelinePanelComponent, AttachmentListComponent, ProductVariantPickerComponent, ...FLOW
  ],
  templateUrl: './grn-detail.component.html',
  styleUrls: ['./grn-detail.component.scss'],
  providers: [MessageService, ConfirmationService]
})
export class GrnDetailComponent implements OnInit {
  // Was `line.productName || line.itemDescription` throughout this template — since
  // itemDescription already carries the full "Product — Variant" text (inherited from the PO
  // line at GRN creation), preferring the bare productName actively hid the variant whenever one
  // was linked. Prefer productName + variantName explicitly instead, so the variant always shows.
  lineDisplayName(line: { productName?: string; variantName?: string; itemDescription: string }): string {
    if (line.productName && line.variantName && line.variantName !== 'Default') {
      return `${line.productName} (${line.variantName})`;
    }
    return line.productName || line.itemDescription;
  }

  uuid = '';
  showTimeline = false;
  grn: GrnDetailModel | null = null;
  isLoading = true;
  warehouses: WarehouseModel[] = [];

  // ── Edit line dialog ──────────────────────────────────────────────────────
  showLineDialog  = false;
  editingLine: GrnLineModel | null = null;
  lineForm!: FormGroup;
  isSavingLine = false;

  // ── Link catalogue product/variant dialog ─────────────────────────────────
  showLinkProductDialog = false;
  linkingLine: GrnLineModel | null = null;
  products: ProductListItemModel[] = [];
  /** What is typed in the product box is searched on the server: a catalogue can run to thousands. */
  readonly productSearch = { activeOnly: true };
  selectedVariantUuid: string | null = null;
  isLoadingProducts = false;
  isLinkingProduct = false;

  qcResultOptions = [
    { label: 'Pass',    value: 'PASS' },
    { label: 'Fail',    value: 'FAIL' },
    { label: 'Partial', value: 'PARTIAL' }
  ];

  inspectionResultOptions = [
    { label: 'Pass',         value: 'Pass' },
    { label: 'Fail',         value: 'Fail' },
    { label: 'Partial Pass', value: 'PartialPass' }
  ];

  rejectionReasonOptions = [
    { label: 'Damaged',      value: 'Damaged' },
    { label: 'Wrong item',   value: 'Wrong item' },
    { label: 'Short expiry', value: 'Short expiry' },
    { label: 'Over qty',     value: 'Over qty' }
  ];

  // ── Inspection grid state ─────────────────────────────────────────────────
  inspectionRows: InspectionRowState[] = [];

  // ── QC Confirm dialog ─────────────────────────────────────────────────────
  showQcConfirmDialog = false;
  qcConfirmNotes      = '';
  isQcConfirming      = false;

  // ── QC Reject dialog ──────────────────────────────────────────────────────
  showQcRejectDialog = false;
  qcRejectReason     = '';
  isQcRejecting      = false;

  // ── Finance Approve dialog ────────────────────────────────────────────────
  showFinanceApproveDialog = false;
  isFinanceApproving       = false;

  // ── Finance Reject dialog ─────────────────────────────────────────────────
  showFinanceRejectDialog = false;
  financeRejectReason     = '';
  isFinanceRejecting      = false;

  // ── IM Approve dialog ─────────────────────────────────────────────────────
  showApproveDialog = false;
  approveRemarks    = '';
  isApproving       = false;

  // ── IM Reject dialog ──────────────────────────────────────────────────────
  showRejectDialog = false;
  rejectReason     = '';
  isRejecting      = false;

  // ── Submit ────────────────────────────────────────────────────────────────
  isSubmitting = false;

  isDeleting = false;

  // ── Audit Trail ───────────────────────────────────────────────────────────
  auditTrail: AuditLogItemModel[] = [];
  isLoadingAudit = false;
  showAuditTrail = false;

  // ── A31 C10 §12.3 Location 3 — a receipt no longer runs allocation by itself, so an approved
  // GRN prompts for it here, scoped to the variants this GRN actually received. Deliberately no
  // "already ran" flag hiding the button — running allocation again is harmless (it only ever
  // evaluates open demand against what's actually on the shelf), and hiding it based on in-memory
  // state that vanishes on a reload was itself the bug users kept tripping over. The button always
  // stays; what changes is the result panel underneath it, which shows what actually happened.
  isRunningAllocation = false;
  lastAllocationResults: (AllocationRunResult & { materialName: string })[] | null = null;
  lastAllocationFailures: { materialName: string; message: string }[] = [];

  constructor(
    private route: ActivatedRoute,
    private router: Router,
    private warehouseService: WarehouseService,
    private inventoryService: InventoryService,
    private reportsService: ReportsService,
    private allocationService: AllocationService,
    private authService: AuthService,
    private messageService: MessageService,
    private confirmationService: ConfirmationService,
    private fb: FormBuilder,
    private attachmentService: AttachmentService
  ) {}

  resolveImageUrl(url: string): string {
    return this.attachmentService.resolveUrl(url);
  }

  ngOnInit() {
    this.inventoryService.getWarehouses().subscribe({
      next: res => { if (res.success) this.warehouses = res.result; }
    });
    this.route.params.subscribe(p => { this.uuid = p['uuid']; this.load(); });
    this.lineForm = this.fb.group({
      qtyReceived:     [0, [Validators.required, Validators.min(0)]],
      qtyAccepted:     [0, [Validators.required, Validators.min(0)]],
      qtyRejected:     [0, [Validators.min(0)]],
      rejectionReason: [null],
      batchNumber:     [''],
      expiryDate:      [null],
      unitCost:        [null],
      // No silent default — Pass/Fail/Partial has to be a choice the receiving clerk actually
      // makes, not a value that was already sitting there if they saved without looking at it.
      qcResult:        [null, Validators.required]
    });
  }

  load() {
    this.isLoading = true;
    this.lastAllocationResults = null;
    this.lastAllocationFailures = [];
    this.warehouseService.getGrnById(this.uuid).subscribe({
      next: (res) => {
        this.isLoading = false;
        this.grn = res.success ? res.result : null;
        if (this.grn) this.initInspectionRows();
      },
      error: () => {
        this.isLoading = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load GRN.' });
      }
    });
  }

  // ── A31 C10 — run allocation for this receipt ────────────────────────────────

  get canRunAllocation(): boolean {
    return this.grn?.status === 'APPROVED' && !this.grn?.allocationRunAt
      && this.authService.hasPermission('ALLOCATION_RUN');
  }

  private get receivedVariantUuids(): string[] {
    if (!this.grn) return [];
    return [...new Set(this.grn.lines.filter(l => l.variantUuid && l.qtyAccepted > 0).map(l => l.variantUuid!))];
  }

  private materialNameFor(variantUuid: string): string {
    const line = this.grn?.lines.find(l => l.variantUuid === variantUuid);
    return line ? this.lineDisplayName(line) : variantUuid;
  }

  async runAllocation(): Promise<void> {
    if (!this.grn || this.isRunningAllocation) return;
    const variants = this.receivedVariantUuids;
    if (variants.length === 0) return;

    this.isRunningAllocation = true;
    this.lastAllocationResults = null;
    this.lastAllocationFailures = [];

    // Sequential, not one HTTP call per variant fired in parallel — running them all at once
    // against the same warehouse invites exactly the kind of transient contention (lock waits,
    // concurrency-retry exhaustion) that showed up as "1 of 2 completed; the rest failed" with no
    // way to tell why. A GRN has few enough lines that this costs nothing perceptible.
    const results: (AllocationRunResult & { materialName: string })[] = [];
    const failures: { materialName: string; message: string }[] = [];
    for (const v of variants) {
      try {
        const res = await firstValueFrom(this.allocationService.run(v, this.grn.warehouseUuid));
        if (res.result) results.push({ ...res.result, materialName: this.materialNameFor(v) });
      } catch (err: any) {
        failures.push({ materialName: this.materialNameFor(v), message: err?.error?.message || err?.message || 'Unknown error' });
      }
    }

    this.isRunningAllocation = false;
    this.lastAllocationResults = results;
    this.lastAllocationFailures = failures;

    // The result panel below the button is the real, checkable answer to "did this do anything" —
    // this toast is just the short version of the same numbers.
    const reserved = results.reduce((s, r) => s + r.quantityReserved, 0);
    const stillShort = results.reduce((s, r) => s + r.shortage, 0);

    if (failures.length === 0) {
      if (reserved > 0) {
        this.messageService.add({ severity: 'success', summary: 'Allocation run', detail: `Reserved ${reserved} unit${reserved === 1 ? '' : 's'} across ${results.length} material${results.length === 1 ? '' : 's'}.${stillShort > 0 ? ` ${stillShort} still short — nothing available yet.` : ''}` });
      } else {
        // A "successful" run that reserved nothing is not obviously good news — say so plainly
        // instead of a generic "success" that reads as "it worked" when nothing actually moved.
        this.messageService.add({ severity: 'info', summary: 'Nothing to reserve', detail: `Allocation ran for ${results.length} material${results.length === 1 ? '' : 's'} but held nothing — see the details below for why (no open demand, or stock already spoken for elsewhere).` });
      }
    } else {
      const names = failures.map(f => f.materialName);
      const detail = `${results.length} of ${variants.length} allocation runs completed. Failed: ${names.join(', ')} — ${failures[0].message}`;
      this.messageService.add({ severity: 'warn', summary: results.length > 0 ? 'Partly done' : 'Not done', detail, sticky: true });
    }

    // Only record "done" once every variant actually went through — a partial failure leaves
    // the button up so the user can retry, rather than quietly hiding an unresolved one.
    if (failures.length === 0) {
      this.warehouseService.markAllocationRun(this.grn.uuid).subscribe({
        next: () => { if (this.grn) this.grn.allocationRunAt = new Date().toISOString(); }
      });
    }
  }

  getWarehouseName(uuid?: string | null): string {
    if (!uuid) return '—';
    const w = this.warehouses.find(wh => wh.uuid === uuid);
    return w ? `${w.name} (${w.code})` : uuid;
  }

  private initInspectionRows() {
    this.inspectionRows = (this.grn?.lines ?? []).map(l => ({
      lineUuid:         l.uuid,
      inspectionResult: l.inspectionResult ?? '',
      qtyAccepted:      l.qtyAccepted,
      qtyRejected:      l.qtyRejected,
      rejectionReason:  l.rejectionReason ?? null,
      inspectorRemarks: l.inspectorRemarks ?? '',
      isSaving:         false,
      isDirty:          false
    }));
  }

  // ── Edit line ─────────────────────────────────────────────────────────────

  openLineDialog(line: GrnLineModel) {
    this.editingLine = line;
    this.lineForm.patchValue({
      qtyReceived:     line.qtyReceived,
      qtyAccepted:     line.qtyAccepted,
      qtyRejected:     line.qtyRejected,
      rejectionReason: line.rejectionReason ?? null,
      batchNumber:     line.batchNumber     || '',
      expiryDate:      line.expiryDate ? fromDateOnly(line.expiryDate) : null,
      unitCost:        line.unitCost        ?? null,
      qcResult:        line.qcResult        || null
    });
    this.showLineDialog = true;
  }

  saveLineChanges() {
    if (this.lineForm.invalid || !this.editingLine || !this.grn) return;
    this.isSavingLine = true;
    const v = this.lineForm.value;
    const req: UpdateGrnLineRequest = {
      qtyReceived:     v.qtyReceived,
      qtyAccepted:     v.qtyAccepted,
      qtyRejected:     v.qtyRejected,
      rejectionReason: v.rejectionReason || undefined,
      batchNumber:     v.batchNumber     || undefined,
      expiryDate:      v.expiryDate instanceof Date ? toDateOnly(v.expiryDate) : v.expiryDate || undefined,
      unitCost:        v.unitCost        ?? undefined,
      qcResult:        v.qcResult        || undefined
    };
    this.warehouseService.updateGrnLine(this.grn.uuid, this.editingLine.uuid, req).subscribe({
      next: (res) => {
        this.isSavingLine = false;
        if (res.success) {
          this.messageService.add({ severity: 'success', summary: 'Updated', detail: 'Line updated.' });
          this.showLineDialog = false;
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isSavingLine = false;
        this.messageService.add({ severity: 'error', summary: 'Error',
          detail: err?.error?.message || 'Failed to update line.' });
      }
    });
  }

  // ── Link catalogue product/variant (recovery path — any time before a terminal state) ──

  get canLinkProduct(): boolean {
    return this.grn?.status !== 'APPROVED' && this.grn?.status !== 'REJECTED';
  }

  openLinkProductDialog(line: GrnLineModel) {
    this.linkingLine = line;
    this.selectedVariantUuid = null;
    this.showLinkProductDialog = true;
    if (this.products.length === 0) {
      this.isLoadingProducts = true;
      this.inventoryService.getProducts({ activeOnly: true, pageSize: 500 }).subscribe({
        next: (res) => { this.isLoadingProducts = false; this.products = res.success ? res.result.data : []; },
        error: () => { this.isLoadingProducts = false; }
      });
    }
  }

  onLinkVariantSelected(sel: VariantPickerSelection) {
    this.selectedVariantUuid = sel.variantUuid;
  }

  saveProductLink() {
    if (!this.grn || !this.linkingLine || !this.selectedVariantUuid) return;
    this.isLinkingProduct = true;
    this.warehouseService.linkGrnLineVariant(this.grn.uuid, this.linkingLine.uuid, this.selectedVariantUuid).subscribe({
      next: (res) => {
        this.isLinkingProduct = false;
        if (res.success) {
          this.messageService.add({ severity: 'success', summary: 'Linked', detail: 'Catalogue variant linked.' });
          this.showLinkProductDialog = false;
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isLinkingProduct = false;
        this.messageService.add({ severity: 'error', summary: 'Error',
          detail: err?.error?.message || 'Failed to link variant.' });
      }
    });
  }

  // ── Submit (DRAFT → PENDING_QC) ───────────────────────────────────────────

  submitGrn() {
    if (!this.grn) return;
    this.isSubmitting = true;
    this.warehouseService.submitGrn(this.grn.uuid).subscribe({
      next: (res) => {
        this.isSubmitting = false;
        if (res.success) {
          this.messageService.add({ severity: 'success', summary: 'Submitted', detail: 'GRN submitted for QC.' });
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isSubmitting = false;
        this.messageService.add({ severity: 'error', summary: 'Error',
          detail: err?.error?.message || 'Failed to submit GRN.' });
      }
    });
  }

  // ── QC Confirm (PENDING_QC → PENDING_FINANCE | PENDING_APPROVAL) ──────────

  openQcConfirmDialog() { this.qcConfirmNotes = ''; this.showQcConfirmDialog = true; }

  confirmQc() {
    if (!this.grn) return;
    this.isQcConfirming = true;
    this.warehouseService.qcConfirm(this.grn.uuid, { qcNotes: this.qcConfirmNotes || undefined }).subscribe({
      next: (res) => {
        this.isQcConfirming = false;
        if (res.success) {
          this.messageService.add({ severity: 'success', summary: 'QC Confirmed', detail: 'GRN moved to approval queue.' });
          this.showQcConfirmDialog = false;
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isQcConfirming = false;
        this.messageService.add({ severity: 'error', summary: 'Error',
          detail: err?.error?.message || 'QC confirmation failed.' });
      }
    });
  }

  // ── QC Reject (PENDING_QC → REJECTED) ────────────────────────────────────

  openQcRejectDialog() { this.qcRejectReason = ''; this.showQcRejectDialog = true; }

  confirmQcReject() {
    if (!this.grn || !this.qcRejectReason.trim()) return;
    this.isQcRejecting = true;
    this.warehouseService.qcReject(this.grn.uuid, { reason: this.qcRejectReason }).subscribe({
      next: (res) => {
        this.isQcRejecting = false;
        if (res.success) {
          this.messageService.add({ severity: 'warn', summary: 'QC Rejected', detail: 'GRN has been rejected.' });
          this.showQcRejectDialog = false;
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isQcRejecting = false;
        this.messageService.add({ severity: 'error', summary: 'Error',
          detail: err?.error?.message || 'QC rejection failed.' });
      }
    });
  }

  // ── Finance Approve (PENDING_FINANCE → PENDING_APPROVAL) ─────────────────

  openFinanceApproveDialog() { this.showFinanceApproveDialog = true; }

  confirmFinanceApprove() {
    if (!this.grn) return;
    this.isFinanceApproving = true;
    this.warehouseService.financeApprove(this.grn.uuid).subscribe({
      next: (res) => {
        this.isFinanceApproving = false;
        if (res.success) {
          this.messageService.add({ severity: 'success', summary: 'Finance Approved', detail: 'GRN sent to Inventory Manager.' });
          this.showFinanceApproveDialog = false;
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isFinanceApproving = false;
        this.messageService.add({ severity: 'error', summary: 'Error',
          detail: err?.error?.message || 'Finance approval failed.' });
      }
    });
  }

  // ── Finance Reject (PENDING_FINANCE → REJECTED) ───────────────────────────

  openFinanceRejectDialog() { this.financeRejectReason = ''; this.showFinanceRejectDialog = true; }

  confirmFinanceReject() {
    if (!this.grn || !this.financeRejectReason.trim()) return;
    this.isFinanceRejecting = true;
    this.warehouseService.financeReject(this.grn.uuid, { reason: this.financeRejectReason }).subscribe({
      next: (res) => {
        this.isFinanceRejecting = false;
        if (res.success) {
          this.messageService.add({ severity: 'warn', summary: 'Finance Rejected', detail: 'GRN has been rejected by Finance.' });
          this.showFinanceRejectDialog = false;
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isFinanceRejecting = false;
        this.messageService.add({ severity: 'error', summary: 'Error',
          detail: err?.error?.message || 'Finance rejection failed.' });
      }
    });
  }

  // ── IM Approve (PENDING_APPROVAL → APPROVED) ──────────────────────────────

  openApproveDialog() { this.approveRemarks = ''; this.showApproveDialog = true; }

  confirmApprove() {
    if (!this.grn) return;
    this.isApproving = true;
    this.warehouseService.approveGrn(this.grn.uuid, this.approveRemarks || undefined).subscribe({
      next: (res) => {
        this.isApproving = false;
        if (res.success) {
          this.messageService.add({ severity: 'success', summary: 'Approved', detail: 'GRN approved and stock updated.' });
          this.showApproveDialog = false;
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isApproving = false;
        this.messageService.add({ severity: 'error', summary: 'Error',
          detail: err?.error?.message || 'Approval failed.' });
      }
    });
  }

  // ── IM Reject (PENDING_APPROVAL → REJECTED + return order) ───────────────

  openRejectDialog() { this.rejectReason = ''; this.showRejectDialog = true; }

  confirmReject() {
    if (!this.grn || !this.rejectReason.trim()) return;
    this.isRejecting = true;
    this.warehouseService.rejectGrn(this.grn.uuid, { reason: this.rejectReason }).subscribe({
      next: (res) => {
        this.isRejecting = false;
        if (res.success) {
          this.messageService.add({ severity: 'warn', summary: 'Rejected', detail: 'GRN rejected. Supplier return order created.' });
          this.showRejectDialog = false;
          this.load();
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isRejecting = false;
        this.messageService.add({ severity: 'error', summary: 'Error',
          detail: err?.error?.message || 'Rejection failed.' });
      }
    });
  }

  // ── Delete (DRAFT only) ───────────────────────────────────────────────────

  confirmDelete() {
    if (!this.grn) return;
    this.confirmationService.confirm({
      message: `Delete GRN <strong>${this.grn.grnNumber}</strong>? This cannot be undone.`,
      header: 'Delete GRN',
      icon: 'pi pi-exclamation-triangle',
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.deleteGrn()
    });
  }

  deleteGrn() {
    if (!this.grn) return;
    this.isDeleting = true;
    this.warehouseService.deleteGrn(this.grn.uuid).subscribe({
      next: () => {
        this.isDeleting = false;
        this.messageService.add({ severity: 'success', summary: 'Deleted', detail: 'GRN deleted.' });
        setTimeout(() => this.router.navigate(['/portal/pages/warehouse/grn']), 1200);
      },
      error: (err) => {
        this.isDeleting = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: err?.error?.message || 'Failed to delete GRN.' });
      }
    });
  }

  // ── Inspection grid ───────────────────────────────────────────────────────

  onInspectionResultChange(row: InspectionRowState) {
    const line = this.grn?.lines.find(l => l.uuid === row.lineUuid);
    if (!line) return;
    switch (row.inspectionResult) {
      case 'Pass':
        row.qtyAccepted = line.qtyReceived;
        row.qtyRejected = 0;
        break;
      case 'Fail':
        row.qtyAccepted = 0;
        row.qtyRejected = line.qtyReceived;
        break;
      case 'PartialPass':
        // Leave as-is for manual entry
        break;
    }
    row.isDirty = true;
  }

  onInspectionQtyChange(row: InspectionRowState) {
    row.isDirty = true;
    if (!row.qtyRejected) row.rejectionReason = null;
  }

  saveInspection(row: InspectionRowState) {
    if (!this.grn || !row.inspectionResult) return;
    const line = this.grn.lines.find(l => l.uuid === row.lineUuid);
    if (!line) return;

    // Client-side PartialPass validation
    if (row.inspectionResult === 'PartialPass') {
      const sum = (row.qtyAccepted || 0) + (row.qtyRejected || 0);
      if (Math.abs(sum - line.qtyReceived) > 0.0001) {
        this.messageService.add({
          severity: 'warn', summary: 'Validation',
          detail: `Partial Pass: Qty Accepted (${row.qtyAccepted}) + Qty Rejected (${row.qtyRejected}) must equal Qty Received (${line.qtyReceived}).`
        });
        return;
      }
    }
    if ((row.qtyRejected || 0) > 0 && !row.rejectionReason) {
      this.messageService.add({ severity: 'warn', summary: 'Validation', detail: 'Rejection Reason is required when any quantity is rejected.' });
      return;
    }

    row.isSaving = true;
    const req: InspectGrnLineRequest = {
      inspectionResult: row.inspectionResult,
      qtyAccepted:      row.qtyAccepted      || 0,
      qtyRejected:      row.qtyRejected      || 0,
      rejectionReason:  row.rejectionReason  || undefined,
      inspectorRemarks: row.inspectorRemarks || undefined
    };
    this.warehouseService.inspectGrnLine(this.grn.uuid, row.lineUuid, req).subscribe({
      next: () => {
        row.isSaving = false;
        row.isDirty  = false;
        this.messageService.add({ severity: 'success', summary: 'Saved', detail: 'Inspection recorded.' });
        this.load();
      },
      error: (err) => {
        row.isSaving = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: err?.error?.message || 'Failed to save inspection.' });
      }
    });
  }

  getInspectionResultSeverity(r: string | undefined): 'success' | 'danger' | 'warn' | 'secondary' {
    switch (r) {
      case 'Pass':        return 'success';
      case 'Fail':        return 'danger';
      case 'PartialPass': return 'warn';
      default:            return 'secondary';
    }
  }

  getInspectionResultLabel(r: string | undefined): string {
    switch (r) {
      case 'Pass':        return 'Pass';
      case 'Fail':        return 'Fail';
      case 'PartialPass': return 'Partial Pass';
      case 'NotRequired': return 'Not Required';
      default:            return '—';
    }
  }

  get canInspect(): boolean {
    const s = this.grn?.status;
    return (s === 'PENDING_QC' || s === 'PENDING_APPROVAL') && (this.grn?.requiresInspection ?? false);
  }

  // Inspection requirement is decided per-line at PO creation — a GRN can mix lines that need
  // formal QC with lines that don't, so the editable inspection controls must be gated per row,
  // not just by the document-level canInspect flag.
  canInspectLine(line: GrnLineModel): boolean {
    return this.canInspect && line.requiresInspection;
  }

  // ── Status helpers ────────────────────────────────────────────────────────

  getStatusSeverity(s: string): 'success' | 'danger' | 'warn' | 'secondary' | 'info' | 'contrast' {
    switch (s) {
      case 'APPROVED':          return 'success';
      case 'PENDING_QC':        return 'info';
      case 'PENDING_FINANCE':   return 'warn';
      case 'PENDING_APPROVAL':  return 'info';
      case 'REJECTED':          return 'danger';
      case 'DRAFT':             return 'secondary';
      default:                  return 'secondary';
    }
  }

  getStatusLabel(s: string): string {
    const map: Record<string, string> = {
      DRAFT:            'Draft',
      PENDING_QC:       'Pending QC',
      PENDING_FINANCE:  'Pending Finance',
      PENDING_APPROVAL: 'Pending Approval',
      APPROVED:         'Approved',
      REJECTED:         'Rejected'
    };
    return map[s] ?? s;
  }

  get canEdit():          boolean { return this.grn?.status === 'DRAFT' && !this.canContinue; }
  /** Saved for later in Receive Stock: only that page knows the bill and the lines without an order. */
  get canContinue():      boolean { return this.grn?.status === 'DRAFT' && !!this.grn.fromReceiveStock; }
  get canSubmit():        boolean { return this.grn?.status === 'DRAFT' && !this.canContinue; }
  // A receiving-time Pass/Fail/Partial per line, distinct from the formal Inspection Results grid
  // below (which only exists once the GRN reaches PENDING_QC) — this is the one check that's
  // actually possible before submission, and nothing used to require it, so a GRN could go to QC
  // with every line still sitting at its untouched default and no one having looked at it.
  get checkedLineCount(): number { return this.grn?.lines.filter(l => !!l.qcResult).length ?? 0; }
  get hasUncheckedLines(): boolean {
    return (this.grn?.lines.some(l => !l.qcResult)) ?? false;
  }
  get canQcConfirm():     boolean { return this.grn?.status === 'PENDING_QC' && this.authService.hasPermission('GRN_QC_CONFIRM'); }
  // Any line still requiring inspection with no saved result (or a locally-edited-but-unsaved
  // row) would otherwise get silently auto-passed at full received quantity by the backend's
  // fallback — block the button so that can't happen from a forgotten "Save" click.
  get hasUninspectedLines(): boolean {
    if (!this.grn) return false;
    const unsavedLine = this.grn.lines.some(l => l.requiresInspection && !l.inspectionResult);
    const unsavedEdit = this.inspectionRows.some(r => r.isDirty);
    return unsavedLine || unsavedEdit;
  }
  get canQcReject():      boolean { return this.grn?.status === 'PENDING_QC' && this.authService.hasPermission('GRN_QC_CONFIRM'); }
  get canFinanceApprove():boolean { return this.grn?.status === 'PENDING_FINANCE'; }
  get canFinanceReject(): boolean { return this.grn?.status === 'PENDING_FINANCE'; }
  get canApprove():       boolean { return this.grn?.status === 'PENDING_APPROVAL' && this.authService.hasPermission('GRN_APPROVE'); }
  get canReject():        boolean { return this.grn?.status === 'PENDING_APPROVAL' && this.authService.hasPermission('GRN_APPROVE'); }

  // ── SMS Flow header: lifecycle stages + section anchors ────────────────────
  get stages(): FlowStage[] {
    const g = this.grn;
    if (!g) return [];
    const finance = !!g.financeApprovalRequired;
    const labels = finance ? ['Draft', 'QC', 'Finance', 'Approval', 'Approved'] : ['Draft', 'QC', 'Approval', 'Approved'];
    const at = (label: string) => labels.indexOf(label);
    if (g.status === 'REJECTED') {
      // Where it stopped: QC never confirmed → QC; finance never approved → Finance; otherwise final approval.
      const failedAt = !g.qcConfirmedAt ? at('QC') : finance && !g.financeApprovedAt ? at('Finance') : at('Approval');
      const subs = labels.map((_, i) => (i === failedAt ? 'Rejected' : null));
      return flowStagesFrom(labels, failedAt, { subs, failed: true });
    }
    const current: Record<string, number> = {
      DRAFT: at('Draft'), PENDING_QC: at('QC'), PENDING_FINANCE: at('Finance'), PENDING_APPROVAL: at('Approval'), APPROVED: labels.length
    };
    return flowStagesFrom(labels, current[g.status] ?? 0);
  }

  get sections(): FlowSection[] {
    return this.grn?.requiresInspection && this.grn.status !== 'DRAFT' ? this.sectionsWithInspection : this.sectionsPlain;
  }
  private readonly sectionsPlain: FlowSection[] = [
    { id: 'sec-lines', label: 'Lines' },
    { id: 'sec-details', label: 'Details' },
    { id: 'sec-files', label: 'Documents' },
    { id: 'sec-audit', label: 'Audit trail' }
  ];
  private readonly sectionsWithInspection: FlowSection[] = [
    this.sectionsPlain[0], { id: 'sec-inspection', label: 'Inspection' }, ...this.sectionsPlain.slice(1)
  ];

  get lf() { return this.lineForm.controls; }

  loadAuditTrail() {
    if (!this.grn) return;
    this.isLoadingAudit = true;
    this.reportsService.getEntityAuditTrail(this.grn.uuid, 'WAREHOUSE', 'GRN').subscribe({
      next: (res) => {
        this.isLoadingAudit = false;
        this.auditTrail = res.success && res.result?.data ? res.result.data : [];
        this.showAuditTrail = true;
      },
      error: () => { this.isLoadingAudit = false; }
    });
  }

  getAuditActionSeverity(action: string): 'success' | 'danger' | 'warn' | 'info' | 'secondary' {
    const m: Record<string, any> = {
      CREATE: 'info', UPDATE: 'secondary', DELETE: 'danger',
      SUBMIT: 'warn', INSPECT: 'info'
    };
    return m[action] ?? 'secondary';
  }
}
