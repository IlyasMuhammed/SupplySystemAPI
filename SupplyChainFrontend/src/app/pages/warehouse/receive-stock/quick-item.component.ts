import { Component, ElementRef, EventEmitter, Input, OnInit, Output, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { switchMap } from 'rxjs';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { InventoryService } from '../../../services/inventory.service';
import { ReceiveItem, ReceiveStockService } from '../../../services/receive-stock.service';
import { PHARMACY_MODULE } from '../../../shared/medicine';
import { TenantService } from '../../service/tenant.service';
import { ItemSearchComponent } from './item-search.component';

const UNITS = [['PKT', 'Packet'], ['BOX', 'Box'], ['EA', 'Each'], ['SET', 'Set'], ['PAIR', 'Pair'], ['KG', 'Kilogram'], ['LTR', 'Litre'], ['MTR', 'Meter']];

/** A pack nobody has entered yet: just enough to receive it now, marked to be completed later. Or an item already there, under another barcode. */
@Component({
  selector: 'app-quick-item',
  standalone: true,
  imports: [FormsModule, ButtonModule, InputTextModule, LabelPipe, ItemSearchComponent],
  template: `
<section class="quick" role="dialog" aria-modal="false" aria-labelledby="quick-title" data-testid="quick-item" (keydown.escape)="closed.emit()">
  <div class="top">
    <h2 id="quick-title">{{ (barcode ? 'quick.title' : 'quick.titleName') | label }}</h2>
    @if (canCreate && barcode) {
      <button type="button" class="link" (click)="have.set(!have())" data-testid="quick-have">{{ (have() ? 'quick.isNew' : 'quick.have') | label }}</button>
    }
  </div>
  @if (!canCreate) { <p>{{ 'quick.notAllowed' | label }}</p> }
  @if (have()) {
    <div class="fields">
      <label class="wide">{{ 'quick.haveHint' | label }}<app-item-search (chosen)="useExisting($event)" [scan]="false"></app-item-search></label>
    </div>
  } @else {
    <div class="fields">
      @if (barcode) { <label>{{ 'quick.barcode' | label }}<input pInputText [value]="barcode" readonly tabindex="-1" /></label> }
      <label>{{ 'quick.category' | label }}
        <select class="p-inputtext" [(ngModel)]="categoryId" name="category" data-testid="quick-category">
          <option [ngValue]="null"></option>
          @for (c of categories(); track c.id) { <option [ngValue]="c.id">{{ c.name }}</option> }
        </select></label>
      <label class="wide">{{ 'quick.name' | label }}<input #nameBox pInputText [(ngModel)]="name" name="name" maxlength="200" data-testid="quick-name" (keydown.enter)="add()" /></label>
      <label>{{ 'quick.unit' | label }}
        <select class="p-inputtext" [(ngModel)]="unit" name="unit" data-testid="quick-unit">
          @for (u of units; track u[0]) { <option [value]="u[0]">{{ u[1] }}</option> }
        </select></label>
      @if (pharmacy) { <label>{{ 'quick.perPack' | label }}<input pInputText type="number" min="1" step="1" [(ngModel)]="perPack" name="perPack" data-testid="quick-pack" (keydown.enter)="add()" /></label> }
    </div>
    @if (pharmacy) { <label class="check"><input type="checkbox" [(ngModel)]="medicine" name="medicine" data-testid="quick-medicine" />{{ 'quick.batchNeeded' | label }}</label> }
  }
  @if (error()) { <p class="bad" role="alert" data-testid="quick-error">{{ error() }}</p> }
  <div class="end">
    <p-button [label]="'common.cancel' | label" severity="secondary" [text]="true" (onClick)="closed.emit()"></p-button>
    @if (!have()) { <p-button [label]="'quick.add' | label" icon="pi pi-plus" [loading]="saving()" (onClick)="add()" data-testid="quick-add"></p-button> }
  </div>
</section>`,
  styles: [`
.quick { margin: 0 18px 16px; padding: 16px 18px; border: 1px solid var(--sms-primary-soft-border); border-radius: 8px; background: var(--sms-surface-2); }
.top { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 8px 16px; align-items: center; margin-bottom: 12px; }
h2 { margin: 0; font-size: 1.05rem; font-weight: 600; }
.fields { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 12px; }
.fields label { display: flex; flex-direction: column; gap: 6px; font-weight: 600; font-size: .86rem; margin: 0; }
.wide { grid-column: span 2; }
input:not([type=checkbox]), select { width: 100%; min-height: 40px; font-weight: 400; }
select { background: var(--sms-surface) url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='12' fill='none' stroke='%237b8794' stroke-width='1.6'%3E%3Cpath d='M2 4l4 4 4-4'/%3E%3C/svg%3E") no-repeat right 10px center; padding-right: 28px; }
.check { display: flex; align-items: center; gap: 8px; margin: 12px 0 0; }
.link { border: 0; background: none; color: var(--sms-primary-text); font: inherit; font-weight: 600; cursor: pointer; padding: 6px 0; }
.bad { color: var(--sms-danger); margin: 12px 0 0; }
.end { display: flex; justify-content: flex-end; gap: 8px; margin-top: 12px; }
@media (max-width: 480px) { .wide { grid-column: auto; } }
`]
})
export class QuickItemComponent implements OnInit {
  @Input() barcode = '';
  @Input() name = '';
  @Input() canCreate = true;
  @Output() readonly added = new EventEmitter<{ item: ReceiveItem; note?: string }>();
  @Output() readonly closed = new EventEmitter<void>();

  private readonly api = inject(ReceiveStockService);
  private readonly inventory = inject(InventoryService);
  private readonly labels = inject(Labels);
  private readonly nameBox = viewChild<ElementRef<HTMLInputElement>>('nameBox');
  readonly pharmacy = inject(TenantService).hasFeature(PHARMACY_MODULE);

  readonly units = UNITS;
  readonly categories = signal<{ id: number; name: string }[]>([]);
  readonly have = signal(false);
  readonly saving = signal(false);
  readonly error = signal('');
  categoryId: number | null = null;
  unit = this.pharmacy ? 'PKT' : 'EA';
  perPack: number | null = null;
  medicine = this.pharmacy;

  ngOnInit(): void {
    this.have.set(!this.canCreate);
    if (this.canCreate) this.inventory.getCategories().subscribe({ next: (r) => this.categories.set((r.result ?? []).filter((c) => c.isActive)), error: () => {} });
    setTimeout(() => this.nameBox()?.nativeElement.focus());
  }

  add(): void {
    if (this.saving()) return;
    const name = this.name.trim();
    if (!name) return this.error.set(this.labels.get('quick.needName'));
    // A medicine is recognised by its details: without the pack count it would be received with no batch asked.
    if (this.medicine && !((this.perPack ?? 0) >= 1)) return this.error.set(this.labels.get('quick.needPack'));
    this.error.set('');
    this.saving.set(true);
    this.inventory.createProduct({
      name, categoryId: this.categoryId ?? undefined, uomCode: this.unit, needsReview: true, isBatchTracked: this.medicine || undefined,
      medicine: this.medicine ? { packSize: `${Math.floor(this.perPack!)}'s` } : undefined,
      variants: [{ variantName: name, purchasePrice: 0, barcode: this.barcode || undefined, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: false, isAvailableForProduction: false, isAvailableForServices: false }]
    }).pipe(switchMap((r) => this.api.byBarcode(this.barcode || r.result!.sku))).subscribe({
      next: ([item]) => { this.saving.set(false); if (item) this.added.emit({ item }); else this.error.set(this.labels.get('quick.failed')); },
      error: (e) => this.fail(e)
    });
  }

  useExisting(item: ReceiveItem): void {
    if (!this.barcode) return this.added.emit({ item });
    this.api.linkBarcode(item.variantUuid, this.barcode).subscribe({
      next: (kept) => this.added.emit({ item: kept ? { ...item, barcode: this.barcode } : item, note: kept ? undefined : this.labels.get('quick.keptBarcode', { name: item.name }) }),
      error: (e) => this.fail(e)
    });
  }

  private fail(e: { error?: { message?: string } }): void { this.saving.set(false); this.error.set(e?.error?.message || this.labels.get('quick.failed')); }
}
