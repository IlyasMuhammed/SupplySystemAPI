import { Component, OnInit, OnDestroy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { ReactiveFormsModule, FormBuilder, FormGroup, FormArray, Validators } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { InputNumberModule } from 'primeng/inputnumber';
import { DropdownModule } from 'primeng/dropdown';
import { CalendarModule } from 'primeng/calendar';
import { DividerModule } from 'primeng/divider';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { MessageModule } from 'primeng/message';
import { ProgressSpinnerModule } from 'primeng/progressspinner';
import { MessageService } from 'primeng/api';
import { Subscription } from 'rxjs';
import { DemandService, CreateQuotationRequest, PrListItemModel, PoListItemModel } from '../../../../services/demand.service';
import { InventoryService, ProductListItemModel } from '../../../../services/inventory.service';
import { SupplierService } from '../../../../services/supplier.service';
import { RfqPrefill, parseRfqPrefill } from './quotation-prefill';
import { AttachmentListComponent } from '../../../../shared/attachment-list/attachment-list.component';
import { ProductVariantPickerComponent, VariantPickerSelection } from '../../../../shared/product-variant-picker/product-variant-picker.component';
import { FLOW } from '../../../../shared/flow';

@Component({
  selector: 'app-quotation-create',
  standalone: true,
  imports: [
    CommonModule, RouterModule, ReactiveFormsModule,
    ButtonModule, CardModule, InputTextModule, TextareaModule,
    InputNumberModule, DropdownModule, CalendarModule,
    DividerModule, ToastModule, TooltipModule, MessageModule, ProgressSpinnerModule, AttachmentListComponent,
    ProductVariantPickerComponent,
    ...FLOW
  ],
  templateUrl: './quotation-create.component.html',
  styleUrls: ['./quotation-create.component.scss'],
  providers: [MessageService]
})
export class QuotationCreateComponent implements OnInit, OnDestroy {
  form!: FormGroup;
  isSubmitting  = false;
  loadingPrLines = false;
  minDate = new Date();

  // Generated once per page load so attachments uploaded before save can be linked to the
  // eventual Quotation (which is created with this same UUID on submit).
  readonly quotationUuid = crypto.randomUUID();

  // ── Product catalogue ─────────────────────────────────────────────────────
  products: ProductListItemModel[] = [];
  /** What is typed in the product box is searched on the server: a catalogue can run to thousands. */
  readonly productSearch = { activeOnly: true };
  loadingProducts = false;

  // ── PR dropdown ───────────────────────────────────────────────────────────
  prOptions: { label: string; value: string }[] = [];
  loadingPrs = false;
  selectedPrLabel: string | null = null;

  // ── PO dropdown ───────────────────────────────────────────────────────────
  poOptions: { label: string; value: string }[] = [];
  loadingPos = false;
  selectedPoLabel: string | null = null;

  sourceTypeOptions = [
    { label: 'Standalone (no linked PR/PO)', value: 'STANDALONE' },
    { label: 'Linked to Purchase Requisition', value: 'PR' },
    { label: 'Linked to Purchase Order',       value: 'PO' }
  ];

  // UOM options from FSD Section 6.5 — kept identical across every line-item form (PR/Quotation/PO)
  // so a value copied from one document's lines always matches an option in the next.
  uomOptions = [
    { label: 'Each (EA)',    value: 'EA'   },
    { label: 'Kilogram (KG)', value: 'KG'  },
    { label: 'Litre (LTR)',  value: 'LTR'  },
    { label: 'Box (BOX)',    value: 'BOX'  },
    { label: 'Set (SET)',    value: 'SET'  },
    { label: 'Meter (MTR)',  value: 'MTR'  },
    { label: 'Packet (PKT)', value: 'PKT'  },
    { label: 'Pair (PAIR)',  value: 'PAIR' }
  ];

  private subs = new Subscription();

  // A46 C2 - values handed over by PO line Create RFQ (and the spec's aliases); all stay editable.
  prefill: RfqPrefill = parseRfqPrefill(null);
  supplierOptions: { label: string; value: string }[] = [];
  loadingSuppliers = false;
  /** True once a valid supplier arrived by query string; stays on so clearing it does not remove the field. */
  showSupplierField = false;

  constructor(
    private fb: FormBuilder,
    private demandService: DemandService,
    private inventoryService: InventoryService,
    private messageService: MessageService,
    private router: Router,
    private route: ActivatedRoute,
    private supplierService: SupplierService
  ) {
    this.buildForm();
  }

  ngOnInit() {
    this.prefill = parseRfqPrefill(this.route.snapshot?.queryParams);
    this.applyQuantityPrefill();
    this.loadProducts();
    this.loadSuppliers();

    // Watch sourceType changes to load PR list or clear selection
    this.subs.add(
      this.form.get('sourceType')!.valueChanges.subscribe(type => {
        this.form.get('sourceId')!.setValue(null, { emitEvent: false });
        this.selectedPrLabel = null;
        this.selectedPoLabel = null;
        this.clearAndAddOneLine();

        if (type === 'PR') {
          this.loadPrOptions();
        } else if (type === 'PO') {
          this.loadPoOptions();
        }
      })
    );
  }

  ngOnDestroy() { this.subs.unsubscribe(); }

  // ── A46 C2 prefill (every value optional, invalid ones silently ignored) ──────

  private loadSuppliers() {
    if (!this.prefill.supplierId) return;   // the field is only a hint; no need to load the list otherwise
    this.loadingSuppliers = true;
    this.supplierService.getSuppliers({ status: 'ACTIVE', pageSize: 500 }).subscribe({
      next: res => {
        this.loadingSuppliers = false;
        const data = res?.result?.data ?? [];
        this.supplierOptions = data.map(s => ({ label: s.supplierName, value: s.uuid }));
        if (this.prefill.supplierId && this.supplierOptions.some(o => o.value === this.prefill.supplierId)) {
          this.form.patchValue({ supplierId: this.prefill.supplierId });
          this.showSupplierField = true;
        }
      },
      error: () => { this.loadingSuppliers = false; }
    });
  }

  private applyQuantityPrefill() {
    if (this.prefill.quantity !== null) this.lines.at(0)?.patchValue({ quantity: this.prefill.quantity });
  }

  private applyProductPrefill() {
    const id = this.prefill.productId;
    if (!id) return;
    const listed = this.products.find(x => x.uuid === id);
    if (listed) { this.fillFromProduct(listed); return; }
    // Not on the first page: ask for that one product. An unknown one is ignored, no error.
    this.inventoryService.getProducts({ uuid: id, activeOnly: true, page: 1, pageSize: 1 }).subscribe({
      next: res => {
        const found = res?.result?.data?.find(x => x.uuid === id);
        if (found) this.fillFromProduct(found);
      },
      error: () => {}
    });
  }

  private fillFromProduct(p: ProductListItemModel) {
    const line = this.lines.at(0);
    if (!line || line.get('productUuid')?.value) return;
    line.patchValue({
      productUuid: p.uuid,
      variantUuid: this.prefill.variantUuid ?? null,
      itemDescription: p.name,
      unitOfMeasure: this.uomOptions.some(u => u.value === p.uomCode) ? p.uomCode : null
    });
    if (!this.form.get('title')?.value) this.form.patchValue({ title: `RFQ - ${p.name}` });
  }

  // ── Product loading ───────────────────────────────────────────────────────

  private loadProducts() {
    this.loadingProducts = true;
    this.inventoryService.getProducts({ activeOnly: true, pageSize: 500 }).subscribe({
      next: res => {
        this.loadingProducts = false;
        this.products = res?.result?.data ?? [];
        this.applyProductPrefill();
      },
      error: () => { this.loadingProducts = false; }
    });
  }

  // PV-004 — mirrors po-create.component.ts's onLineVariantSelected (no price field on
  // Quotation lines — RFQ stage carries no pricing, suppliers quote it in their response).
  onLineVariantSelected(i: number, sel: VariantPickerSelection) {
    const line = this.lines.at(i);
    line.patchValue({
      productUuid: sel.productUuid,
      variantUuid: sel.variantUuid
    });
    if (sel.variantUuid) {
      const label = sel.variantName && sel.variantName !== 'Default'
        ? `${sel.productName} — ${sel.variantName}`
        : (sel.productName ?? '');
      line.patchValue({
        itemDescription: label,
        unitOfMeasure:   sel.uomCode ?? line.get('unitOfMeasure')?.value ?? null
      });
    }
  }

  // ── PR dropdown ───────────────────────────────────────────────────────────

  private loadPrOptions() {
    this.loadingPrs = true;
    this.prOptions  = [];
    // Load APPROVED and PARTIALLY_CONVERTED PRs — these are the ones that can be quoted
    this.demandService.getPrs({ status: 'APPROVED', pageSize: 200, page: 1 }).subscribe({
      next: res => {
        this.loadingPrs = false;
        const data = (res?.result?.data ?? []) as PrListItemModel[];
        this.prOptions = data.map(pr => ({
          label: `${pr.prNumber} — ${pr.prTitle}`,
          value: pr.uuid
        }));
        if (this.prOptions.length === 0) {
          this.messageService.add({
            severity: 'info', summary: 'No Approved PRs',
            detail: 'There are no approved requisitions available to link.'
          });
        }
      },
      error: () => {
        this.loadingPrs = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load requisitions.' });
      }
    });
  }

  onPrSelected(prUuid: string) {
    if (!prUuid) {
      this.selectedPrLabel = null;
      this.clearAndAddOneLine();
      return;
    }

    this.loadingPrLines = true;
    this.demandService.getPrById(prUuid).subscribe({
      next: res => {
        this.loadingPrLines = false;
        const pr = res?.result;
        if (!pr) return;

        this.selectedPrLabel = `${pr.prNumber} — ${pr.prTitle}`;

        // Replace line items with lines from the selected PR
        while (this.lines.length > 0) this.lines.removeAt(0);

        for (const line of pr.lines) {
          this.lines.push(this.fb.group({
            sourcePrLineUuid: [line.uuid],
            productUuid:      [line.productUuid ?? null],
            variantUuid:      [line.productId   ?? null],
            itemDescription:  [line.itemDescription, Validators.required],
            specification:    [line.specification   ?? ''],
            unitOfMeasure:    [line.unitOfMeasure   ?? null],
            quantity:         [line.quantity, [Validators.required, Validators.min(0.0001), Validators.max(999999)]],
            requiredDate:     [line.requiredDate ? new Date(line.requiredDate) : null],
            lineNotes:        [line.lineNotes    ?? ''],
            budgetCode:       [line.budgetCode   ?? '']
          }));
        }

        if (pr.lines.length === 0) {
          this.lines.push(this.newLine());
        }
      },
      error: () => {
        this.loadingPrLines = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load requisition lines.' });
      }
    });
  }

  // ── PO dropdown ───────────────────────────────────────────────────────────

  private loadPoOptions() {
    this.loadingPos = true;
    this.poOptions  = [];
    this.demandService.getPos({ page: 1, pageSize: 200 }).subscribe({
      next: res => {
        this.loadingPos = false;
        const data = (res?.result?.data ?? []) as PoListItemModel[];
        this.poOptions = data.map(po => ({
          label: `${po.poNumber}${po.title ? ' — ' + po.title : ''}`,
          value: po.uuid
        }));
        if (this.poOptions.length === 0) {
          this.messageService.add({
            severity: 'info', summary: 'No Purchase Orders',
            detail: 'There are no purchase orders available to link.'
          });
        }
      },
      error: () => {
        this.loadingPos = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load purchase orders.' });
      }
    });
  }

  onPoSelected(poUuid: string) {
    if (!poUuid) {
      this.selectedPoLabel = null;
      return;
    }
    const match = this.poOptions.find(o => o.value === poUuid);
    this.selectedPoLabel = match?.label ?? null;
  }

  // ── Form helpers ──────────────────────────────────────────────────────────

  private buildForm() {
    this.form = this.fb.group({
      title:      ['', [Validators.required, Validators.minLength(3)]],
      sourceType: ['STANDALONE', Validators.required],
      sourceId:   [null],
      supplierId: [null as string | null],
      dueDate:    [null],
      notes:      [''],
      lines:      this.fb.array([this.newLine()])
    });
  }

  get lines(): FormArray { return this.form.get('lines') as FormArray; }

  get sourceType(): string { return this.form.get('sourceType')?.value ?? 'STANDALONE'; }

  newLine(): FormGroup {
    return this.fb.group({
      sourcePrLineUuid: [null],
      productUuid:      [null],
      variantUuid:      [null],
      itemDescription:  ['', Validators.required],
      specification:    [''],
      unitOfMeasure:    [null],
      quantity:         [1, [Validators.required, Validators.min(0.0001), Validators.max(999999)]],
      requiredDate:     [null],
      lineNotes:        [''],
      budgetCode:       ['']
    });
  }

  private clearAndAddOneLine() {
    while (this.lines.length > 0) this.lines.removeAt(0);
    this.lines.push(this.newLine());
  }

  addLine()             { this.lines.push(this.newLine()); }
  removeLine(i: number) { if (this.lines.length > 1) this.lines.removeAt(i); }

  // ── Submit ────────────────────────────────────────────────────────────────

  onSubmit() {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }

    this.isSubmitting = true;
    const v = this.form.value;

    const req: CreateQuotationRequest = {
      title:      v.title,
      sourceType: v.sourceType,
      sourceId:   v.sourceId || undefined,
      dueDate:    v.dueDate instanceof Date ? v.dueDate.toISOString() : v.dueDate || undefined,
      notes:      v.notes || undefined,
      lines: v.lines.map((l: any) => ({
        sourcePrLineUuid: l.sourcePrLineUuid || undefined,
        productId:        l.variantUuid      || undefined,
        itemDescription:  l.itemDescription,
        specification:    l.specification    || undefined,
        unitOfMeasure:    l.unitOfMeasure    || undefined,
        quantity:         l.quantity,
        requiredDate:     l.requiredDate instanceof Date ? l.requiredDate.toISOString() : l.requiredDate || undefined,
        lineNotes:        l.lineNotes        || undefined,
        budgetCode:       l.budgetCode       || undefined
      })),
      quotationUuid: this.quotationUuid
    };

    this.demandService.createQuotation(req).subscribe({
      next: (res) => {
        this.isSubmitting = false;
        if (res.success) {
          this.messageService.add({ severity: 'success', summary: 'Created', detail: 'Quotation created successfully.' });
          setTimeout(() => this.router.navigate(['/portal/pages/demand/quotations', res.result]), 1200);
        }
      },
      error: () => {
        this.isSubmitting = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to create quotation.' });
      }
    });
  }

  isInvalid(name: string): boolean {
    const c = this.form.get(name);
    return !!(c?.invalid && c.touched);
  }

  lineIsInvalid(i: number, name: string): boolean {
    const c = this.lines.at(i).get(name);
    return !!(c?.invalid && c.touched);
  }
}
