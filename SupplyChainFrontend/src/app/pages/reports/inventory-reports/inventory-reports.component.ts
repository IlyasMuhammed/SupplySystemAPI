import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FLOW } from '../../../shared/flow';
import { FormsModule } from '@angular/forms';
import { TableModule } from 'primeng/table';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import { ReportsService, StockLevelItem, ReorderAlertItem, InventoryValuationItem } from '../../../services/reports.service';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { SearchKeyDirective } from '../../../shared/directives/search-key.directive';
import { PdfService } from '../../../services/pdf.service';

@Component({
  selector: 'app-inventory-reports',
  standalone: true,
  imports: [CommonModule, FormsModule, TableModule, ButtonModule, InputTextModule, ToastModule, IconFieldModule, InputIconModule, SearchKeyDirective, LabelPipe, ...FLOW],
  templateUrl: './inventory-reports.component.html',
  providers: [MessageService]
})
export class InventoryReportsComponent implements OnInit {
  readonly labels = inject(Labels);
  stockLevels:  StockLevelItem[]          = [];
  reorderAlerts: ReorderAlertItem[]       = [];
  valuation:    InventoryValuationItem[]  = [];
  isLoadingStock    = true;
  isLoadingReorder  = true;
  isLoadingVal      = true;

  find = '';
  onlyOut = false;

  /** The stock lines that match what is typed and pressed. */
  get shownStock(): StockLevelItem[] {
    const q = this.find.trim().toLowerCase();
    if (!q && !this.onlyOut) return this.stockLevels;
    if (this.shownFor === `${q}|${this.onlyOut}` && this.shownOf === this.stockLevels) return this.shown;
    this.shownFor = `${q}|${this.onlyOut}`;
    this.shownOf = this.stockLevels;
    return this.shown = this.stockLevels.filter(r =>
      (!q || r.productName.toLowerCase().includes(q) || (r.sku ?? '').toLowerCase().includes(q)) && (!this.onlyOut || r.qtyAvailable <= 0));
  }
  private shown: StockLevelItem[] = [];
  private shownFor = '';
  private shownOf: StockLevelItem[] | null = null;

  stockWorth = 0;
  inStock = 0;
  outOfStock = 0;

  /** A thing is counted once, however many places hold it. */
  private count(): void {
    const free = new Map<string, number>();
    for (const r of this.stockLevels) {
      const key = r.sku ?? r.productName;
      free.set(key, (free.get(key) ?? 0) + r.qtyAvailable);
    }
    this.stockWorth = this.stockLevels.reduce((s, r) => s + r.stockValue, 0);
    this.inStock = [...free.values()].filter(n => n > 0).length;
    this.outOfStock = free.size - this.inStock;
  }

  constructor(private reports: ReportsService, private msg: MessageService, private pdf: PdfService) {}
  ngOnInit(): void { this.load(); }

  downloadStockLevels(): void {
    this.pdf.downloadTableReport({
      title: this.labels.english('stockRep.stock'),
      fileName: 'stock-levels',
      columns: [this.labels.english('rep.item'), this.labels.english('rep.code'), this.labels.english('rep.where'), this.labels.english('stockRep.in'), this.labels.english('stockRep.kept'), this.labels.english('stockRep.free'), this.labels.english('stockRep.cost'), this.labels.english('stockRep.worth')],
      rows: this.stockLevels.map(r => [
        r.productName, r.sku ?? '—', r.warehouseName ?? '—',
        r.qtyOnHand, r.qtyReserved, r.qtyAvailable,
        r.unitCost.toFixed(2), r.stockValue.toFixed(2)
      ]),
      totalsRow: ['', '', 'TOTAL', '', '', '', '', this.stockLevels.reduce((s, r) => s + r.stockValue, 0).toFixed(2)],
      accentColor: [99, 102, 241]
    });
  }

  downloadReorderAlerts(): void {
    this.pdf.downloadTableReport({
      title: this.labels.english('stockRep.toOrder'),
      fileName: 'reorder-alerts',
      columns: [this.labels.english('rep.item'), this.labels.english('rep.code'), this.labels.english('rep.where'), this.labels.english('stockRep.now'), this.labels.english('stockRep.lowest'), this.labels.english('stockRep.order'), this.labels.english('stockRep.short')],
      rows: this.reorderAlerts.map(r => [
        r.productName, r.sku ?? '—', r.warehouseName ?? '—',
        r.qtyOnHand, r.reorderPoint, r.reorderQty, r.shortfall
      ]),
      accentColor: [239, 68, 68]
    });
  }

  downloadValuation(): void {
    this.pdf.downloadTableReport({
      title: this.labels.english('stockRep.byPlace'),
      fileName: 'inventory-valuation',
      columns: [this.labels.english('stockRep.place'), this.labels.english('stockRep.items'), this.labels.english('stockRep.in'), this.labels.english('stockRep.worth')],
      rows: this.valuation.map(r => [r.warehouseName ?? '—', r.productCount, r.totalQty, r.totalValue.toFixed(2)]),
      totalsRow: ['TOTAL', this.valuation.reduce((s, r) => s + r.productCount, 0), this.valuation.reduce((s, r) => s + r.totalQty, 0), this.valuation.reduce((s, r) => s + r.totalValue, 0).toFixed(2)],
      accentColor: [99, 102, 241]
    });
  }

  load(): void {
    this.isLoadingStock   = true;
    this.isLoadingReorder = true;
    this.isLoadingVal     = true;

    this.reports.getStockLevels().subscribe({
      next: r => { this.isLoadingStock = false; this.stockLevels = r.success ? r.result : []; this.count(); },
      error: () => { this.isLoadingStock = false; }
    });

    this.reports.getReorderAlerts().subscribe({
      next: r => { this.isLoadingReorder = false; this.reorderAlerts = r.success ? r.result : []; },
      error: () => { this.isLoadingReorder = false; }
    });

    this.reports.getInventoryValuation().subscribe({
      next: r => { this.isLoadingVal = false; this.valuation = r.success ? r.result : []; },
      error: () => { this.isLoadingVal = false; }
    });
  }
}
