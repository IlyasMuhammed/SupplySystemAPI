import { Component, EventEmitter, Input, OnChanges, Output, SimpleChanges } from '@angular/core';
import { CommonModule } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, catchError, debounceTime, distinctUntilChanged, map, of, switchMap } from 'rxjs';
import { FormsModule } from '@angular/forms';
import { DropdownModule } from 'primeng/dropdown';
import {
  InventoryService,
  ProductListFilter,
  ProductListItemModel,
  ProductVariantModel,
  VariantAvailabilityChannel
} from '../../services/inventory.service';
import { AttachmentService } from '../../services/attachment.service';

/** Which ProductVariantModel flag each channel reads, for filtering the variant dropdown by it. */
const CHANNEL_FLAG: Record<VariantAvailabilityChannel, keyof ProductVariantModel> = {
  RETAIL:     'isAvailableForRetail',
  POS:        'isAvailableForPos',
  MIR_MIV:    'isAvailableForMirMiv',
  PRODUCTION: 'isAvailableForProduction',
  SERVICES:   'isAvailableForServices'
};

export interface VariantPickerSelection {
  productUuid: string | null;
  productName: string | null;
  variantId: number | null;
  variantUuid: string | null;
  variantSku: string | null;
  variantName: string | null;
  purchasePrice: number | null;
  uomCode: string | null;
  /** A31-C1 — the picked variant's own sale order quantity limits. Undefined/0 on either side = unconstrained. */
  saleOrderMinQty?: number | null;
  saleOrderMaxQty?: number | null;
}

// PV-004 §7.1/7.2 — two-level picker: Step 1 searchable product dropdown (product name + SKU),
// Step 2 variant dropdown (variant name + SKU + purchase price). For products with a single
// variant (the common case — every simple product still gets exactly one is_default=true variant
// per PV-001), the variant dropdown auto-selects and hides itself so the user only ever sees one
// control for single-SKU items like Cement.
interface ProductOption { label: string; value: string; terms: string; }

@Component({
  selector: 'app-product-variant-picker',
  standalone: true,
  imports: [CommonModule, FormsModule, DropdownModule],
  template: `
<div class="pvp-wrap">
  <div class="pvp-row">
    <img *ngIf="selectedProduct?.imageUrl" [src]="resolveImageUrl(selectedProduct!.imageUrl!)"
         alt="" class="pvp-thumb" />
    <div class="pvp-fields">
      <p-dropdown
        [options]="productOptions"
        [(ngModel)]="selectedProductUuid"
        (onChange)="onProductChange()"
        optionLabel="label" optionValue="value"
        [filter]="true" filterBy="label,terms"
        (onFilter)="onFilter($event.filter)"
        [placeholder]="productHint"
        [showClear]="!required"
        styleClass="w-full"
        appendTo="body">
      </p-dropdown>

      <p-dropdown
        *ngIf="showVariantDropdown"
        [options]="variantOptions"
        [(ngModel)]="selectedVariantUuid"
        (onChange)="onVariantChange()"
        optionLabel="label" optionValue="value"
        [placeholder]="variantHint"
        styleClass="w-full pvp-variant"
        appendTo="body">
      </p-dropdown>

      <div class="pvp-single-variant" *ngIf="!showVariantDropdown && singleVariant as v">
        <i class="pi pi-tag"></i> {{ v.variantName }} <span class="pvp-sku">({{ v.sku }})</span>
      </div>
    </div>
  </div>
</div>
  `,
  styles: [`
    .pvp-wrap { display: flex; flex-direction: column; gap: .4rem; }
    .pvp-row { display: flex; align-items: flex-start; gap: .6rem; }
    .pvp-fields { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: .4rem; }
    .pvp-thumb {
      width: 38px; height: 38px; object-fit: cover; border-radius: 8px;
      border: 1px solid var(--sms-border); flex-shrink: 0; margin-top: .1rem;
    }
    .pvp-variant { margin-top: 0; }
    .pvp-single-variant {
      font-size: .8rem; color: var(--sms-text-muted); display: flex; align-items: center; gap: .35rem;
    }
    .pvp-sku { color: var(--sms-text-faint); }
    .w-full { width: 100%; }
  `]
})
export class ProductVariantPickerComponent implements OnChanges {
  @Input() products: ProductListItemModel[] = [];
  @Input() productUuid: string | null = null;
  @Input() variantUuid: string | null = null;
  @Input() required = false;
  /** Also emit selectionChange for the product the page started with, once its variants are known. */
  @Input() announcePreset = false;
  /** What the two empty boxes say. */
  @Input() productHint = 'Select product…';
  @Input() variantHint = 'Select variant…';
  /** Restricts the variant dropdown to variants checked for this channel. The product list (Step 1)
   *  is expected to already be filtered the same way by whoever loaded it — this only guards Step 2,
   *  since one product can have both eligible and ineligible variants. */
  @Input() channel: VariantAvailabilityChannel | null = null;
  @Output() selectionChange = new EventEmitter<VariantPickerSelection>();

  selectedProductUuid: string | null = null;
  selectedVariantUuid: string | null = null;

  /**
   * Set to also look the typed text up on the server (with these filters), for a catalogue too large to hand over whole:
   * `products` is then only what is offered before anything is typed.
   */
  @Input() serverSearch: ProductListFilter | null = null;

  productOptions: ProductOption[] = [];
  private readonly typed$ = new Subject<string>();
  variantOptions: { label: string; value: string }[] = [];
  variants: ProductVariantModel[] = [];
  showVariantDropdown = false;
  singleVariant: ProductVariantModel | null = null;

  private productsById = new Map<string, ProductListItemModel>();

  get selectedProduct(): ProductListItemModel | null {
    return this.selectedProductUuid ? this.productsById.get(this.selectedProductUuid) ?? null : null;
  }

  constructor(
    private inventoryService: InventoryService,
    private attachmentService: AttachmentService
  ) {
    this.typed$.pipe(
      debounceTime(300),
      distinctUntilChanged(),
      switchMap(search => this.inventoryService.getProducts({ ...this.serverSearch, search, page: 1, pageSize: 50 }).pipe(
        map(res => ({ search, found: res.result?.data ?? [] })),
        catchError(() => of({ search, found: [] as ProductListItemModel[] })))),
      takeUntilDestroyed()
    ).subscribe(r => this.offer(r.search, r.found));
  }

  onFilter(text: string | null | undefined): void {
    const search = (text ?? '').trim();
    if (this.serverSearch && search.length >= 2) this.typed$.next(search);
  }

  /** Adds what the server found to the list; `terms` keeps a match on barcode or short name from being filtered out again. */
  private offer(search: string, found: ProductListItemModel[]): void {
    const foundIds = new Set(found.map(p => p.uuid));
    const keep = this.products.filter(p => !foundIds.has(p.uuid));
    const chosen = this.selectedProduct;
    if (chosen && !foundIds.has(chosen.uuid) && !keep.some(p => p.uuid === chosen.uuid)) keep.push(chosen);
    found.forEach(p => this.productsById.set(p.uuid, p));
    this.productOptions = [...found.map(p => this.option(p, search)), ...keep.map(p => this.option(p))];
  }

  private option(p: ProductListItemModel, terms = ''): ProductOption {
    return { label: `${p.name} (${p.sku})`, value: p.uuid, terms };
  }

  resolveImageUrl(url: string): string {
    return this.attachmentService.resolveUrl(url);
  }

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['products']) {
      // With server search the chosen product may not be in the list handed over: keep offering it.
      const chosen = this.serverSearch ? this.selectedProduct : null;
      const list = chosen && !this.products.some(p => p.uuid === chosen.uuid) ? [...this.products, chosen] : this.products;
      this.productsById.clear();
      this.productOptions = list.map(p => {
        this.productsById.set(p.uuid, p);
        return this.option(p);
      });
    }

    if (changes['productUuid'] && this.productUuid !== this.selectedProductUuid) {
      this.selectedProductUuid = this.productUuid;
      if (!this.selectedProductUuid) {
        this.resetVariants();
      } else if (this.serverSearch && !this.productsById.has(this.selectedProductUuid)) {
        this.fetchSelected(this.selectedProductUuid);
      } else {
        this.loadVariants(this.selectedProductUuid, this.variantUuid ?? null, /*emit*/ this.announcePreset);
      }
    } else if (changes['variantUuid'] && !changes['productUuid'] && this.variantUuid !== this.selectedVariantUuid) {
      this.selectedVariantUuid = this.variantUuid;
    }
  }

  /** A saved line whose product is not on the first page (or is no longer active): look that one up. */
  private fetchSelected(uuid: string): void {
    this.resetVariants();
    this.inventoryService.getProducts({ uuid, activeOnly: false, page: 1, pageSize: 1 }).subscribe({
      next: res => {
        const found = res.result?.data?.find(p => p.uuid === uuid);
        if (!found || this.selectedProductUuid !== uuid) return;
        if (!this.productsById.has(uuid)) {
          this.productsById.set(uuid, found);
          this.productOptions = [...this.productOptions, this.option(found)];
        }
        this.loadVariants(uuid, this.variantUuid ?? null, /*emit*/ this.announcePreset);
      },
      error: () => {}
    });
  }

  onProductChange(): void {
    if (!this.selectedProductUuid) {
      this.resetVariants();
      this.emitSelection();
      return;
    }
    this.loadVariants(this.selectedProductUuid, null, /*emit*/ true);
  }

  onVariantChange(): void {
    this.singleVariant = null;
    this.emitSelection();
  }

  private resetVariants(): void {
    this.variants = [];
    this.variantOptions = [];
    this.showVariantDropdown = false;
    this.singleVariant = null;
    this.selectedVariantUuid = null;
  }

  private loadVariants(productUuid: string, preselectVariantUuid: string | null, emit: boolean): void {
    const product = this.productsById.get(productUuid);
    if (!product) { this.resetVariants(); return; }

    this.inventoryService.getProductById(product.id).subscribe({
      next: res => {
        const all = res?.result?.variants ?? [];
        this.variants = this.channel ? all.filter(v => !!v[CHANNEL_FLAG[this.channel!]]) : all;
        const activeVariants = this.variants.filter(v => v.isActive);

        if (activeVariants.length <= 1) {
          const only = activeVariants[0] ?? this.variants.find(v => v.isDefault) ?? this.variants[0] ?? null;
          this.showVariantDropdown = false;
          this.singleVariant = only;
          this.selectedVariantUuid = only?.uuid ?? null;
        } else {
          this.showVariantDropdown = true;
          this.singleVariant = null;
          this.variantOptions = activeVariants.map(v => ({
            label: `${v.variantName} — ${v.sku} — ${v.purchasePrice.toLocaleString()}`,
            value: v.uuid
          }));
          // Falls back to the product's default variant (not null) when nothing was explicitly
          // preselected — otherwise a multi-variant product pick emitted with variantUuid: null,
          // and every consumer (PO/PR/Quotation line items) gates populating item description/
          // UoM/price on variantUuid being set, so the whole row silently stayed blank until the
          // user separately opened this dropdown too. The dropdown still shows and can be
          // changed — this only fixes what's selected by default.
          this.selectedVariantUuid = preselectVariantUuid && activeVariants.some(v => v.uuid === preselectVariantUuid)
            ? preselectVariantUuid
            : (activeVariants.find(v => v.isDefault)?.uuid ?? activeVariants[0].uuid);
        }

        if (emit) this.emitSelection();
      },
      error: () => { this.resetVariants(); if (emit) this.emitSelection(); }
    });
  }

  private emitSelection(): void {
    const product = this.selectedProductUuid ? this.productsById.get(this.selectedProductUuid) ?? null : null;
    const variant = this.variants.find(v => v.uuid === this.selectedVariantUuid) ?? this.singleVariant;

    this.selectionChange.emit({
      productUuid:   this.selectedProductUuid,
      productName:   product?.name ?? null,
      variantId:     variant?.id ?? null,
      variantUuid:   this.selectedVariantUuid,
      variantSku:    variant?.sku ?? null,
      variantName:   variant?.variantName ?? null,
      purchasePrice: variant?.purchasePrice ?? null,
      uomCode:       product?.uomCode ?? null,
      saleOrderMinQty: variant?.saleOrderMinQty ?? null,
      saleOrderMaxQty: variant?.saleOrderMaxQty ?? null
    });
  }
}
