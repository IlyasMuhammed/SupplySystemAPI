import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule, Router } from '@angular/router';
import { FormsModule, ReactiveFormsModule, FormBuilder, FormGroup, FormArray, Validators } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { DropdownModule } from 'primeng/dropdown';
import { InputNumberModule } from 'primeng/inputnumber';
import { AutoCompleteModule } from 'primeng/autocomplete';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { ProgressSpinnerModule } from 'primeng/progressspinner';
import { MessageModule } from 'primeng/message';
import { MessageService } from 'primeng/api';
import { AutoCompleteCompleteEvent } from 'primeng/autocomplete';
import { WarehouseService, CreateSroRequest, GrnDetailModel } from '../../../../services/warehouse.service';
import { InventoryService, WarehouseModel, ProductListItemModel, ShelfBatch } from '../../../../services/inventory.service';
import { TenantService } from '../../../service/tenant.service';
import { PHARMACY_MODULE } from '../../../../shared/medicine';
import { SupplierService } from '../../../../services/supplier.service';
import { FLOW } from '../../../../shared/flow';
import { DemandService, PoDetailModel } from '../../../../services/demand.service';

@Component({
  selector: 'app-sro-create',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule, ReactiveFormsModule,
    ButtonModule, InputTextModule, TextareaModule, DropdownModule,
    InputNumberModule, AutoCompleteModule, ToastModule, TooltipModule,
    ProgressSpinnerModule, MessageModule, ...FLOW
  ],
  templateUrl: './sro-create.component.html',
  styleUrls: ['./sro-create.component.scss'],
  providers: [MessageService]
})
export class SroCreateComponent implements OnInit {
  readonly Infinity = Infinity;

  form!: FormGroup;
  isSubmitting    = false;
  isLoadingLines  = false;
  linesSource: 'grn' | 'po' | 'manual' = 'manual';

  suppliers:  { label: string; value: string }[] = [];
  grns:       { label: string; value: string }[] = [];
  pos:        { label: string; value: string }[] = [];
  warehouses: { label: string; value: string }[] = [];

  // Product autocomplete state — one entry per line
  lineProductSelections: (ProductListItemModel | null)[] = [];
  productSuggestions: ProductListItemModel[] = [];
  // Max returnable qty per line — the GRN's accepted/received qty, or the PO's ordered qty.
  // Infinity for manual lines, where there's no source document to cap against.
  lineMaxQty: number[] = [];

  /** Pharmacy: a line's product and the batches of it on the chosen warehouse's shelf. */
  private shelf = new Map<FormGroup, { isMedicine: boolean; options: { label: string; value: string; batch: ShelfBatch }[] }>();

  sroTypeOptions = [
    { label: 'Post-Receipt Defect', value: 'POST_RECEIPT_DEFECT' },
    { label: 'Wrong Item',          value: 'WRONG_ITEM' },
    { label: 'Overdelivery',        value: 'OVERDELIVERY' }
  ];

  returnReasonOptions = [
    { label: 'Damaged',          value: 'DAMAGED' },
    { label: 'Defective',        value: 'DEFECTIVE' },
    { label: 'Wrong Item',       value: 'WRONG_ITEM' },
    { label: 'Wrong Quantity',   value: 'WRONG_QTY' },
    { label: 'Short Expiry',     value: 'SHORT_EXPIRY' },
    { label: 'Spec Mismatch',    value: 'SPEC_MISMATCH' },
    { label: 'Duplicate',        value: 'DUPLICATE' },
    { label: 'Quality Failure',  value: 'QUALITY_FAIL' },
    { label: 'Other',            value: 'OTHER' }
  ];

  constructor(
    private fb: FormBuilder,
    private router: Router,
    private warehouseService: WarehouseService,
    private inventoryService: InventoryService,
    private demandService: DemandService,
    private supplierService: SupplierService,
    private messageService: MessageService,
    private tenantService: TenantService
  ) {}

  get pharmacy(): boolean { return this.tenantService.hasFeature(PHARMACY_MODULE); }

  ngOnInit() {
    this.form = this.fb.group({
      supplierId:         ['', Validators.required],
      sroType:            ['POST_RECEIPT_DEFECT', Validators.required],
      originalGrnId:      [''],
      originalPoId:       [''],
      warehouseUuid:      ['', Validators.required],
      returnReason:       ['DAMAGED', Validators.required],
      returnReasonDetail: [''],
      notes:              [''],
      lines:              this.fb.array([this.newLine()])
    });
    this.lineProductSelections = [null];
    this.lineMaxQty = [Infinity];
    this.loadSuppliers();
    this.loadGrns();
    this.loadPos();
    this.loadWarehouses();
    this.form.get('warehouseUuid')!.valueChanges.subscribe(() => this.loadAllBatches());
  }

  // ── Pharmacy: batches ─────────────────────────────────────────────────────

  batchesOf(line: unknown) { return this.shelf.get(line as FormGroup) ?? null; }

  private loadAllBatches(): void {
    this.shelf.clear();
    for (const line of this.linesArray.controls as FormGroup[]) {
      if (!line.get('grnLineUuid')?.value) line.patchValue({ batchNumber: '' });
      this.loadBatches(line);
    }
  }

  private loadBatches(line: FormGroup): void {
    this.shelf.delete(line);
    const productUuid = line.get('productUuid')?.value;
    const warehouseUuid = this.form.getRawValue().warehouseUuid;
    // A goods receipt line already names its batch.
    if (!this.pharmacy || !productUuid || !warehouseUuid || (line.get('grnLineUuid')?.value && line.get('batchNumber')?.value)) return;
    this.inventoryService.getShelfBatches(productUuid, warehouseUuid).subscribe({
      next: (res) => {
        if (!res.result || line.get('productUuid')?.value !== productUuid) return;
        this.shelf.set(line, {
          isMedicine: res.result.isMedicine,
          options: res.result.batches.map(b => ({
            label: `${b.batchNumber} · ${b.expiryDate ? 'expires ' + b.expiryDate : 'no expiry date'} · ${b.quantity} in stock`,
            value: b.batchNumber,
            batch: b
          }))
        });
      },
      // Without the list the server still refuses a medicine returned without its batch, and says why.
      error: () => {}
    });
  }

  onBatchChange(line: unknown, batchNumber: string): void {
    const group = line as FormGroup;
    const picked = this.batchesOf(group)?.options.find(o => o.value === batchNumber)?.batch;
    group.patchValue({ variantUuid: picked?.variantUuid ?? '' });
  }

  // ── Dropdown loaders ──────────────────────────────────────────────────────

  loadSuppliers() {
    this.supplierService.getSuppliers({ status: 'ACTIVE', pageSize: 200 }).subscribe({
      next: (res) => {
        if (res.success && res.result?.data) {
          this.suppliers = res.result.data.map(s => ({ label: s.supplierName, value: s.uuid }));
        }
      }
    });
  }

  loadGrns() {
    this.warehouseService.getGrns({ status: 'APPROVED', pageSize: 200 }).subscribe({
      next: (res) => {
        const items = res.success && res.result?.data ? res.result.data : [];
        this.grns = [
          { label: '— None —', value: '' },
          ...items.map(g => ({ label: `${g.grnNumber} — ${g.supplierName}`, value: g.uuid }))
        ];
      }
    });
  }

  loadPos() {
    this.demandService.getPos({ status: 'APPROVED', pageSize: 200 }).subscribe({
      next: (res) => {
        const items = res.success && res.result?.data ? res.result.data : [];
        this.pos = [
          { label: '— None —', value: '' },
          ...items.map(p => ({ label: `${p.poNumber} — ${p.supplierName}`, value: p.uuid }))
        ];
      }
    });
  }

  loadWarehouses() {
    this.inventoryService.getWarehouses().subscribe({
      next: (res) => {
        const active = (res.result ?? []).filter((w: WarehouseModel) => w.isActive);
        this.warehouses = active.map(w => ({ label: `${w.name} (${w.code})`, value: w.uuid }));
      }
    });
  }

  // ── Product autocomplete ──────────────────────────────────────────────────

  searchProducts(event: AutoCompleteCompleteEvent) {
    const q = event.query?.trim();
    if (!q || q.length < 2) { this.productSuggestions = []; return; }
    this.inventoryService.getProducts({ search: q, pageSize: 20, activeOnly: true }).subscribe({
      next: (res) => {
        this.productSuggestions = res.success && res.result?.data ? res.result.data : [];
      },
      error: () => { this.productSuggestions = []; }
    });
  }

  onProductSelected(product: ProductListItemModel, lineIndex: number) {
    this.linesArray.at(lineIndex).patchValue({
      variantUuid:     '',
      batchNumber:     '',
      productUuid:     product.uuid,
      itemDescription: product.name,
      unitOfMeasure:   product.uomCode || '',
      unitCost:        product.defaultVariantPurchasePrice ?? null
    });
    this.loadBatches(this.linesArray.at(lineIndex) as FormGroup);
  }

  // p-inputNumber's own [max] only clamps on blur/Enter/Tab — while the user is actively typing,
  // it lets the raw keystrokes through unclamped (Validators.max still blocks submit, but the
  // field itself doesn't visibly stop them). Clamp live on every keystroke instead.
  onQtyInput(event: { value: string | number | null }, i: number) {
    const max = this.lineMaxQty[i];
    const value = typeof event.value === 'string' ? parseFloat(event.value) : event.value;
    if (value != null && !isNaN(value) && max < Infinity && value > max) {
      this.linesArray.at(i).get('qtyToReturn')?.setValue(max);
    }
  }

  onProductInputChange(value: any, i: number) {
    if (typeof value === 'string') {
      this.linesArray.at(i).patchValue({ itemDescription: value, productUuid: '', variantUuid: '', batchNumber: '' });
      this.shelf.delete(this.linesArray.at(i) as FormGroup);
    }
  }

  getProductDisplayName(p: ProductListItemModel | null): string {
    return p ? p.name : '';
  }

  // ── GRN selected → fetch lines + auto-fill warehouse ─────────────────────

  onGrnChange(uuid: string) {
    if (!uuid) {
      if (this.linesSource === 'grn') { this.resetToManualLine(); }
      this.form.get('warehouseUuid')?.enable();
      return;
    }
    this.isLoadingLines = true;
    this.warehouseService.getGrnById(uuid).subscribe({
      next: (res) => {
        this.isLoadingLines = false;
        if (res.success && res.result) {
          this.populateLinesFromGrn(res.result);
          if (!this.form.value.supplierId) {
            this.form.patchValue({ supplierId: res.result.supplierId });
          }
          if (res.result.poUuid) {
            this.form.patchValue({ originalPoId: res.result.poUuid });
          }
          if (res.result.warehouseUuid) {
            this.form.patchValue({ warehouseUuid: res.result.warehouseUuid });
            this.form.get('warehouseUuid')?.disable();
          }
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load GRN details.' });
        }
      },
      error: () => {
        this.isLoadingLines = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load GRN details.' });
      }
    });
  }

  populateLinesFromGrn(grn: GrnDetailModel) {
    const receivedLines = grn.lines.filter(l => l.qtyReceived > 0);
    if (!receivedLines.length) {
      this.messageService.add({ severity: 'warn', summary: 'No Lines', detail: 'This GRN has no received lines.' });
      return;
    }
    while (this.linesArray.length) this.linesArray.removeAt(0);
    this.lineProductSelections = [];
    this.lineMaxQty = [];
    receivedLines.forEach(l => {
      const maxQty = l.qtyAccepted > 0 ? l.qtyAccepted : l.qtyReceived;
      this.linesArray.push(this.fb.group({
        typed:           [false],
        grnLineUuid:     [l.uuid],
        poLineUuid:      [''],
        productUuid:     [l.productUuid || ''],
        variantUuid:     [this.pharmacy ? l.variantUuid || '' : ''],
        batchNumber:     [this.pharmacy ? l.batchNumber || '' : ''],
        itemDescription: [l.itemDescription, Validators.required],
        unitOfMeasure:   [l.unitOfMeasure || ''],
        qtyToReturn:     [maxQty,
                          [Validators.required, Validators.min(1), Validators.max(maxQty)]],
        returnReason:       [this.mapGrnReason(l.rejectionReason), Validators.required],
        // Keep the inspector's actual note — the category above is only a best-effort guess.
        returnReasonDetail: [l.rejectionReason || ''],
        condition:       [''],
        unitCost:        [l.unitCost ?? null]
      }));
      this.lineProductSelections.push({ name: l.itemDescription } as any);
      this.lineMaxQty.push(maxQty);
    });
    this.linesSource = 'grn';
    this.loadAllBatches();

    // The header-level Return Reason defaults to 'Damaged' and stays there unless the user
    // remembers to also change it — meanwhile every line above got a real, GRN-derived reason.
    // Sync the header to the most common per-line reason, and the header detail to the actual
    // inspector notes, so the SRO list (which only shows these two header fields) reflects what
    // actually happened instead of the untouched default.
    const distinctNotes = [...new Set(receivedLines.map(l => l.rejectionReason).filter((n): n is string => !!n))];
    this.form.patchValue({
      returnReason: this.mostCommonReason(receivedLines),
      returnReasonDetail: distinctNotes.join('; ')
    });
  }

  private mostCommonReason(lines: GrnDetailModel['lines']): string {
    const counts = new Map<string, number>();
    for (const l of lines) {
      const reason = this.mapGrnReason(l.rejectionReason);
      counts.set(reason, (counts.get(reason) ?? 0) + 1);
    }
    let best = 'OTHER', bestCount = 0;
    for (const [reason, count] of counts) {
      if (count > bestCount) { best = reason; bestCount = count; }
    }
    return best;
  }

  // ── PO selected → fetch lines ─────────────────────────────────────────────

  onPoChange(uuid: string) {
    if (!uuid) {
      if (this.linesSource === 'po') { this.resetToManualLine(); }
      return;
    }
    if (this.form.value.originalGrnId) return;

    this.isLoadingLines = true;
    this.demandService.getPoById(uuid).subscribe({
      next: (res) => {
        this.isLoadingLines = false;
        if (res.success && res.result) {
          this.populateLinesFromPo(res.result);
          if (!this.form.value.supplierId) {
            this.form.patchValue({ supplierId: res.result.supplierId });
          }
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load PO details.' });
        }
      },
      error: () => {
        this.isLoadingLines = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load PO details.' });
      }
    });
  }

  populateLinesFromPo(po: PoDetailModel) {
    if (!po.lines.length) {
      this.messageService.add({ severity: 'warn', summary: 'No Lines', detail: 'This PO has no lines.' });
      return;
    }
    while (this.linesArray.length) this.linesArray.removeAt(0);
    this.lineProductSelections = [];
    this.lineMaxQty = [];
    po.lines.forEach(l => {
      this.linesArray.push(this.fb.group({
        typed:           [false],
        grnLineUuid:     [''],
        // Pharmacy: the order line says which product this is, so dispatch can take it off the shelf.
        poLineUuid:      [this.pharmacy ? l.uuid : ''],
        productUuid:     [this.pharmacy ? l.productUuid || '' : ''],
        variantUuid:     [this.pharmacy ? l.variantUuid || '' : ''],
        batchNumber:     [''],
        itemDescription: [l.itemDescription, Validators.required],
        unitOfMeasure:   [l.unitOfMeasure || ''],
        qtyToReturn:     [l.quantity, [Validators.required, Validators.min(1), Validators.max(l.quantity)]],
        returnReason:    ['DAMAGED', Validators.required],
        condition:       [''],
        unitCost:        [l.unitPrice ?? null]
      }));
      this.lineProductSelections.push({ name: l.itemDescription } as any);
      this.lineMaxQty.push(l.quantity);
    });
    this.linesSource = 'po';
    this.loadAllBatches();
  }

  // ── Helpers ───────────────────────────────────────────────────────────────

  // QC rejection notes are free text typed by an inspector (e.g. "cracked screen", "torn box",
  // "customer ordered blue, got red") — not one of our fixed reason codes. Matching against a
  // narrow keyword set and defaulting anything unmatched to DAMAGED meant almost every note that
  // didn't literally contain the word "damage" got mislabeled as Damaged. Default to OTHER
  // instead — an honest "couldn't classify" rather than a specific, often wrong, claim.
  private mapGrnReason(reason?: string): string {
    if (!reason) return 'OTHER';
    const r = reason.toLowerCase();
    if (r.includes('wrong item') || r.includes('incorrect item'))    return 'WRONG_ITEM';
    if (r.includes('expiry') || r.includes('expired'))               return 'SHORT_EXPIRY';
    if (r.includes('over') || r.includes('excess') || r.includes('extra')) return 'WRONG_QTY';
    if (r.includes('duplicate'))                                      return 'DUPLICATE';
    if (r.includes('spec') || r.includes('mismatch'))                 return 'SPEC_MISMATCH';
    if (r.includes('quality') || r.includes('fail'))                  return 'QUALITY_FAIL';
    if (r.includes('defect') || r.includes('broken') || r.includes('crack')) return 'DEFECTIVE';
    if (r.includes('damage') || r.includes('torn') || r.includes('dent') || r.includes('leak')) return 'DAMAGED';
    return 'OTHER';
  }

  resetToManualLine() {
    while (this.linesArray.length) this.linesArray.removeAt(0);
    this.linesArray.push(this.newLine());
    this.lineProductSelections = [null];
    this.lineMaxQty = [Infinity];
    this.linesSource = 'manual';
  }

  get linesArray(): FormArray { return this.form.get('lines') as FormArray; }

  newLine(): FormGroup {
    return this.fb.group({
      typed:           [true],
      grnLineUuid:     [''],
      poLineUuid:      [''],
      productUuid:     [''],
      variantUuid:     [''],
      batchNumber:     [''],
      itemDescription: ['', Validators.required],
      unitOfMeasure:   [''],
      qtyToReturn:     [1, [Validators.required, Validators.min(1)]],
      returnReason:    ['DAMAGED', Validators.required],
      condition:       [''],
      unitCost:        [null]
    });
  }

  addLine() {
    this.linesArray.push(this.newLine());
    this.lineProductSelections.push(null);
    this.lineMaxQty.push(Infinity);
  }

  removeLine(i: number) {
    if (this.linesArray.length > 1) {
      this.linesArray.removeAt(i);
      this.lineProductSelections.splice(i, 1);
      this.lineMaxQty.splice(i, 1);
    }
  }

  submit() {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    this.isSubmitting = true;
    const v = this.form.getRawValue();
    const supplierLabel = this.suppliers.find(s => s.value === v.supplierId)?.label ?? '';
    const req: CreateSroRequest = {
      supplierId:         v.supplierId,
      supplierName:       supplierLabel,
      sroType:            v.sroType,
      originalGrnId:      v.originalGrnId      || undefined,
      originalPoId:       v.originalPoId       || undefined,
      warehouseUuid:      v.warehouseUuid       || undefined,
      returnReason:       v.returnReason,
      returnReasonDetail: v.returnReasonDetail  || undefined,
      notes:              v.notes               || undefined,
      lines: (v.lines as any[]).map(l => ({
        grnLineUuid:        l.grnLineUuid        || undefined,
        poLineUuid:         l.poLineUuid         || undefined,
        productUuid:        l.productUuid        || undefined,
        variantUuid:        l.variantUuid        || undefined,
        batchNumber:        l.batchNumber        || undefined,
        itemDescription:    l.itemDescription,
        unitOfMeasure:      l.unitOfMeasure       || undefined,
        qtyToReturn:        l.qtyToReturn,
        returnReason:       l.returnReason,
        returnReasonDetail: l.returnReasonDetail  || undefined,
        condition:          l.condition           || undefined,
        unitCost:           l.unitCost            ?? undefined
      }))
    };
    this.warehouseService.createSro(req).subscribe({
      next: (res) => {
        this.isSubmitting = false;
        if (res.success) {
          this.messageService.add({ severity: 'success', summary: 'Created', detail: 'Supplier return order created successfully.' });
          setTimeout(() => {
            this.router.navigate(res.result
              ? ['/portal/pages/warehouse/sro', res.result]
              : ['/portal/pages/warehouse/sro']);
          }, 1200);
        } else {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message });
        }
      },
      error: (err) => {
        this.isSubmitting = false;
        const detail = err?.error?.result?.exceptionMessage
          || err?.error?.message
          || 'Failed to create supplier return order.';
        this.messageService.add({ severity: 'error', summary: 'Error', detail, life: 8000 });
      }
    });
  }

  get f() { return this.form.controls; }
}
