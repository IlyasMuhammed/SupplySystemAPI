import { Component, OnInit, OnDestroy, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { TenantService } from '../../../service/tenant.service';
import { Router, RouterModule, ActivatedRoute } from '@angular/router';
import { ReactiveFormsModule, FormsModule, FormBuilder, FormGroup, FormArray, Validators } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { InputNumberModule } from 'primeng/inputnumber';
import { DropdownModule } from 'primeng/dropdown';
import { CalendarModule } from 'primeng/calendar';
import { DividerModule } from 'primeng/divider';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { DialogModule } from 'primeng/dialog';
import { CheckboxModule } from 'primeng/checkbox';
import { MessageService } from 'primeng/api';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { DemandService, CreatePoRequest, VendorResponseModel } from '../../../../services/demand.service';
import { SupplierService, SupplierScoreSummaryModel, SupplierDetailModel } from '../../../../services/supplier.service';
import { InventoryService, ProductListItemModel, WarehouseModel } from '../../../../services/inventory.service';
import { AuthService } from '../../../service/auth.service';
import { AttachmentListComponent } from '../../../../shared/attachment-list/attachment-list.component';
import { ProductVariantPickerComponent, VariantPickerSelection } from '../../../../shared/product-variant-picker/product-variant-picker.component';
import { RateCardService, DiscountTierDto } from '../../../../services/rate-card.service';
import { MoneyService } from '../../../../services/money.service';
import { DocCurrencyPicker } from '../../../../shared/doc-currency/doc-currency-picker';
import { DocCurrencyPanelComponent } from '../../../../shared/doc-currency/doc-currency-panel.component';
import { MoneyPipe } from '../../../../shared/money/money.pipe';
import { FLOW } from '../../../../shared/flow';
import { PurchasePricingService } from '../../../../services/purchase-pricing.service';
import { PoLinePricing, addPricingControls, PRICE_TOAST_KEY, ymd } from '../po-line-pricing';
import { conversionTooltip, price2, price4 } from '../../../../services/purchase-pricing.service';

@Component({
  selector: 'app-po-create',
  standalone: true,
  imports: [
    CommonModule, RouterModule, ReactiveFormsModule, FormsModule,
    ButtonModule, InputTextModule, TextareaModule, InputNumberModule,
    DropdownModule, CalendarModule, DividerModule, ToastModule, TooltipModule,
    DialogModule, CheckboxModule, AttachmentListComponent, ProductVariantPickerComponent,
    DocCurrencyPanelComponent, MoneyPipe,
    ...FLOW
  ],
  templateUrl: './po-create.component.html',
  styleUrls: ['./po-create.component.scss'],
  providers: [MessageService]
})
export class PoCreateComponent implements OnInit, OnDestroy {
  /** A45 — PO line auto-pricing (resolve-price, source badge, C7 re-lookup). */
  pricing!: PoLinePricing;
  readonly priceToastKey = PRICE_TOAST_KEY;
  readonly conversionTooltip = conversionTooltip;
  readonly price2 = price2;
  readonly price4 = price4;
  /** A46 C1 — a PO being created is always a DRAFT, so the order date is always editable here. */
  readonly orderDateEditable = true;
  form!: FormGroup;
  isSubmitting = false;
  minDate = new Date();

  // Generated once per page load so attachments uploaded before save can be linked to the
  // eventual PO (which is created with this same UUID on submit).
  readonly poUuid = crypto.randomUUID();

  supplierOptions: { label: string; value: string }[] = [];

  // A35 P3-14 — the PO currency: active org currencies, purchase base first, then the supplier's default (D-9, D-14).
  private readonly money = inject(MoneyService);
  currency!: DocCurrencyPicker;
  readonly moneyCode = { display: 'code' } as const;
  loadingSuppliers = false;
  private suppliersMap = new Map<string, string>();

  // SC-007 — advisory-only grade warning, never blocks save. Dismissible; re-shown if the supplier changes again.
  supplierGradeWarning: { severity: 'danger' | 'warn'; text: string } | null = null;
  private supplierGradeWarningDismissed = false;

  products: ProductListItemModel[] = [];
  /** What is typed in the product box is searched on the server: a catalogue can run to thousands. */
  readonly productSearch = { activeOnly: true };
  loadingProducts = false;

  prOptions: { label: string; value: string }[] = [];
  loadingPrs = false;
  selectedPrUuid: string | null = null;

  quotationOptions: { label: string; value: string }[] = [];
  loadingQuotations = false;
  selectedQuotationUuid: string | null = null;

  loadingImport = false;
  importSource: 'pr' | 'quotation' | null = null;

  warehouseOptions: { label: string; value: string }[] = [];
  private warehousesMap = new Map<string, string>();
  loadingWarehouses = false;

  private prefillProductId:    string | null = null;
  private prefillQty:          number | null = null;
  private prefillProductName:  string | null = null;
  private prefillWarehouseId:  string | null = null;
  private prefillWarehouseName:string | null = null;

  // ── Supplier lock (awarded quotation) ────────────────────────────────────
  supplierLocked        = false;
  lockQuotationNumber   = '';
  lockOriginalSupplierId   = '';
  lockOriginalSupplierName = '';
  showUnlockDialog      = false;
  private unlockAuditNote = '';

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

  constructor(
    private fb: FormBuilder,
    private demandService: DemandService,
    private supplierService: SupplierService,
    private inventoryService: InventoryService,
    private messageService: MessageService,
    private router: Router,
    private authService: AuthService,
    private route: ActivatedRoute,
    private rateCardService: RateCardService,
    private pricingSvc: PurchasePricingService,
    private tenantService: TenantService
  ) {
    this.buildForm();
    this.currency = new DocCurrencyPicker(this.money, this.form.get('currencyId')!, 'PURCHASE');
    this.pricing = new PoLinePricing(this.form, this.pricingSvc, this.messageService, this.router, {
      focusPrice: i => setTimeout(() => document.getElementById('unitPrice-' + i)?.focus()),
      currencyCode: () => this.currency.code || null,
      fmt: n => n.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 4 })
    });
    this.lines.controls.forEach(g => this.pricing.attach(g as FormGroup));
  }

  ngOnDestroy() { this.pricing?.destroy(); }

  get isProcurementManager(): boolean {
    return this.authService.hasRole('Procurement Manager');
  }

  ngOnInit() {
    const p = this.route.snapshot.queryParams;
    if (p['productId']) {
      this.prefillProductId    = p['productId'];
      this.prefillQty          = p['qty'] ? Number(p['qty']) : null;
      this.prefillProductName  = p['productName'] ?? null;
      this.prefillWarehouseId  = p['warehouseId']  ?? null;
      this.prefillWarehouseName = p['warehouseName'] ?? null;
      if (this.prefillProductName) {
        this.form.patchValue({ title: `Reorder: ${this.prefillProductName}` });
      }
    }
    this.currency.load();
    this.loadSuppliers();
    this.loadProducts();
    this.loadPrs();
    this.loadQuotations();
    this.loadWarehouses();
  }

  private loadWarehouses() {
    this.loadingWarehouses = true;
    this.inventoryService.getWarehouses().subscribe({
      next: res => {
        this.loadingWarehouses = false;
        const data = res?.result ?? [];
        this.warehousesMap.clear();
        this.warehouseOptions = data
          .filter((w: WarehouseModel) => w.isActive)
          .map((w: WarehouseModel) => {
            this.warehousesMap.set(w.uuid, w.name);
            return { label: `${w.code} — ${w.name}`, value: w.uuid };
          });
        if (this.prefillWarehouseId && this.warehousesMap.has(this.prefillWarehouseId)) {
          this.form.patchValue({
            deliveryWarehouseId:   this.prefillWarehouseId,
            deliveryWarehouseName: this.warehousesMap.get(this.prefillWarehouseId) ?? this.prefillWarehouseName ?? ''
          });
        }
      },
      error: () => { this.loadingWarehouses = false; }
    });
  }

  private loadSuppliers() {
    this.loadingSuppliers = true;
    this.supplierService.getSuppliers({ status: 'ACTIVE', pageSize: 500 }).subscribe({
      next: res => {
        this.loadingSuppliers = false;
        const data = res?.result?.data ?? [];
        this.suppliersMap.clear();
        this.supplierOptions = data.map(s => {
          this.suppliersMap.set(s.uuid, s.supplierName);
          return { label: s.supplierName, value: s.uuid };
        });
      },
      error: () => { this.loadingSuppliers = false; }
    });
  }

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

  private applyProductPrefill() {
    const id = this.prefillProductId;
    if (!id) return;
    const apply = () => {
      this.lines.at(0).patchValue({ productUuid: id });
      if (this.prefillQty) this.lines.at(0).patchValue({ quantity: this.prefillQty });
    };
    if (this.products.some(p => p.uuid === id)) { apply(); return; }
    // Not on the first page: check that this one product exists. An unknown one is ignored.
    this.inventoryService.getProducts({ uuid: id, activeOnly: true, page: 1, pageSize: 1 }).subscribe({
      next: res => { if (res?.result?.data?.some(p => p.uuid === id)) apply(); },
      error: () => {}
    });
  }

  private loadPrs() {
    this.loadingPrs = true;
    this.demandService.getPrs({ status: 'APPROVED', pageSize: 200 }).subscribe({
      next: res => {
        this.loadingPrs = false;
        this.prOptions = (res?.result?.data ?? []).map(pr => ({
          label: `${pr.prNumber} — ${pr.prTitle}`,
          value: pr.uuid
        }));
      },
      error: () => { this.loadingPrs = false; }
    });
  }

  private loadQuotations() {
    this.loadingQuotations = true;
    this.demandService.getQuotations({ status: 'AWARDED', pageSize: 200 }).subscribe({
      next: res => {
        this.loadingQuotations = false;
        this.quotationOptions = (res?.result?.data ?? []).map(q => ({
          label: `${q.quotationNumber} — ${q.title}`,
          value: q.uuid
        }));
      },
      error: () => { this.loadingQuotations = false; }
    });
  }

  onSupplierChange(event: any) {
    const name = this.suppliersMap.get(event.value) ?? '';
    this.form.patchValue({ supplierName: name });
    this.checkSupplierGrade(event.value, name);
    this.applySupplierCurrency(event.value);
    for (let i = 0; i < this.lines.length; i++) this.checkDiscountSuggestion(i);
  }

  // SC-007 — non-blocking grade check. Grade F -> red warning, Grade D -> softer amber warning,
  // A/B/C or never-scored -> no warning. The supplier dropdown itself is never filtered by grade.
  private checkSupplierGrade(supplierId: string | null, supplierName: string) {
    this.supplierGradeWarning = null;
    this.supplierGradeWarningDismissed = false;
    if (!supplierId) return;
    // The grade comes from the Supplier scorecard feature; when it is switched off there is no grade (and the call is refused).
    if (!this.tenantService.tenant()?.enabledFeatureCodes?.includes('SCREEN_SUPPLIER_SCORECARD')) return;

    this.supplierService.getScoreSummary(supplierId).subscribe({
      next: (res) => {
        if (!res.success) return;
        this.supplierGradeWarning = this.buildGradeWarning(res.result, supplierName);
      },
      error: () => { /* advisory only — a failed lookup must never block PO creation */ }
    });
  }

  private buildGradeWarning(summary: SupplierScoreSummaryModel, supplierName: string): { severity: 'danger' | 'warn'; text: string } | null {
    if (summary.grade === 'F') {
      return {
        severity: 'danger',
        text: `Warning: ${supplierName} is rated F. Procurement Manager approval is recommended before proceeding.`
      };
    }
    if (summary.grade === 'D') {
      return {
        severity: 'warn',
        text: `${supplierName} is rated D (Underperforming). Consider alternative suppliers.`
      };
    }
    return null;
  }

  dismissSupplierGradeWarning() {
    this.supplierGradeWarningDismissed = true;
  }

  get showSupplierGradeWarning(): boolean {
    return !!this.supplierGradeWarning && !this.supplierGradeWarningDismissed;
  }

  onHeaderWarehouseChange(event: any) {
    const name = this.warehousesMap.get(event.value) ?? '';
    this.form.patchValue({ deliveryWarehouseName: name });
  }

  onLineWarehouseChange(i: number, event: any) {
    const name = this.warehousesMap.get(event.value) ?? '';
    this.lines.at(i).patchValue({ warehouseName: name });
  }

  get headerWarehouseName(): string {
    const id = this.form.get('deliveryWarehouseId')?.value;
    return id ? (this.warehousesMap.get(id) ?? '') : '';
  }

  lineEffectiveWarehousePlaceholder(i: number): string {
    return this.headerWarehouseName ? `Default: ${this.headerWarehouseName}` : 'Same as PO default…';
  }

  // PV-004 — fires on every product OR variant change from the two-level picker. Item
  // description/UoM/price only get overwritten once a specific variant is actually resolved
  // (auto-selected for single-variant products, or explicitly picked for multi-variant ones) —
  // not on every intermediate product-only selection, so the user isn't fighting a half-filled row.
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
      // Silent: this is the product default, not a buyer edit (A45 would read an edit as an override).
      line.get('unitPrice')!.setValue(sel.purchasePrice ?? 0, { emitEvent: false });
    }
    this.checkDiscountSuggestion(i);
  }

  onQuantityBlur(i: number) {
    this.checkDiscountSuggestion(i);
  }

  // RC-004 — advisory-only volume-discount suggestion, from the variant+supplier's rate card
  // (reuses RC-001's active-rate lookup — no new backend interface needed for this direction).
  // Never blocks PO creation; a failed/absent lookup is silently ignored, same convention as
  // checkSupplierGrade above.
  private checkDiscountSuggestion(i: number) {
    const line        = this.lines.at(i);
    const variantUuid = line.get('variantUuid')?.value;
    const quantity    = line.get('quantity')?.value;
    const supplierId  = this.form.get('supplierId')?.value;
    if (!variantUuid || !supplierId || !quantity) return;

    this.rateCardService.getActiveRate(variantUuid, supplierId).subscribe({
      next: (res) => {
        if (!res.success || !res.result?.discountTiers) return;

        let tiers: DiscountTierDto[];
        try { tiers = JSON.parse(res.result.discountTiers); } catch { return; }

        const match = tiers.find(t => quantity >= t.qtyFrom && (t.qtyTo == null || quantity <= t.qtyTo));
        if (!match || match.discountPct <= 0) return;

        const current = line.get('lineDiscountPct')?.value;
        if (current === match.discountPct) return; // already applied for this line

        const rangeLabel = match.qtyTo != null ? `${match.qtyFrom}+ to ${match.qtyTo}` : `${match.qtyFrom}+`;
        this.messageService.add({
          key: 'discount-suggestion',
          severity: 'info',
          summary: 'Volume Discount Available',
          detail: `${match.discountPct}% off for ${rangeLabel} units. Apply?`,
          sticky: true,
          data: { lineIndex: i, discountPct: match.discountPct }
        });
      },
      error: () => { /* advisory only — a failed lookup must never block PO creation */ }
    });
  }

  applyDiscountSuggestion(message: any) {
    const { lineIndex, discountPct } = message.data;
    this.lines.at(lineIndex).patchValue({ lineDiscountPct: discountPct });
    this.messageService.clear('discount-suggestion');
    this.messageService.add({ severity: 'success', summary: 'Applied', detail: `${discountPct}% discount applied to the line.`, life: 2500 });
  }

  dismissDiscountSuggestion() {
    this.messageService.clear('discount-suggestion');
  }

  onPrSelect(uuid: string | null) {
    if (!uuid) { this.clearImport(); return; }
    this.selectedPrUuid = uuid;
    this.selectedQuotationUuid = null;
    this.importSource = 'pr';
    this.loadingImport = true;
    this.demandService.getPrById(uuid).subscribe({
      next: res => {
        this.loadingImport = false;
        if (!res.success || !res.result) return;
        this.clearLines();
        for (const line of res.result.lines) {
          const group = this.newLine();
          group.patchValue({
            sourcePrLineUuid: line.uuid,
            productUuid:      line.productUuid     ?? null,
            variantUuid:      line.productId        ?? null,
            itemDescription:  line.itemDescription,
            specification:    line.specification   ?? '',
            unitOfMeasure:    line.unitOfMeasure   ?? null,
            quantity:         line.quantity,
            unitPrice:        line.estimatedUnitPrice ?? 0,
            lineNotes:        line.lineNotes        ?? '',
            budgetCode:       line.budgetCode       ?? ''
          }, { emitEvent: false });
          this.lines.push(group);
        }
        if (this.lines.length === 0) this.lines.push(this.newLine());

        // Auto-lock supplier if PR has an awarded quotation
        const aq = res.result.linkedAwardedQuotation;
        if (aq) {
          this.applySupplierLock(aq.awardedSupplierId, aq.awardedSupplierName, aq.quotationNumber);
        } else {
          this.clearSupplierLock();
        }
      },
      error: () => {
        this.loadingImport = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load requisition lines.' });
      }
    });
  }

  onQuotationSelect(uuid: string | null) {
    if (!uuid) { this.clearImport(); return; }
    this.selectedQuotationUuid = uuid;
    this.selectedPrUuid = null;
    this.importSource = 'quotation';
    this.loadingImport = true;
    forkJoin({
      detail:     this.demandService.getQuotationById(uuid),
      comparison: this.demandService.getQuotationComparison(uuid)
                    .pipe(catchError(() => of({ success: true, result: [] as VendorResponseModel[], message: '' })))
    }).subscribe({
      next: ({ detail, comparison }) => {
        this.loadingImport = false;
        if (!detail.success || !detail.result) return;
        const awarded = (comparison.result ?? []).find((r: VendorResponseModel) => r.status === 'AWARDED');
        const priceMap = new Map<string, number>();
        if (awarded) {
          for (const l of awarded.lines) priceMap.set(l.quotationLineUuid, l.netUnitPrice);
        }
        this.clearLines();
        for (const line of detail.result.lines) {
          const group = this.newLine();
          group.patchValue({
            productUuid:     line.productUuid ?? null,
            variantUuid:     line.productId    ?? null,
            itemDescription: line.itemDescription,
            specification:   line.specification ?? '',
            unitOfMeasure:   line.unitOfMeasure ?? null,
            quantity:        line.quantity,
            unitPrice:       priceMap.get(line.uuid) ?? 0,
            lineNotes:       '',
            budgetCode:      line.budgetCode ?? ''
          }, { emitEvent: false });
          this.lines.push(group);
        }
        if (this.lines.length === 0) this.lines.push(this.newLine());

        // Auto-lock supplier from awarded quotation
        if (awarded) {
          this.applySupplierLock(awarded.supplierId, awarded.supplierName, detail.result.quotationNumber);
        } else {
          this.clearSupplierLock();
        }
      },
      error: () => {
        this.loadingImport = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to load quotation lines.' });
      }
    });
  }

  clearImport() {
    this.selectedPrUuid = null;
    this.selectedQuotationUuid = null;
    this.importSource = null;
    // Rebuild line 0 from newLine() rather than FormGroup.reset(partialValue) — reset() sets any
    // control OMITTED from the passed value to null (not to newLine()'s defaults), which silently
    // nulled out requiresInspection (a non-nullable bool server-side) and caused a JSON
    // deserialization error on submit whenever this ran with neither a PR nor quotation selected.
    this.clearLines();
    this.lines.push(this.newLine());
    this.clearSupplierLock();
  }

  // ── Supplier lock helpers ─────────────────────────────────────────────────

  /** A35 D-9 — the supplier's default purchase currency (defaultPurchaseCurrencyId; older servers: preferredCurrency). */
  private applySupplierCurrency(supplierId: string | null) {
    if (!supplierId) return;
    this.supplierService.getSupplierById(supplierId).subscribe({
      next: res => {
        const s = res?.result as (SupplierDetailModel & { defaultPurchaseCurrencyId?: string | null }) | null | undefined;
        this.currency.applyPartnerDefault(s?.defaultPurchaseCurrencyId ?? s?.preferredCurrency ?? null);
      },
      error: () => { /* the purchase base stays; the server defaults the same way */ }
    });
  }

  private applySupplierLock(supplierId: string, supplierName: string, quotationNumber: string) {
    this.form.patchValue({ supplierId, supplierName });
    this.applySupplierCurrency(supplierId);
    this.supplierLocked        = true;
    this.lockQuotationNumber   = quotationNumber;
    this.lockOriginalSupplierId   = supplierId;
    this.lockOriginalSupplierName = supplierName;
    this.unlockAuditNote = '';
    this.checkSupplierGrade(supplierId, supplierName);
  }

  private clearSupplierLock() {
    this.supplierLocked        = false;
    this.lockQuotationNumber   = '';
    this.lockOriginalSupplierId   = '';
    this.lockOriginalSupplierName = '';
    this.unlockAuditNote = '';
    this.supplierGradeWarning = null;
    this.supplierGradeWarningDismissed = false;
  }

  openUnlockDialog() { this.showUnlockDialog = true; }

  confirmUnlock() {
    const user = this.authService.getUserData();
    const userName = user ? `${user.firstName} ${user.lastName ?? ''}`.trim() : 'Unknown User';
    const now = new Date().toISOString().replace('T', ' ').slice(0, 19) + ' UTC';
    this.unlockAuditNote =
      `[${now}] Supplier lock overridden by ${userName}. ` +
      `Original awarded supplier: ${this.lockOriginalSupplierName} ` +
      `(from quotation ${this.lockQuotationNumber}). Reason: Manual procurement override.`;
    this.supplierLocked  = false;
    this.showUnlockDialog = false;
    this.messageService.add({
      severity: 'warn',
      summary: 'Supplier Unlocked',
      detail: 'Supplier selection has been unlocked. An audit note will be saved with this PO.'
    });
  }

  private buildForm() {
    this.form = this.fb.group({
      supplierId:            ['', Validators.required],
      supplierName:          [''],
      orderDate:             [new Date()],
      currencyId:            [null as string | null],
      title:                 [''],
      deliveryDate:          [null],
      deliveryWarehouseId:   [null],
      deliveryWarehouseName: [''],
      notes:                 [''],
      lines:                 this.fb.array([this.newLine()])
    });
  }

  get lines(): FormArray { return this.form.get('lines') as FormArray; }

  newLine(): FormGroup {
    const g = this.fb.group({
      sourcePrLineUuid: [null],
      productUuid:      [null],
      variantUuid:      [null],
      itemDescription:  ['', Validators.required],
      specification:    [''],
      unitOfMeasure:    [null],
      quantity:         [1,  [Validators.required, Validators.min(0.0001), Validators.max(999999)]],
      unitPrice:        [0,  [Validators.required, Validators.min(0)]],
      lineDiscountPct:  [null],
      warehouseId:      [null],
      warehouseName:    [''],
      requiredDate:     [null],
      lineNotes:        [''],
      budgetCode:       [''],
      requiresInspection: [true]
    });
    addPricingControls(g);
    return this.pricing ? this.pricing.attach(g) : g;
  }

  private clearLines() {
    while (this.lines.length) { this.pricing.detach(this.lines.at(0) as FormGroup); this.lines.removeAt(0); }
  }

  addLine()             { this.lines.push(this.newLine()); }
  removeLine(i: number) {
    if (this.lines.length > 1) { this.pricing.detach(this.lines.at(i) as FormGroup); this.lines.removeAt(i); }
  }

  get estimatedTotal(): number {
    return this.lines.controls.reduce(
      (s, c) => s + (c.get('quantity')?.value ?? 0) * (c.get('unitPrice')?.value ?? 0), 0
    );
  }

  onSubmit() {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }

    this.isSubmitting = true;
    const v = this.form.getRawValue();

    const req: CreatePoRequest = {
      supplierId:            v.supplierId,
      supplierName:          v.supplierName,
      title:                 v.title               || undefined,
      orderDate:             ymd(v.orderDate),
      deliveryDate:          v.deliveryDate instanceof Date ? v.deliveryDate.toISOString() : v.deliveryDate || undefined,
      deliveryWarehouseId:   v.deliveryWarehouseId  || undefined,
      deliveryWarehouseName: v.deliveryWarehouseName || undefined,
      notes:                 v.notes                || undefined,
      internalNotes:         this.unlockAuditNote   || undefined,
      currencyId:            v.currencyId           || undefined,
      lines: v.lines.map((l: any) => ({
        sourcePrLineUuid: l.sourcePrLineUuid || undefined,
        variantUuid:      l.variantUuid      || undefined,
        itemDescription:  l.itemDescription,
        specification:    l.specification    || undefined,
        unitOfMeasure:    l.unitOfMeasure    || undefined,
        quantity:         l.quantity,
        unitPrice:        l.unitPrice,
        lineDiscountPct:  l.lineDiscountPct  ?? undefined,
        warehouseId:      l.warehouseId      || undefined,
        warehouseName:    l.warehouseName    || undefined,
        requiredDate:     l.requiredDate instanceof Date ? l.requiredDate.toISOString() : l.requiredDate || undefined,
        lineNotes:        l.lineNotes        || undefined,
        budgetCode:       l.budgetCode       || undefined,
        requiresInspection: l.requiresInspection,
        ...PoLinePricing.payload(l)
      })),
      poUuid: this.poUuid
    };

    this.demandService.createPo(req).subscribe({
      next: (res) => {
        this.isSubmitting = false;
        if (res.success) {
          this.messageService.add({ severity: 'success', summary: 'Created', detail: 'Purchase order created.' });
          setTimeout(() => this.router.navigate(['/portal/pages/demand/purchase-orders', res.result]), 1200);
        }
      },
      error: (err) => {
        this.isSubmitting = false;
        const errors = err?.error?.errors;
        let detail: string;
        if (errors && typeof errors === 'object') {
          detail = (Object.values(errors) as string[][]).flat().join(' ');
        } else {
          detail = err?.error?.message ?? err?.error?.title ?? `Failed to create PO. (HTTP ${err?.status ?? 0})`;
        }
        this.messageService.add({ severity: 'error', summary: 'Error', detail });
      }
    });
  }

  isInvalid(name: string): boolean {
    const c = this.form.get(name); return !!(c?.invalid && c.touched);
  }
  lineIsInvalid(i: number, name: string): boolean {
    const c = this.lines.at(i).get(name); return !!(c?.invalid && c.touched);
  }
}
