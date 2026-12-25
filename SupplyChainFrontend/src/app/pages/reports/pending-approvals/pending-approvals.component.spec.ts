import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { PendingApprovalsComponent } from './pending-approvals.component';
import { ReportsService } from '../../../services/reports.service';
import { PdfService } from '../../../services/pdf.service';
import { TenantService } from '../../service/tenant.service';

describe('PendingApprovalsComponent', () => {
  const item = (entityType: string, entityUuid: string, status: string, day: number) => {
    const d = new Date(); d.setDate(d.getDate() - day);
    return { module: 'Finance', entityType, entityNumber: entityUuid, entityUuid, status, description: null, createdDate: `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}T10:00:00` };
  };

  it('says how long each has waited, opens it, and shows one kind at a time', async () => {
    const reports = jasmine.createSpyObj<ReportsService>('ReportsService', ['getPendingApprovals']);
    reports.getPendingApprovals.and.returnValue(of({ success: true, message: '', result: [item('Purchase Requisition', 'pr', 'SUBMITTED', 9), item('Goods Receipt', 'gr', 'PENDING_QC', 1), item('Invoice', 'in', 'Awaiting Approval (Variance)', 0)] }) as any);
    await TestBed.configureTestingModule({
      imports: [PendingApprovalsComponent],
      providers: [provideNoopAnimations(), provideRouter([]), { provide: ReportsService, useValue: reports }, { provide: PdfService, useValue: {} }, { provide: TenantService, useValue: { tenant: () => null } }]
    }).compileComponents();
    const fixture = TestBed.createComponent(PendingApprovalsComponent), page = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
    const all = (id: string) => Array.from(page.querySelectorAll(`[data-testid="${id}"]`));
    expect(all('days').map(e => e.textContent!.trim())).toEqual(['9 days', '1 day', 'Today']);
    expect(all('open').map(e => e.getAttribute('href'))).toEqual(['/portal/pages/demand/requisitions/pr', '/portal/pages/warehouse/grn/gr', '/portal/pages/finance/invoices/in']);
    expect(page.textContent).toContain('A yes: the amount differs');
    (page.querySelector('[data-testid="kind-Goods Receipt"]') as HTMLElement).click();
    fixture.detectChanges();
    expect(all('days').length).toBe(1);
  });
});
