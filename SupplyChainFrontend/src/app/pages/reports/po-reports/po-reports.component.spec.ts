import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { of } from 'rxjs';
import { PoReportsComponent } from './po-reports.component';
import { ReportsService } from '../../../services/reports.service';
import { PdfService } from '../../../services/pdf.service';
import { TenantService } from '../../service/tenant.service';

describe('PoReportsComponent', () => {
  it('asks for the days picked, not a day early, and says a status in words', async () => {
    const reports = jasmine.createSpyObj<ReportsService>('ReportsService', ['getPoSummary', 'getSpendBySupplier']);
    reports.getPoSummary.and.returnValue(of({ success: true, message: '', result: [{ status: 'PARTIALLY_RECEIVED', count: 2, totalValue: 300 }, { status: 'CANCELLED', count: 1, totalValue: 50 }] }) as any);
    reports.getSpendBySupplier.and.returnValue(of({ success: true, message: '', result: [{ supplierName: 'A', poCount: 2, totalSpend: 200 }, { supplierName: 'B', poCount: 1, totalSpend: 100 }] }) as any);
    await TestBed.configureTestingModule({
      imports: [PoReportsComponent],
      providers: [provideNoopAnimations(), { provide: ReportsService, useValue: reports }, { provide: PdfService, useValue: {} }, { provide: TenantService, useValue: { tenant: () => null } }]
    }).compileComponents();
    const fixture = TestBed.createComponent(PoReportsComponent), c = fixture.componentInstance;
    fixture.detectChanges();
    c.dateFrom = new Date(2026, 11, 1);
    c.dateTo = new Date(2026, 11, 31);
    c.load();
    expect(reports.getPoSummary.calls.mostRecent().args[0]).toEqual({ dateFrom: '2026-12-01', dateTo: '2026-12-31' });
    expect(fixture.nativeElement.textContent).toContain('Some received');
    expect([c.orders, c.ordersWorth, c.share(c.spendItems[1])]).toEqual([3, 350, 50]);
  });
});
