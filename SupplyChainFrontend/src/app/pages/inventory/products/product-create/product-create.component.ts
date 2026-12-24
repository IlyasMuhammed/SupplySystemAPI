import { Component, ElementRef, HostListener, OnInit, inject, signal, viewChild } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AbstractControl, FormArray, FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { ConfirmationService, MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DropdownModule } from 'primeng/dropdown';
import { InputTextModule } from 'primeng/inputtext';
import { ToastModule } from 'primeng/toast';
import { Observable, catchError, map, of } from 'rxjs';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';
import type { LabelKey } from '../../../../layout/labels/labels.en';
import { AttachmentService } from '../../../../services/attachment.service';
import { CategoryModel, CreateProductRequest, CreateProductVariantRequest, InventoryService, VariantAttributeValueInput } from '../../../../services/inventory.service';
import { CatalogFound, ProductCatalogService } from '../../../../services/product-catalog.service';
import { SupplierService } from '../../../../services/supplier.service';
import { DynamicAttributeFormComponent } from '../../../../shared/dynamic-attribute-form/dynamic-attribute-form.component';
import { FLOW } from '../../../../shared/flow';
import { MedicineDetails, PHARMACY_MODULE, hasMedicine, medicinePayload } from '../../../../shared/medicine';
import { mrpValidator } from '../../../../shared/mrp';
import { PRODUCT_TYPE_OPTIONS, SUPPLY_METHOD_OPTIONS, SupplyMethodCode, classificationDefaults, isSupplyMethodAllowed } from '../../../../shared/product-classification';
import { TenantService } from '../../../service/tenant.service';
import { FoundItem, ItemSearchComponent } from '../../../warehouse/receive-stock/item-search.component';
import { ServiceSettingsFieldsComponent, clearServiceSettingsUnlessService, serviceSettingsControls, serviceSettingsPayload } from '../service-settings-fields/service-settings-fields.component';

const UNITS = ['PKT', 'BOX', 'EA', 'SET', 'PAIR', 'KG', 'LTR', 'MTR'] as const;
const FORMS = ['Tablet', 'Capsule', 'Syrup', 'Suspension', 'Drops', 'Injection', 'Infusion', 'Cream', 'Ointment', 'Gel', 'Lotion', 'Inhaler', 'Spray', 'Sachet', 'Powder', 'Solution', 'Suppository', 'Patch'];
const MOST = 100000000;
type Option = { label: string; value: number };
type Found = FoundItem & { product: CatalogFound };

/**
 * A new product and its variants, each ordered, received and sold on its own. With one variant left unnamed it is the product itself.
 * Changing a product is done on its own page (product-detail).
 */
@Component({
  selector: 'app-product-create',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule, ButtonModule, ConfirmDialogModule, DropdownModule, InputTextModule, ToastModule,
    DynamicAttributeFormComponent, ServiceSettingsFieldsComponent, ItemSearchComponent, LabelPipe, ...FLOW],
  templateUrl: './product-create.component.html',
  styleUrls: ['./product-create.component.scss'],
  providers: [MessageService, ConfirmationService]
})
export class ProductCreateComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly inventory = inject(InventoryService);
  private readonly suppliersApi = inject(SupplierService);
  private readonly attachments = inject(AttachmentService);
  private readonly catalog = inject(ProductCatalogService);
  private readonly messages = inject(MessageService);
  private readonly confirm = inject(ConfirmationService);
  private readonly labels = inject(Labels);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly attributeForm = viewChild(DynamicAttributeFormComponent);

  readonly pharmacy = inject(TenantService).hasFeature(PHARMACY_MODULE);
  readonly units = UNITS;
  readonly productTypes = PRODUCT_TYPE_OPTIONS;
  readonly supplyMethods = SUPPLY_METHOD_OPTIONS;
  /** Where a variant may be used, with the till first: most shops only sell there. */
  readonly channels: { control: string; label: LabelKey }[] = [
    { control: 'isAvailableForPos', label: 'product.inPos' }, { control: 'isAvailableForRetail', label: 'product.inRetail' },
    { control: 'isAvailableForMirMiv', label: 'product.inIssue' }, { control: 'isAvailableForProduction', label: 'product.inProduction' },
    { control: 'isAvailableForServices', label: 'product.inServices' }
  ];

  readonly saving = signal(false);
  readonly uploading = signal(false);
  readonly finding = signal(false);
  readonly hasAttributes = signal(false);
  dosageForms = FORMS;
  categories: CategoryModel[] = [];
  categoryOptions: Option[] = [];
  subCategoryOptions: Option[] = [];
  supplierOptions: Option[] = [];
  warehouseOptions: Option[] = [];
  industryOptions: { label: string; value: string }[] = [];
  private defaultIndustry: string | null = null;
  private attributeValues: VariantAttributeValueInput[] = [];
  private attributesValid = true;
  private imageDocId = crypto.randomUUID();
  private readonly opened = new Set<AbstractControl>();

  form = this.newForm();

  ngOnInit(): void {
    const quiet = <T>(call: Observable<T>) => call.pipe(catchError(() => of(null)));
    // Asked of a business with no industry of its own in the menu; a shop's is known, and is sent without asking.
    quiet(this.catalog.industries()).subscribe(r => {
      this.industryOptions = (r?.result?.industries ?? []).map(i => ({ label: i.name, value: i.code }));
      this.defaultIndustry = r?.result?.defaultIndustryCode ?? null;
      this.applyIndustry();
    });
    quiet(this.inventory.getCategories()).subscribe(r => {
      this.categories = (r?.result ?? []).filter(c => c.isActive);
      this.categoryOptions = this.categories.map(c => ({ label: c.name, value: c.id }));
    });
    quiet(this.suppliersApi.getSuppliers({ status: 'ACTIVE', pageSize: 500 })).subscribe(r =>
      this.supplierOptions = (r?.result?.data ?? []).map(s => ({ label: s.supplierName, value: s.id })));
    quiet(this.inventory.getWarehouses()).subscribe(r =>
      this.warehouseOptions = (r?.result ?? []).filter(w => w.isActive !== false).map(w => ({ label: w.name, value: w.id })));
    this.focus('[data-testid="product-name"]');
  }

  // ── The form ──────────────────────────────────────────────────────────────

  private newForm(): FormGroup {
    const whole = [Validators.min(0)];
    return this.fb.group({
      name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
      categoryId: [null], subCategoryId: [null], salt: [''], brand: [''], preferredSupplierId: [null],
      uomCode: [this.pharmacy ? 'PKT' : null, Validators.required],
      variants: this.fb.array([this.newVariant()]),
      shortName: [''], leadTimeDays: [null, whole], shelfLifeDays: [null, whole], weightKg: [null, whole], dimensions: [''],
      description: [''], notes: [''], imageUrl: [''],
      industryCode: [null],
      productType: ['STOCK_ITEM'], supplyMethod: ['PURCHASE'], isSaleable: [true], isPurchasable: [true], isStockable: [true],
      defaultProductionWarehouseId: [null], isBatchTracked: [this.pharmacy], isSerialTracked: [false],
      ...serviceSettingsControls()
    });
  }

  private newVariant(): FormGroup {
    const amount = [Validators.min(0), Validators.max(MOST)];
    return this.fb.group({
      variantName: ['', Validators.maxLength(200)], strength: [''], dosageForm: [''], packSize: [''], barcode: [''],
      purchasePrice: [null, [Validators.required, ...amount]], sellingPrice: [null, amount], mrp: [null, Validators.min(0.01)],
      reorderPoint: [null, amount], reorderQty: [null, amount], minStockLevel: [null, amount], maxStockLevel: [null, amount],
      saleOrderMinQty: [null, amount], saleOrderMaxQty: [null, amount], sku: [''], drapRegNo: [''],
      isAvailableForPos: [true], isAvailableForRetail: [false], isAvailableForMirMiv: [false], isAvailableForProduction: [false], isAvailableForServices: [false]
    }, { validators: mrpValidator });
  }

  get variants(): FormArray<FormGroup> { return this.form.get('variants') as FormArray<FormGroup>; }
  get isService(): boolean { return this.form.value.productType === 'SERVICE'; }
  get isManufactured(): boolean { return this.form.value.supplyMethod === 'MANUFACTURE'; }
  get asksIndustry(): boolean { return this.industryOptions.length > 0 && !(this.labels.industry() && this.defaultIndustry); }

  private applyIndustry(): void {
    const control = this.form.get('industryCode')!;
    if (!this.industryOptions.length) return;
    control.setValidators(Validators.required);
    control.setValue(control.value ?? this.defaultIndustry);
  }

  onCategoryChange(): void {
    this.form.patchValue({ subCategoryId: null });
    this.hasAttributes.set(false);
    this.subCategoryOptions = (this.categories.find(c => c.id === this.form.value.categoryId)?.subCategories ?? [])
      .filter(s => s.isActive).map(s => ({ label: s.name, value: s.id }));
  }

  /** A new type brings its own defaults; they can still be changed. */
  onProductTypeChange(): void {
    const d = classificationDefaults(this.form.value.productType);
    this.form.patchValue({ supplyMethod: d.supplyMethod, isSaleable: d.isSaleable, isPurchasable: d.isPurchasable, isStockable: d.isStockable });
    clearServiceSettingsUnlessService(this.form);
  }

  allowed(method: SupplyMethodCode): boolean { return isSupplyMethodAllowed(this.form.value.productType, method); }

  onAttributeValues(values: VariantAttributeValueInput[]): void { this.attributeValues = values; }
  onAttributeValidity(valid: boolean): void {
    this.attributesValid = valid;
    Promise.resolve().then(() => this.hasAttributes.set(!!this.attributeForm()?.attrs.length));
  }

  // ── Variants ──────────────────────────────────────────────────────────────

  isOpen(v: AbstractControl): boolean { return this.opened.has(v); }
  toggle(v: AbstractControl): void { if (!this.opened.delete(v)) this.opened.add(v); }

  @HostListener('document:keydown.f2', ['$event'])
  addVariant(e?: Event): void {
    e?.preventDefault();
    this.variants.push(this.newVariant());
    this.focus(`[data-variant="${this.variants.length - 1}"] input`);
  }

  removeVariant(i: number): void {
    const v = this.variants.at(i);
    const go = () => { this.opened.delete(v); this.variants.removeAt(i); };
    if (!v.dirty) return go();
    this.ask('product.removeTitle', 'product.removeText', 'common.remove', 'common.cancel', go, { name: v.value.variantName || i + 1 });
  }

  /** What a closed variant holds: "Reorder at 20, order 40 · POS". */
  summary(v: AbstractControl): string {
    const r = v.value;
    const level = r.reorderPoint > 0 ? this.labels.get(r.reorderQty > 0 ? 'product.sumLevelQty' : 'product.sumLevel', { n: r.reorderPoint, q: r.reorderQty ?? 0 }) : this.labels.get('product.sumNoLevel');
    return [level, ...this.channels.filter(c => r[c.control]).map(c => this.labels.get(c.label))].join(' \u00b7 ');
  }

  /** The first thing wrong with a field, once it was visited. */
  problem(group: AbstractControl, name: string): string {
    const c = group.get(name)!;
    if (!c.touched) return '';
    if (name === 'sellingPrice' && group.hasError('aboveMrp')) return this.labels.get('product.aboveMrp', { price: group.value.mrp });
    if (c.hasError('required')) return this.labels.get('product.needed');
    return c.invalid ? this.labels.get('product.wrong') : '';
  }

  // ── The catalogue ─────────────────────────────────────────────────────────

  readonly fromCatalog = (term: string): Observable<Found[]> => this.catalog.find(term).pipe(map(r => (r.result ?? []).map(p => ({
    variantUuid: String(p.catalogProductId), name: p.name, packSize: [p.medicine?.strength, p.medicine?.dosageForm, p.medicine?.packSize].filter(Boolean).join(', ') || null,
    unit: p.brand ?? '', product: p
  } as Found))));

  openCatalog(): void {
    this.finding.update(on => !on);
    if (this.finding()) this.focus('app-item-search input');
  }

  /** Fills what the catalogue knows; nothing already typed is lost where it knows nothing. */
  useCatalog({ product: p }: Found): void {
    const known = (o: Record<string, unknown>) => Object.fromEntries(Object.entries(o).filter(([, x]) => x != null && x !== ''));
    const m = p.medicine;
    this.form.patchValue(known({ name: p.name, salt: m?.genericName, brand: p.brand, description: p.description, uomCode: UNITS.find(u => u === p.uomCode) }));
    if (m?.dosageForm && !this.dosageForms.includes(m.dosageForm)) this.dosageForms = [...this.dosageForms, m.dosageForm];
    this.variants.at(0).patchValue(known({ strength: m?.strength, dosageForm: m?.dosageForm, packSize: m?.packSize, drapRegNo: m?.drapRegNo, mrp: p.mrp }));
    this.form.markAsDirty();
    this.finding.set(false);
    this.focus('[data-field="purchasePrice"]');
  }

  // ── The picture ───────────────────────────────────────────────────────────

  onImage(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    const failed = (e?: any) => { this.uploading.set(false); this.toast('error', e?.error?.message || this.labels.get('product.pictureFailed')); };
    this.uploading.set(true);
    this.attachments.upload(file, 'PRODUCT_IMAGE', this.imageDocId).subscribe({
      next: r => {
        if (!r.success) return failed({ error: r });
        this.attachments.getAttachments('PRODUCT_IMAGE', this.imageDocId).subscribe({
          next: list => {
            this.uploading.set(false);
            const latest = [...(list.result ?? [])].sort((a, b) => +new Date(b.uploadedDate) - +new Date(a.uploadedDate))[0];
            if (latest) this.form.patchValue({ imageUrl: latest.fileUrl });
          },
          error: failed
        });
      },
      error: failed
    });
  }
  imageSrc(): string { return this.attachments.resolveUrl(this.form.value.imageUrl); }

  // ── Saving ────────────────────────────────────────────────────────────────

  /** A scanner ends a barcode with Enter: that must not save a half filled form. */
  onEnter(e: Event): void {
    if (!(e.target as HTMLElement).closest('button, textarea, app-item-search')) e.preventDefault();
  }

  save(another = false): void {
    if (this.saving()) return;
    // With more than one, a variant is told apart by its name.
    const several = this.variants.length > 1;
    this.variants.controls.forEach(v => {
      const name = v.get('variantName')!;
      name.setErrors(several && !name.value.trim() ? { required: true } : null);
    });
    if (this.form.invalid || !this.attributesValid) return this.showProblem();

    this.saving.set(true);
    this.inventory.createProduct(this.payload()).subscribe({
      next: r => {
        if (!r.success) return this.failed(r.message);
        if (!this.attributeValues.length || r.result?.id == null) return this.saved(another);
        // The attributes belong to the first variant, known only now. A failure there does not undo the product.
        const unsaved = () => { this.toast('warn', this.labels.get('product.attributesFailed')); this.saved(another); };
        this.inventory.getProductById(r.result.id).subscribe({
          next: d => {
            const uuid = d.result?.variants?.find(v => v.isDefault)?.uuid;
            if (!uuid) return unsaved();
            this.inventory.setVariantAttributeValues(uuid, { values: this.attributeValues }).subscribe({ next: () => this.saved(another), error: unsaved });
          },
          error: unsaved
        });
      },
      error: e => this.failed(e.error?.message || e.error?.title)
    });
  }

  private payload(): CreateProductRequest {
    const raw = this.form.getRawValue();
    const text = (v: string | null) => v?.trim() || undefined;
    const name = raw.name.trim();
    const alone = raw.variants.length === 1;
    const details = (v: any, salt?: string): MedicineDetails => medicinePayload({ genericName: salt, strength: v.strength, dosageForm: v.dosageForm, packSize: v.packSize, drapRegNo: v.drapRegNo });
    // The only variant's details are the product's own. Of several, only the salt is shared.
    const medicine = alone ? details(raw.variants[0], raw.salt) : medicinePayload({ genericName: raw.salt });
    const variants = raw.variants.map((v: any, i: number): CreateProductVariantRequest => ({
      variantName: v.variantName.trim() || name, isDefault: i === 0,
      sku: text(v.sku), barcode: text(v.barcode),
      purchasePrice: v.purchasePrice, sellingPrice: v.sellingPrice ?? undefined, mrp: v.mrp ?? undefined,
      reorderPoint: v.reorderPoint ?? undefined, reorderQty: v.reorderQty ?? undefined,
      minStockLevel: v.minStockLevel ?? undefined, maxStockLevel: v.maxStockLevel ?? undefined,
      saleOrderMinQty: v.saleOrderMinQty ?? undefined, saleOrderMaxQty: v.saleOrderMaxQty ?? undefined,
      isAvailableForPos: !!v.isAvailableForPos, isAvailableForRetail: !!v.isAvailableForRetail, isAvailableForMirMiv: !!v.isAvailableForMirMiv,
      isAvailableForProduction: !!v.isAvailableForProduction, isAvailableForServices: !!v.isAvailableForServices,
      medicine: this.pharmacy && !alone && hasMedicine(details(v)) ? details(v) : undefined
    }));
    return {
      name, variants, medicine: this.pharmacy && hasMedicine(medicine) ? medicine : undefined,
      industryCode: raw.industryCode ?? undefined, categoryId: raw.categoryId ?? undefined, subCategoryId: raw.subCategoryId ?? undefined,
      brand: text(raw.brand), preferredSupplierId: raw.preferredSupplierId ?? undefined, uomCode: raw.uomCode ?? undefined,
      shortName: text(raw.shortName), leadTimeDays: raw.leadTimeDays ?? undefined, shelfLifeDays: raw.shelfLifeDays ?? undefined,
      weightKg: raw.weightKg ?? undefined, dimensions: text(raw.dimensions), description: text(raw.description), notes: text(raw.notes), imageUrl: raw.imageUrl || undefined,
      productType: raw.productType, supplyMethod: raw.supplyMethod, isSaleable: !!raw.isSaleable, isPurchasable: !!raw.isPurchasable, isStockable: !!raw.isStockable,
      defaultProductionWarehouseId: raw.defaultProductionWarehouseId ?? undefined,
      isBatchTracked: !!raw.isBatchTracked, isSerialTracked: !!raw.isSerialTracked, ...serviceSettingsPayload(raw)
    };
  }

  private showProblem(): void {
    this.form.markAllAsTouched();
    // A problem inside "More options" is shown, not hidden behind the link.
    const more = ['reorderPoint', 'reorderQty', 'minStockLevel', 'maxStockLevel', 'saleOrderMinQty', 'saleOrderMaxQty'];
    this.variants.controls.filter(v => more.some(f => v.get(f)!.invalid)).forEach(v => this.opened.add(v));
    this.toast('error', this.labels.get('product.fix'));
    this.focus('input.ng-invalid, select.ng-invalid, .above-mrp');
  }

  private failed(message?: string): void {
    this.saving.set(false);
    this.toast('error', message || this.labels.get('product.failed'));
  }

  private saved(another: boolean): void {
    this.saving.set(false);
    this.toast('success', this.labels.get('product.saved', { name: this.form.value.name.trim() }));
    if (!another) { this.form.markAsPristine(); setTimeout(() => this.goBack(), 1200); return; }
    this.form = this.newForm();
    this.opened.clear();
    this.subCategoryOptions = [];
    this.attributeValues = [];
    this.attributesValid = true;
    this.hasAttributes.set(false);
    this.imageDocId = crypto.randomUUID();
    this.applyIndustry();
    this.focus('[data-testid="product-name"]');
  }

  cancel(): void {
    if (!this.form.dirty) return this.goBack();
    this.ask('common.leaveTitle', 'common.leaveText', 'common.leave', 'common.stay', () => this.goBack());
  }
  goBack(): void { this.router.navigate(['/portal/pages/inventory/products']); }

  private ask(title: LabelKey, text: LabelKey, yes: LabelKey, no: LabelKey, accept: () => void, values?: Record<string, string | number>): void {
    this.confirm.confirm({ header: this.labels.get(title, values), message: this.labels.get(text, values), acceptLabel: this.labels.get(yes), rejectLabel: this.labels.get(no), rejectButtonStyleClass: 'p-button-text', accept });
  }
  private toast(severity: string, detail: string): void { this.messages.clear(); this.messages.add({ severity, detail, life: severity === 'success' ? 3000 : 8000 }); }
  private focus(selector: string): void { setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus()); }
}
