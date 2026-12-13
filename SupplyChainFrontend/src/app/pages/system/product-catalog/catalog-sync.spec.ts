import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, discardPeriodicTasks, fakeAsync, tick } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { environment } from '../../../../environments/environment';
import { CatalogSyncRun } from '../../../services/product-catalog.service';
import { CatalogSyncDialogComponent, SYNC_POLL_MS } from './catalog-sync-dialog.component';

const base = `${environment.apiUrl}/system/product-catalog/sync`;
const orgs = `${environment.apiUrl}/system/organizations`;
const ok = (result: unknown) => ({ success: true, message: '', result });

const run = (over: Partial<CatalogSyncRun> = {}): CatalogSyncRun => ({
  id: 5, organizationId: 'o1', catalogCategoryId: 1, categoryName: 'Tablets', status: 'Queued', total: 10, processed: 0, created: 0,
  updated: 0, unchanged: 0, skipped: 0, messages: [], requestedBy: 'root@x', createdAt: '2026-12-13T10:00:00', startedAt: null,
  finishedAt: null, ...over
});

const preview = {
  total: 10, new: 6, update: 2, unchanged: 1, keptOwnEdits: 1, skipped: 1, priceChanges: 0, pricesWillBeCopied: false,
  samples: [{ code: 'T-1', name: 'Panadol', action: 'Skip', note: 'The organization already has a product with this name.' }]
};

describe('catalog sync to an organization', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideNoopAnimations(), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  const create = () => {
    const f = TestBed.createComponent(CatalogSyncDialogComponent);
    f.componentRef.setInput('categories', [{ id: 1, categoryName: 'Tablets', industryCode: 'PHARMACY', productCount: 22000 }]);
    f.componentRef.setInput('initialCategoryId', 1);
    f.detectChanges();
    const list = http.expectOne(r => r.url === orgs);
    expect(list.request.params.get('isActive')).toBe('true');
    list.flush(ok({ data: [{ id: 'o1', orgName: 'Acme', orgCode: 'AC' }], totalRecords: 1, page: 1, pageSize: 100, totalPages: 1 }));
    http.expectOne(r => r.url === `${base}/manufacturers`).flush(ok(['GSK']));
    return f;
  };

  const choose = (c: CatalogSyncDialogComponent, inventory = true, runs: CatalogSyncRun[] = []) => {
    c.onOrganization('o1');
    http.expectOne(`${orgs}/o1/features`).flush(ok([{ featureCode: 'MODULE_INVENTORY', isEnabled: inventory }]));
    const history = http.expectOne(r => r.url === `${base}/runs`);
    expect(history.request.params.get('organizationId')).toBe('o1');
    history.flush(ok(runs));
  };

  const previewIt = (c: CatalogSyncDialogComponent) => {
    c.runPreview();
    const req = http.expectOne(`${base}/preview`);
    req.flush(ok(preview));
    return req.request.body;
  };

  const readRun = (result: CatalogSyncRun) => http.expectOne(`${base}/runs/${result.id}`).flush(ok(result));

  it('previews the chosen filters, shows the counts and says what is never changed', () => {
    const f = create();
    const c = f.componentInstance;
    choose(c);
    c.manufacturer = 'GSK';
    c.search = ' pana ';
    expect(previewIt(c)).toEqual({ organizationId: 'o1', catalogCategoryId: 1, manufacturer: 'GSK', search: 'pana' });
    f.detectChanges();
    const text = (id: string) => document.querySelector(`[data-testid="${id}"]`)!.textContent!;
    expect(text('sy-new')).toContain('6 new');
    expect(text('sy-skipped')).toContain('1 skipped');
    expect(text('sy-prices')).toContain('not copied');
    expect(text('sy-sample')).toContain('already has a product');
    expect(text('sync-safety')).toContain('never changes');
    expect(c.canStart).toBeTrue();

    c.invalidate();
    expect(c.canStart).toBeFalse();
  });

  it('blocks an organization without the Inventory module', () => {
    const c = create().componentInstance;
    choose(c, false);
    expect(c.noInventory).toBeTrue();
    expect(c.canPreview).toBeFalse();
  });

  it('starts, then polls until the run is completed', fakeAsync(() => {
    const c = create().componentInstance;
    choose(c);
    previewIt(c);
    c.start();
    http.expectOne(r => r.method === 'POST' && r.url === base).flush(ok(run()));
    expect(c.running).toBeTrue();

    tick(SYNC_POLL_MS);
    readRun(run({ status: 'Running', processed: 5 }));
    expect(c.percent(c.run!)).toBe(50);

    tick(SYNC_POLL_MS);
    readRun(run({ status: 'Completed', processed: 10, created: 6 }));
    expect(c.running).toBeFalse();
    expect(c.runs[0].created).toBe(6);

    tick(SYNC_POLL_MS * 3);
    http.expectNone(`${base}/runs/5`);
    discardPeriodicTasks();
  }));

  it('picks up a run already going, and stops polling when destroyed', fakeAsync(() => {
    const f = create();
    choose(f.componentInstance, true, [run({ status: 'Running' })]);
    tick(SYNC_POLL_MS);
    readRun(run({ status: 'Running' }));
    f.destroy();
    tick(SYNC_POLL_MS * 3);
    http.expectNone(`${base}/runs/5`);
    discardPeriodicTasks();
  }));

  it('shows the message when a run is already going (409) and follows that run', fakeAsync(() => {
    const f = create();
    const c = f.componentInstance;
    choose(c);
    previewIt(c);
    c.start();
    http.expectOne(r => r.method === 'POST' && r.url === base).flush(
      { success: false, message: 'A sync is already running for this organization. Wait for it to finish.' },
      { status: 409, statusText: 'Conflict' });
    expect(c.error).toContain('already running');
    http.expectOne(r => r.url === `${base}/runs`).flush(ok([run({ id: 8, status: 'Running' })]));
    expect(c.run?.id).toBe(8);
    expect(c.error).toContain('already running');
    f.destroy();
    discardPeriodicTasks();
  }));
});
