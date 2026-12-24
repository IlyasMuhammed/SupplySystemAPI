import { Component, HostListener, Input, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { RouterModule } from '@angular/router';
import { Observable, catchError, forkJoin, map, of } from 'rxjs';
import { AuthService } from '../service/auth.service';
import { TenantService } from '../service/tenant.service';
import { CurrencyAmount, DashboardSummary, DashboardSummaryService, countOf } from '../../services/dashboard-summary.service';
import { InventoryService, ReorderAlertModel } from '../../services/inventory.service';
import { PosDashboard, PosDashboardService } from '../../services/pos-dashboard.service';
import type { ExpiryStockReport, ExpiryStockRow } from '../inventory/expiry-stock/expiry-stock.component';
import { LabelPipe, Labels } from '../../layout/labels/labels';
import { IndustryLayout } from '../../layout/industry/industry-layouts';
import { SetupIncompleteBannerComponent } from '../onboarding/setup-banner/setup-incomplete-banner.component';
import { OnboardingChecklistWidgetComponent } from '../onboarding/checklist/onboarding-checklist-widget.component';
import { environment } from '../../../environments/environment';

interface Card { id: string; name: string; value: string; sub: string; tone?: 'warn' | 'danger'; route: string; }
interface Todo { id: string; name: string; sub?: string; action: string; route: string; danger?: boolean; query?: Record<string, string | number>; }
interface Bar { label: string; value: string; height: number; today: boolean; title: string; }

const P = '/portal/pages';
/** What to do first about expiry: this close, a batch needs a decision now. */
const SOON_DAYS = 30;

/** The home page of a shop: today's sale, the drawer, what is running out or expiring, and what needs a decision. */
@Component({
    selector: 'app-shop-dashboard',
    standalone: true,
    imports: [CommonModule, RouterModule, LabelPipe, SetupIncompleteBannerComponent, OnboardingChecklistWidgetComponent],
    template: `
<div class="shop">
    <app-setup-incomplete-banner></app-setup-incomplete-banner>
    <app-onboarding-checklist-widget></app-onboarding-checklist-widget>

    <header>
        <div class="who">
            <h1 data-testid="shop-name">{{ tenants.tenant()?.orgName }}</h1>
            <p>{{ now | date:'EEEE, d MMMM yyyy' }}</p>
        </div>
        <a *ngIf="canReceive" class="btn" [routerLink]="receiveRoute" data-testid="receive-stock"><i class="pi pi-download" aria-hidden="true"></i>{{ 'menu.newGoodsReceipt' | label }}</a>
        <a *ngIf="canSell" class="btn primary" href="/pos" target="_blank" rel="noopener" data-testid="open-pos"><i class="pi pi-shopping-cart" aria-hidden="true"></i>Open POS</a>
    </header>

    <p *ngIf="failed().length" class="problem" role="alert" data-testid="problem">
        Could not load: {{ failed().join(', ') }}. <button type="button" (click)="load()">Try again</button>
    </p>

    <p *ngIf="loading()" class="wait" role="status">Loading…</p>

    <div class="cards" *ngIf="cards().length">
        <a *ngFor="let c of cards()" class="tile" [routerLink]="c.route" [attr.data-testid]="'card-' + c.id">
            <span class="name">{{ c.name }}</span>
            <strong [class.warn]="c.tone === 'warn'" [class.danger]="c.tone === 'danger'">{{ c.value }}</strong>
            <span class="sub">{{ c.sub }}</span>
        </a>
    </div>

    <div class="row" *ngIf="!loading()">
        <section class="panel todo">
            <h2>Needs action</h2>
            <ul *ngIf="todo().length; else nothing">
                <li *ngFor="let t of todo()" [attr.data-testid]="'todo-' + t.id">
                    <span class="what"><strong [class.danger]="t.danger">{{ t.name }}</strong><span *ngIf="t.sub">{{ t.sub }}</span></span>
                    <a class="btn small" [routerLink]="t.route" [queryParams]="t.query" [attr.aria-label]="t.action + ': ' + t.name">{{ t.action }}</a>
                </li>
            </ul>
            <ng-template #nothing><p class="none" data-testid="nothing">{{ failed().length ? 'Nothing found in what could be loaded.' : 'Nothing needs you right now.' }}</p></ng-template>
        </section>

        <section class="panel chart" *ngIf="bars().length" data-testid="week">
            <h2>Sale, last 7 days</h2>
            <p class="unit">{{ currency() ? currency() + ', after returns' : 'After returns' }}</p>
            <ol>
                <li *ngFor="let b of bars()" [title]="b.title">
                    <span class="v">{{ b.value }}</span>
                    <span class="bar" [class.today]="b.today" [style.height.%]="b.height"></span>
                    <span class="d">{{ b.label }}</span>
                </li>
            </ol>
        </section>
    </div>
</div>
    `,
    styles: [`
        .shop { padding: 1.5rem; color: var(--sms-text); }
        header { display: flex; flex-wrap: wrap; align-items: center; gap: 0.75rem; margin-bottom: 1.25rem; }
        .who { flex: 1; min-width: 14rem; }
        h1 { margin: 0; font-size: 1.4rem; font-weight: 600; line-height: 1.3; color: var(--sms-text); }
        .who p { margin: 0.15rem 0 0; color: var(--sms-text-muted); }
        h2 { margin: 0; font-size: 1.1rem; font-weight: 600; color: var(--sms-text); }
        .btn {
            display: inline-flex; align-items: center; justify-content: center; gap: 0.5rem; min-height: 2.75rem; padding: 0 1.1rem; border: 1px solid var(--sms-border);
            border-radius: 8px; background: var(--sms-surface); color: var(--sms-primary-text); font-weight: 600; text-decoration: none; white-space: nowrap;
        }
        .btn:hover { background: var(--sms-row-hover); }
        .btn.primary { background: var(--sms-primary); border-color: var(--sms-primary); color: var(--sms-on-primary); }
        .btn.primary:hover { background: var(--sms-primary-hover); }
        .btn.small { min-width: 5.5rem; min-height: 2.5rem; padding: 0 0.9rem; }
        .btn:focus-visible, .tile:focus-visible, .problem button:focus-visible { outline: 2px solid var(--sms-primary); outline-offset: 2px; }
        .problem { padding: 0.75rem 1rem; border-radius: 8px; background: var(--sms-danger-soft); color: var(--sms-danger); }
        .problem button { border: 0; background: none; color: inherit; font: inherit; font-weight: 600; text-decoration: underline; cursor: pointer; }
        .wait { color: var(--sms-text-muted); }
        .cards { display: grid; grid-template-columns: repeat(auto-fit, minmax(13rem, 1fr)); gap: 1rem; margin-bottom: 1rem; }
        .tile { display: flex; flex-direction: column; gap: 0.3rem; padding: 1.1rem 1.25rem; border: 1px solid var(--sms-border); border-radius: var(--sms-radius); background: var(--sms-surface); color: var(--sms-text); text-decoration: none; }
        .tile:hover { border-color: var(--sms-primary); }
        .tile .name { font-weight: 600; }
        .tile strong { font-size: 1.75rem; font-weight: 700; line-height: 1.2; font-variant-numeric: tabular-nums; overflow-wrap: anywhere; }
        .tile .sub, .what span { color: var(--sms-text-muted); }
        .warn { color: var(--sms-warn); }
        .danger { color: var(--sms-danger); }
        .row { display: flex; flex-wrap: wrap; gap: 1rem; align-items: stretch; }
        .panel { padding: 1.25rem; border: 1px solid var(--sms-border); border-radius: var(--sms-radius); background: var(--sms-surface); min-width: min(100%, 20rem); }
        .todo { flex: 3 1 26rem; }
        .chart { flex: 2 1 22rem; display: flex; flex-direction: column; }
        ul, ol { list-style: none; margin: 0; padding: 0; }
        ul li { display: flex; align-items: center; gap: 1rem; padding: 0.8rem 0; border-bottom: 1px solid var(--sms-border-soft); }
        ul li:last-child { border-bottom: 0; padding-bottom: 0; }
        .what { flex: 1; min-width: 0; line-height: 1.4; }
        .what strong { font-weight: 600; }
        .what span { display: block; font-size: 0.9rem; }
        .none { margin: 1rem 0 0; color: var(--sms-text-muted); }
        .unit { margin: 0.25rem 0 1rem; color: var(--sms-text-muted); }
        ol { flex: 1; display: grid; grid-template-columns: repeat(7, minmax(0, 1fr)); gap: 0.6rem; min-height: 15rem; }
        ol li { display: grid; grid-template-rows: auto minmax(0, 1fr) auto; justify-items: center; align-items: end; gap: 0.35rem; font-size: 0.88rem; }
        .v { font-weight: 600; font-variant-numeric: tabular-nums; }
        .bar { width: 100%; min-height: 2px; border-radius: 5px 5px 0 0; background: var(--sms-primary-soft-border); }
        .bar.today { background: var(--sms-primary); }
        .d { color: var(--sms-text-muted); }
    `]
})
export class ShopDashboardComponent implements OnInit {
    @Input({ required: true }) layout!: IndustryLayout;

    readonly tenants = inject(TenantService);
    private readonly labels = inject(Labels);
    private readonly auth = inject(AuthService);
    private readonly summaries = inject(DashboardSummaryService);
    private readonly pos = inject(PosDashboardService);
    private readonly inventory = inject(InventoryService);
    private readonly http = inject(HttpClient);

    readonly receiveRoute = `${P}/warehouse/grn/create`;
    readonly loading = signal(true);
    readonly failed = signal<string[]>([]);
    readonly cards = signal<Card[]>([]);
    readonly todo = signal<Todo[]>([]);
    readonly bars = signal<Bar[]>([]);
    readonly currency = signal('');
    now = new Date();

    private loadedAt = 0;

    get canReceive(): boolean { return this.auth.hasPermission('GOODS_RECEIVE') && this.tenants.hasFeature('MODULE_WAREHOUSE'); }
    get canSell(): boolean { return this.auth.hasPermission('POS_ORDER_CREATE') && this.tenants.hasFeature('MODULE_POS'); }

    ngOnInit(): void { this.load(); }

    /** The till runs in its own tab: coming back here shows the sales made meanwhile. */
    @HostListener('document:visibilitychange')
    onReturn(): void {
        if (document.visibilityState === 'visible' && Date.now() - this.loadedAt > 30_000) this.load();
    }

    load(): void {
        this.loadedAt = Date.now();
        this.now = new Date();
        const failed: string[] = [];
        /** Null when the user may not see it (not asked for) or when it failed (named in `failed`). */
        const read = <T>(allowed: boolean, name: string, call: () => Observable<{ result?: T | null }>): Observable<T | null> =>
            allowed ? call().pipe(map((r) => r?.result ?? null), catchError(() => { failed.push(name); return of(null); })) : of(null);

        const stock = this.auth.hasPermission('INVENTORY_VIEW');
        const days = this.layout.expiryDays;
        forkJoin({
            pos: read<PosDashboard>(this.tenants.hasFeature('MODULE_POS') && this.auth.hasAnyPermission('POS_ORDER_VIEW', 'POS_SHIFT_VIEW'), "today's sale", () => this.pos.get()),
            expiry: read<ExpiryStockReport>(stock && !!days, 'expiry', () => this.http.get<{ result: ExpiryStockReport }>(`${environment.apiUrl}/pharmacy/expiry-stock`, { params: { days: days! } })),
            low: read<ReorderAlertModel[]>(stock, 'low stock', () => this.inventory.getReorderAlerts()),
            summary: read<DashboardSummary>(true, 'the needs-action list', () => this.summaries.getSummary())
        }).subscribe((r) => {
            this.loading.set(false);
            this.failed.set(failed);
            this.currency.set(r.pos?.currencyCode ?? '');
            this.cards.set(this.cardsOf(r.pos, r.expiry, r.low));
            this.todo.set(this.todoOf(r.expiry, r.low, r.summary));
            this.bars.set(this.barsOf(r.pos));
        });
    }

    private cardsOf(pos: PosDashboard | null, expiry: ExpiryStockReport | null, low: ReorderAlertModel[] | null): Card[] {
        const cards: Card[] = [];
        if (pos?.today) {
            const { billCount, returnCount, netTotal } = pos.today;
            cards.push({
                id: 'sale', name: "Today's sale", value: this.money(netTotal, pos.currencyCode), route: `${P}/pos/orders`,
                sub: `${this.count(billCount, 'bill')} so far${returnCount ? `, ${this.count(returnCount, 'return')}` : ''}`
            });
        }
        if (pos?.openShifts) {
            const s = pos.openShifts;
            const who = [...new Set(s.map((x) => x.openedByName).filter(Boolean))].join(', ');
            cards.push({
                id: 'cash', name: 'Cash in shift', value: this.money(s.reduce((sum, x) => sum + x.expectedCash, 0), pos.currencyCode), route: `${P}/pos/shifts`,
                sub: s.length ? `${this.count(s.length, 'shift')} open${who ? `, ${who}` : ''}` : 'No shift is open'
            });
        }
        if (expiry) {
            const n = this.items(expiry.rows.filter((r) => r.daysLeft >= 0)).length;
            cards.push({ id: 'expiry', name: 'Expiring soon', value: this.n(n), sub: `${this.word(n)} in the next ${expiry.days} days`, tone: n ? 'warn' : undefined, route: `${P}/inventory/expiry-stock` });
        }
        if (low) {
            const n = new Set(low.map((a) => a.productUuid)).size;
            cards.push({ id: 'low', name: 'Low stock', value: this.n(n), sub: `${this.word(n)} to order`, tone: n ? 'danger' : undefined, route: `${P}/inventory/reorder-alerts` });
        }
        return cards;
    }

    private todoOf(expiry: ExpiryStockReport | null, low: ReorderAlertModel[] | null, s: DashboardSummary | null): Todo[] {
        const list: Todo[] = [];
        const add = (count: number, id: string, one: string, many: string, action: string, route: string, extra: Partial<Todo> = {}) => {
            if (count > 0) list.push({ id, name: `${this.n(count)} ${count === 1 ? one : many}`, action, route: `${P}/${route}`, ...extra });
        };
        const item = this.labels.get('word.item');
        const items = this.labels.get('word.items');

        if (expiry) {
            const expired = expiry.rows.filter((r) => r.daysLeft < 0);
            add(expired.length, 'expired', 'expired batch is still in stock', 'expired batches are still in stock', 'View', 'inventory/expiry-stock', { sub: this.names(this.items(expired)), danger: true });
            const soon = this.items(expiry.rows.filter((r) => r.daysLeft >= 0 && r.daysLeft <= SOON_DAYS));
            add(soon.length, 'expiring', `${item} expires within ${SOON_DAYS} days`, `${items} expire within ${SOON_DAYS} days`, 'View', 'inventory/expiry-stock', { sub: this.names(soon) });
        }
        if (low) {
            const names = [...new Map(low.map((a) => [a.productUuid, a.productName])).values()];
            add(names.length, 'low', `${item} is below its reorder level`, `${items} are below their reorder level`, 'View', 'inventory/reorder-alerts', { sub: this.names(names) });
        }
        if (!s) return list;
        add(this.auth.hasPermission('STOCK_MANAGE') ? (s.inventory?.productsToReview ?? 0) : 0, 'review', this.labels.get('dashboard.toReviewOne'), this.labels.get('dashboard.toReview'), 'View', 'inventory/products', { query: { review: 1 } });

        const waiting = new Map(s.attention.map((a) => [a.key, a.count]));
        const of = (...keys: string[]) => keys.reduce((sum, k) => sum + (waiting.get(k) ?? 0), 0);
        add(this.canReceive ? countOf(s.procurement?.purchaseOrders, 'SENT', 'PARTIALLY_RECEIVED') : 0, 'receive', 'purchase order is ready to receive', 'purchase orders are ready to receive', 'Receive', 'warehouse/grn/create');
        add(of('PO_PENDING_APPROVAL'), 'approve-po', 'purchase order is waiting for approval', 'purchase orders are waiting for approval', 'View', 'demand/purchase-orders');
        add(of('GRN_PENDING_QC', 'GRN_PENDING_FINANCE', 'GRN_PENDING_APPROVAL'), 'approve-grn', 'stock receipt is waiting for approval', 'stock receipts are waiting for approval', 'View', 'warehouse/grn');
        add(of('AP_OVERDUE'), 'pay', 'supplier invoice is overdue', 'supplier invoices are overdue', 'View', 'finance/invoices', { sub: this.amounts(s.payables?.overdue), danger: true });
        add(of('AP_VARIANCE'), 'variance', 'supplier invoice does not match what was received', 'supplier invoices do not match what was received', 'View', 'finance/invoices');
        add(of('AR_OVERDUE'), 'owed', 'customer invoice is overdue', 'customer invoices are overdue', 'View', 'finance/sales-invoices', { sub: this.amounts(s.receivables?.overdue) });
        add(of('PR_SUBMITTED'), 'requisition', 'requisition is waiting for approval', 'requisitions are waiting for approval', 'View', 'demand/requisitions');
        add(of('INQUIRY_NEW'), 'inquiry', 'customer inquiry to answer', 'customer inquiries to answer', 'View', 'sales/inquiries');
        add(of('SO_LATE'), 'late-order', 'sale order is past its delivery date', 'sale orders are past their delivery date', 'View', 'sales/orders', { danger: true });
        add(of('SO_DRAFT'), 'draft-order', 'draft sale order to confirm', 'draft sale orders to confirm', 'View', 'sales/orders');
        // Queues of modules a shop rarely uses still count: one line, to the list that shows them all.
        const known = ['PO_PENDING_APPROVAL', 'GRN_PENDING_QC', 'GRN_PENDING_FINANCE', 'GRN_PENDING_APPROVAL', 'AP_OVERDUE', 'AP_VARIANCE', 'AR_OVERDUE', 'PR_SUBMITTED', 'INQUIRY_NEW', 'SO_LATE', 'SO_DRAFT'];
        const rest = s.attention.filter((a) => !known.includes(a.key)).reduce((sum, a) => sum + a.count, 0);
        add(this.auth.hasPermission('REPORT_VIEW') ? rest : 0, 'other', 'other document is waiting', 'other documents are waiting', 'View', 'reports/pending-approvals');
        return list;
    }

    private barsOf(pos: PosDashboard | null): Bar[] {
        const days = pos?.lastDays ?? [];
        const top = Math.max(...days.map((d) => d.netTotal), 1);
        return days.map((d, i) => {
            const today = i === days.length - 1;
            const date = new Date(`${d.date.slice(0, 10)}T00:00:00`);
            return {
                today, label: today ? 'Today' : date.toLocaleDateString('en-GB', { weekday: 'short' }), value: this.short(d.netTotal), height: Math.max(0, d.netTotal / top) * 100,
                title: `${date.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })}: ${this.money(d.netTotal, pos?.currencyCode)}, ${this.count(d.billCount, 'bill')}`
            };
        });
    }

    /** One entry per item, soonest first. */
    private items(rows: ExpiryStockRow[]): string[] {
        return [...new Set([...rows].sort((a, b) => a.daysLeft - b.daysLeft).map((r) => r.productName))];
    }

    private names(all: string[]): string {
        if (all.length <= 2) return all.join(' and ');
        return `${all.slice(0, 2).join(', ')} and ${this.n(all.length - 2)} more`;
    }

    private amounts(list: CurrencyAmount[] | undefined): string { return (list ?? []).map((a) => this.money(a.amount, a.currency)).join(' + '); }
    private word(n: number): string { return this.labels.get(n === 1 ? 'word.item' : 'word.items'); }
    private count(n: number, one: string): string { return `${this.n(n)} ${one}${n === 1 ? '' : 's'}`; }
    private n(value: number): string { return value.toLocaleString('en-US'); }
    private money(value: number, currency?: string | null): string {
        const cents = !Number.isInteger(value);
        return `${currency ? currency + ' ' : ''}${value.toLocaleString('en-US', { minimumFractionDigits: cents ? 2 : 0, maximumFractionDigits: 2 })}`;
    }
    private short(value: number): string {
        const abs = Math.abs(value);
        if (abs >= 1_000_000) return `${(value / 1_000_000).toFixed(1)}m`;
        return abs >= 1000 ? `${(value / 1000).toFixed(abs >= 100_000 ? 0 : 1)}k` : `${Math.round(value)}`;
    }
}
