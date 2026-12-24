import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ShopDashboardComponent } from './shop-dashboard.component';
import { HomeComponent } from './home.component';
import { Dashboard } from './dashboard';
import { PHARMACY_LAYOUT } from '../../layout/industry/industry-layouts';
import { AuthService } from '../service/auth.service';
import { TenantService } from '../service/tenant.service';
import { SetupIncompleteBannerComponent } from '../onboarding/setup-banner/setup-incomplete-banner.component';
import { OnboardingChecklistWidgetComponent } from '../onboarding/checklist/onboarding-checklist-widget.component';

@Component({ selector: 'app-setup-incomplete-banner', standalone: true, template: '' }) class BannerStub {}
@Component({ selector: 'app-onboarding-checklist-widget', standalone: true, template: '' }) class ChecklistStub {}
@Component({ selector: 'app-dashboard', standalone: true, template: 'general' }) class GeneralStub {}
@Component({ selector: 'app-shop-dashboard', standalone: true, template: 'shop', inputs: ['layout'] }) class ShopStub {}

const ALL = ['POS_ORDER_VIEW', 'POS_SHIFT_VIEW', 'POS_ORDER_CREATE', 'INVENTORY_VIEW', 'GOODS_RECEIVE'];
const day = (date: string, netTotal: number, billCount = 1) => ({ date: `${date}T00:00:00`, netTotal, billCount, returnCount: 0 });
const POS = {
  currencyCode: 'PKR', today: { ...day('2026-12-25', 38450, 64), returnCount: 1 },
  lastDays: ['19', '20', '21', '22', '23', '24'].map((d) => day(`2026-12-${d}`, 50000)).concat(day('2026-12-25', 38450, 64)),
  openShifts: [{ uuid: 's', shiftNumber: 'S1', storeName: 'Main', terminalName: 'Till 1', openedByName: 'Bilal', openedAt: '2026-12-25T04:00:00Z', expectedCash: 21900.5 }]
};
const row = (productName: string, daysLeft: number) => ({ inventoryItemId: 1, sku: 'x', productName, warehouseName: 'Main', expiryDate: '', daysLeft, quantity: 1, value: 1 });
const EXPIRY = { days: 90, expiredCount: 1, expiredValue: 0, expiringCount: 3, expiringValue: 0, rows: [row('Old Syrup', -2), row('Panadol', 10), row('Panadol', 40), row('Risek', 80)] };
const LOW = [{ productUuid: 'a', productName: 'Augmentin' }, { productUuid: 'a', productName: 'Augmentin' }, { productUuid: 'b', productName: 'Ventolin' }];
const SUMMARY = {
  generatedAt: '', procurement: { purchaseOrders: [{ status: 'SENT', count: 2 }, { status: 'CLOSED', count: 9 }], requisitions: [] },
  payables: { invoices: [], outstanding: [], overdue: [{ currency: 'PKR', amount: 45200, count: 1 }] }, attention: [{ key: 'AP_OVERDUE', count: 1 }]
};

describe('ShopDashboardComponent', () => {
  let fixture: ComponentFixture<ShopDashboardComponent>;
  let http: HttpTestingController;

  function setup(permissions = ALL) {
    TestBed.configureTestingModule({
      imports: [ShopDashboardComponent],
      providers: [
        provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: AuthService, useValue: { hasPermission: (c: string) => permissions.includes(c), hasAnyPermission: (...c: string[]) => c.some((x) => permissions.includes(x)) } },
        { provide: TenantService, useValue: { tenant: signal({ orgName: 'Al-Shifa Pharmacy', enabledFeatureCodes: ['MODULE_PHARMACY'] }), hasFeature: () => true } }
      ]
    }).overrideComponent(ShopDashboardComponent, {
      remove: { imports: [SetupIncompleteBannerComponent, OnboardingChecklistWidgetComponent] }, add: { imports: [BannerStub, ChecklistStub] }
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ShopDashboardComponent);
    fixture.componentInstance.layout = PHARMACY_LAYOUT;
    fixture.detectChanges();
  }
  const answer = (part: string, result: unknown) => http.expectOne((r) => r.url.includes(part)).flush({ success: true, result });
  const answerAll = () => {
    answer('/pos/dashboard', POS); answer('/expiry-stock', EXPIRY); answer('/reorder-alerts', LOW); answer('/dashboard/summary', SUMMARY);
    fixture.detectChanges();
  };
  const text = (id: string): string => fixture.nativeElement.querySelector(`[data-testid="${id}"]`)?.textContent.replace(/\s+/g, ' ').trim() ?? '';

  afterEach(() => http.verify());

  it('shows the shop, the four numbers and the two everyday buttons', () => {
    setup(); answerAll();
    expect(text('shop-name')).toBe('Al-Shifa Pharmacy');
    expect(text('card-sale')).toContain('PKR 38,450');
    expect(text('card-sale')).toContain('64 bills so far, 1 return');
    expect(text('card-cash')).toContain('PKR 21,900.50');
    expect(text('card-cash')).toContain('1 shift open, Bilal');
    expect(text('card-expiry')).toMatch(/Expiring soon\s*2\s*medicines in the next 90 days/);
    expect(text('card-low')).toMatch(/Low stock\s*2\s*medicines to order/);
    expect(text('receive-stock')).toBe('Receive Stock');
    expect(text('open-pos')).toBe('Open POS');
  });

  it('lists what needs a decision', () => {
    setup(); answerAll();
    expect(text('todo-expired')).toMatch(/1 expired batch is still in stock\s*Old Syrup/);
    expect(text('todo-expiring')).toContain('1 medicine expires within 30 days');
    expect(text('todo-low')).toContain('Augmentin and Ventolin');
    expect(text('todo-receive')).toContain('2 purchase orders are ready to receive');
    expect(text('todo-pay')).toContain('PKR 45,200');
  });

  it('draws seven days with today marked', () => {
    setup(); answerAll();
    const bars = fixture.componentInstance.bars();
    expect(bars.length).toBe(7);
    expect(bars.map((b) => b.today)).toEqual([false, false, false, false, false, false, true]);
    expect([bars[0].height, bars[6].label, bars[6].value]).toEqual([100, 'Today', '38.5k']);
  });

  it('asks for and shows nothing the user may not see', () => {
    setup([]);
    answer('/dashboard/summary', { generatedAt: '', attention: [] });
    fixture.detectChanges();
    expect(fixture.componentInstance.cards()).toEqual([]);
    expect(text('week')).toBe('');
    expect(text('open-pos')).toBe('');
    expect(text('nothing')).toBe('Nothing needs you right now.');
  });

  it('says what could not be loaded and keeps the rest', () => {
    setup();
    http.expectOne((r) => r.url.includes('/pos/dashboard')).flush('', { status: 500, statusText: 'x' });
    answer('/expiry-stock', EXPIRY); answer('/reorder-alerts', LOW); answer('/dashboard/summary', SUMMARY);
    fixture.detectChanges();
    expect(text('problem')).toContain("today's sale");
    expect(text('card-sale')).toBe('');
    expect(text('card-low')).toContain('2');
  });
});

describe('HomeComponent', () => {
  async function render(tenant: unknown): Promise<string> {
    TestBed.configureTestingModule({ imports: [HomeComponent], providers: [{ provide: TenantService, useValue: { tenant: signal(tenant) } }] })
      .overrideComponent(HomeComponent, { remove: { imports: [Dashboard, ShopDashboardComponent] }, add: { imports: [GeneralStub, ShopStub] } });
    const fixture = TestBed.createComponent(HomeComponent);
    fixture.detectChanges();
    return fixture.nativeElement.textContent.trim();
  }
  it('opens the shop page for a pharmacy', async () => expect(await render({ enabledFeatureCodes: ['MODULE_PHARMACY'] })).toBe('shop'));
  it('opens the general dashboard for every other business', async () => expect(await render({ enabledFeatureCodes: ['MODULE_POS'] })).toBe('general'));
  it('waits until the organization is known', async () => expect(await render(null)).toBe(''));
});
