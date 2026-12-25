import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { of } from 'rxjs';
import { InventoryReportsComponent } from './inventory-reports.component';
import { ReportsService } from '../../../services/reports.service';
import { PdfService } from '../../../services/pdf.service';
import { TenantService } from '../../service/tenant.service';

describe('InventoryReportsComponent', () => {
  const row = (productName: string, sku: string, warehouseName: string, free: number, stockValue: number) =>
    ({ productName, sku, warehouseName, qtyOnHand: free, qtyReserved: 0, qtyAvailable: free, unitCost: 1, stockValue });
  const ok = (result: any) => of({ success: true, message: '', result }) as any;

  async function setup() {
    const reports = jasmine.createSpyObj<ReportsService>('ReportsService', ['getStockLevels', 'getReorderAlerts', 'getInventoryValuation']);
    reports.getStockLevels.and.returnValue(ok([row('Panadol', 'PAN', 'Shop', 0, 0), row('Panadol', 'PAN', 'Store', 60, 600), row('Flagyl', 'FLA', 'Shop', 0, 0), row('Risek', 'RIS', 'Shop', 5, 50)]));
    reports.getReorderAlerts.and.returnValue(ok([]));
    reports.getInventoryValuation.and.returnValue(ok([]));
    await TestBed.configureTestingModule({
      imports: [InventoryReportsComponent],
      providers: [provideNoopAnimations(), { provide: ReportsService, useValue: reports }, { provide: PdfService, useValue: {} }, { provide: TenantService, useValue: { tenant: () => null } }]
    }).compileComponents();
    const fixture = TestBed.createComponent(InventoryReportsComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('counts a thing once however many places hold it, and adds up what the stock is worth', async () => {
    const c = (await setup()).componentInstance;
    expect([c.stockWorth, c.inStock, c.outOfStock]).toEqual([650, 2, 1]);
  });

  it('finds by name or code, and shows only the lines with nothing left', async () => {
    const c = (await setup()).componentInstance;
    c.find = ' ris ';
    expect(c.shownStock.map(r => r.productName)).toEqual(['Risek']);
    c.find = '';
    c.onlyOut = true;
    expect(c.shownStock.map(r => `${r.productName} ${r.warehouseName}`)).toEqual(['Panadol Shop', 'Flagyl Shop']);
    expect(c.shownStock).withContext('the same list until something changes, or the table would start again').toBe(c.shownStock);
  });
});
