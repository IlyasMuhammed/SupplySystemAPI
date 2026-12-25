import { Component } from '@angular/core';
import { CommonModule } from '@angular/common';
import { PricelistGridComponent } from '../../../shared/supplier-pricelist/pricelist-grid.component';
import { AuthService } from '../../service/auth.service';
import { LabelPipe } from '../../../layout/labels/labels';
import { FLOW } from '../../../shared/flow';

/** A45 §4 C4 — Purchase → Supplier Pricelists: every vendor price, filtered by product, vendor, active, and search. */
@Component({
  selector: 'app-supplier-pricelist-list',
  standalone: true,
  imports: [CommonModule, PricelistGridComponent, LabelPipe, ...FLOW],
  template: `
<sf-page [crumbs]="[('group.buying' | label), ('prices.title' | label)]">
  <div class="sf-body sx">
    <div class="sf-lr-head"><div><h1>{{ 'prices.title' | label }} </h1><div class="sf-sub">{{ 'prices.subtitle' | label }}</div></div><div class="sx-act"></div></div>
    <app-pricelist-grid [showFilters]="true" [canEdit]="canEdit"></app-pricelist-grid>
  </div>
</sf-page>`
})
export class SupplierPricelistListComponent {
  constructor(private auth: AuthService) {}

  /** Writing a price follows the purchase order write permissions (A45 D-8). */
  get canEdit(): boolean {
    return this.auth.hasPermission('PO_CREATE') || this.auth.hasPermission('PO_EDIT');
  }
}
