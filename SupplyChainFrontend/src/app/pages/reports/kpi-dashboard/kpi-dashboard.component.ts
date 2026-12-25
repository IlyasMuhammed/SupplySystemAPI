import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { ButtonModule } from 'primeng/button';
import { SkeletonModule } from 'primeng/skeleton';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import { ReportsService, KpiDashboardModel, KpiMetric, OperationsKpiModel } from '../../../services/reports.service';
import { LabelPipe, Labels } from '../../../layout/labels/labels';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { FLOW } from '../../../shared/flow';

/** Everything the page reads a KPI from: the original KPIs and the operations KPIs. */
export interface KpiSources {
  core: KpiDashboardModel | null;
  ops:  OperationsKpiModel | null;
}

export type KpiStatus = 'good' | 'warn' | 'bad' | 'none';

export interface KpiCard {
  id:             string;
  label:          LabelKey;
  subtitle:       LabelKey;
  icon:           string;
  iconClass:      string;
  format:         'days' | 'percent' | 'count' | 'times';
  target:         number;
  higherIsBetter: boolean;
  good:           (v: number) => boolean;
  warn:           (v: number) => boolean;
  /** The value, or null when there was nothing to measure. */
  value:          (s: KpiSources) => number | null;
  /** How many documents the value was worked out from, when the server says. */
  basis?:         (s: KpiSources) => number | null;
}

export interface KpiSection {
  id:     string;
  title:  LabelKey;
  icon:   string;
  color:  string;
  /** Null when the user may not see this area — the section is then left out entirely. */
  available: (s: KpiSources) => boolean;
  cards:  KpiCard[];
}

const metric = (m: KpiMetric | null | undefined) => m?.value ?? null;
const basis  = (m: KpiMetric | null | undefined) => (m ? m.basis : null);

@Component({
  selector: 'app-kpi-dashboard',
  standalone: true,
  imports: [CommonModule, ButtonModule, SkeletonModule, ToastModule, LabelPipe, ...FLOW],
  templateUrl: './kpi-dashboard.component.html',
  styleUrls: ['./kpi-dashboard.component.scss'],
  providers: [MessageService]
})
export class KpiDashboardComponent implements OnInit {
  private readonly labels = inject(Labels);
  sources:      KpiSources = { core: null, ops: null };
  isLoading     = true;
  isRefreshing  = false;
  lastUpdated:  Date | null = null;

  /** The rolling window of the operations KPIs (sales, fulfilment, manufacturing, receivables). */
  windowDays    = 90;
  readonly windows = [30, 90, 180, 365];

  private readonly CACHE_KEY = 'kpi_dashboard_v2';
  private readonly CACHE_TTL = 5 * 60 * 1000;

  readonly sections: KpiSection[] = [
    {
      id: 'sales', title: 'kpiGroup.sales', icon: 'pi pi-chart-line', color: 'var(--sms-violet)',
      available: s => !!s.ops?.sales,
      cards: [
        {
          id: 'quoteWin', label: 'kpi.quoteWin', subtitle: 'kpi.quoteWin.text',
          icon: 'pi pi-thumbs-up', iconClass: 'ic-blue-purple', format: 'percent', target: 40, higherIsBetter: true,
          good: v => v >= 40, warn: v => v >= 25,
          value: s => metric(s.ops?.sales?.quoteWinRate), basis: s => basis(s.ops?.sales?.quoteWinRate)
        },
        {
          id: 'inquiryConversion', label: 'kpi.inquiryConversion', subtitle: 'kpi.inquiryConversion.text',
          icon: 'pi pi-inbox', iconClass: 'ic-purple-pink', format: 'percent', target: 70, higherIsBetter: true,
          good: v => v >= 70, warn: v => v >= 50,
          value: s => metric(s.ops?.sales?.inquiryConversionRate), basis: s => basis(s.ops?.sales?.inquiryConversionRate)
        },
        {
          id: 'cancellation', label: 'kpi.cancellation', subtitle: 'kpi.cancellation.text',
          icon: 'pi pi-ban', iconClass: 'ic-red-pink', format: 'percent', target: 5, higherIsBetter: false,
          good: v => v <= 5, warn: v => v <= 10,
          value: s => metric(s.ops?.sales?.orderCancellationRate), basis: s => basis(s.ops?.sales?.orderCancellationRate)
        },
        {
          id: 'lateOpen', label: 'kpi.lateOpen', subtitle: 'kpi.lateOpen.text',
          icon: 'pi pi-clock', iconClass: 'ic-red-orange', format: 'percent', target: 5, higherIsBetter: false,
          good: v => v <= 5, warn: v => v <= 15,
          value: s => metric(s.ops?.sales?.lateOpenOrderRate), basis: s => basis(s.ops?.sales?.lateOpenOrderRate)
        }
      ]
    },
    {
      id: 'fulfilment', title: 'kpiGroup.fulfilment', icon: 'pi pi-truck', color: 'var(--sms-primary-text)',
      available: s => !!s.ops?.fulfilment,
      cards: [
        {
          id: 'onTimeShip', label: 'kpi.onTimeShip', subtitle: 'kpi.onTimeShip.text',
          icon: 'pi pi-send', iconClass: 'ic-teal-green', format: 'percent', target: 95, higherIsBetter: true,
          good: v => v >= 95, warn: v => v >= 85,
          value: s => metric(s.ops?.fulfilment?.onTimeShipmentRate), basis: s => basis(s.ops?.fulfilment?.onTimeShipmentRate)
        },
        {
          id: 'inFull', label: 'kpi.inFull', subtitle: 'kpi.inFull.text',
          icon: 'pi pi-check-square', iconClass: 'ic-green-teal', format: 'percent', target: 98, higherIsBetter: true,
          good: v => v >= 98, warn: v => v >= 90,
          value: s => metric(s.ops?.fulfilment?.inFullRate), basis: s => basis(s.ops?.fulfilment?.inFullRate)
        },
        {
          id: 'orderToShip', label: 'kpi.orderToShip', subtitle: 'kpi.orderToShip.text',
          icon: 'pi pi-stopwatch', iconClass: 'ic-blue-cyan', format: 'days', target: 3, higherIsBetter: false,
          good: v => v <= 3, warn: v => v <= 7,
          value: s => metric(s.ops?.fulfilment?.orderToShipDays), basis: s => basis(s.ops?.fulfilment?.orderToShipDays)
        }
      ]
    },
    {
      id: 'manufacturing', title: 'kpiGroup.manufacturing', icon: 'pi pi-cog', color: 'var(--sms-warn)',
      available: s => !!s.ops?.manufacturing,
      cards: [
        {
          id: 'prodOnTime', label: 'kpi.prodOnTime', subtitle: 'kpi.prodOnTime.text',
          icon: 'pi pi-calendar', iconClass: 'ic-orange-yellow', format: 'percent', target: 90, higherIsBetter: true,
          good: v => v >= 90, warn: v => v >= 75,
          value: s => metric(s.ops?.manufacturing?.onTimeCompletionRate), basis: s => basis(s.ops?.manufacturing?.onTimeCompletionRate)
        },
        {
          id: 'planAttainment', label: 'kpi.planAttainment', subtitle: 'kpi.planAttainment.text',
          icon: 'pi pi-bullseye', iconClass: 'ic-blue-purple', format: 'percent', target: 95, higherIsBetter: true,
          good: v => v >= 95, warn: v => v >= 85,
          value: s => metric(s.ops?.manufacturing?.planAttainment), basis: s => basis(s.ops?.manufacturing?.planAttainment)
        },
        {
          id: 'yield', label: 'kpi.yield', subtitle: 'kpi.yield.text',
          icon: 'pi pi-verified', iconClass: 'ic-green-dark', format: 'percent', target: 98, higherIsBetter: true,
          good: v => v >= 98, warn: v => v >= 93,
          value: s => metric(s.ops?.manufacturing?.firstPassYield), basis: s => basis(s.ops?.manufacturing?.firstPassYield)
        },
        {
          id: 'prodCycle', label: 'kpi.prodCycle', subtitle: 'kpi.prodCycle.text',
          icon: 'pi pi-hourglass', iconClass: 'ic-pink-red', format: 'days', target: 5, higherIsBetter: false,
          good: v => v <= 5, warn: v => v <= 10,
          value: s => metric(s.ops?.manufacturing?.cycleTimeDays), basis: s => basis(s.ops?.manufacturing?.cycleTimeDays)
        }
      ]
    },
    {
      id: 'receivables', title: 'kpiGroup.receivables', icon: 'pi pi-wallet', color: 'var(--sms-teal)',
      available: s => !!s.ops?.receivables,
      cards: [
        {
          id: 'dso', label: 'kpi.dso', subtitle: 'kpi.dso.text',
          icon: 'pi pi-money-bill', iconClass: 'ic-teal-green', format: 'days', target: 45, higherIsBetter: false,
          good: v => v <= 45, warn: v => v <= 60,
          value: s => metric(s.ops?.receivables?.daysSalesOutstanding), basis: s => basis(s.ops?.receivables?.daysSalesOutstanding)
        },
        {
          id: 'overdueAr', label: 'kpi.overdueAr', subtitle: 'kpi.overdueAr.text',
          icon: 'pi pi-exclamation-triangle', iconClass: 'ic-red-orange', format: 'percent', target: 10, higherIsBetter: false,
          good: v => v <= 10, warn: v => v <= 25,
          value: s => metric(s.ops?.receivables?.overdueRate), basis: s => basis(s.ops?.receivables?.overdueRate)
        }
      ]
    },
    {
      id: 'procurement', title: 'kpiGroup.procurement', icon: 'pi pi-shopping-cart', color: 'var(--sms-violet)',
      available: s => !!s.core,
      cards: [
        {
          id: 'poCycle', label: 'kpi.poCycle', subtitle: 'kpi.poCycle.text',
          icon: 'pi pi-clock', iconClass: 'ic-blue-purple', format: 'days', target: 5, higherIsBetter: false,
          good: v => v <= 5, warn: v => v <= 10, value: s => s.core?.poCycleTimeDays ?? null
        },
        {
          id: 'supplierOtd', label: 'kpi.supplierOtd', subtitle: 'kpi.supplierOtd.text',
          icon: 'pi pi-truck', iconClass: 'ic-teal-green', format: 'percent', target: 90, higherIsBetter: true,
          good: v => v >= 90, warn: v => v >= 75, value: s => s.core?.supplierOnTimeDeliveryRate ?? null
        },
        {
          id: 'poFill', label: 'kpi.poFill', subtitle: 'kpi.poFill.text',
          icon: 'pi pi-check-square', iconClass: 'ic-pink-red', format: 'percent', target: 95, higherIsBetter: true,
          good: v => v >= 95, warn: v => v >= 80, value: s => s.core?.poFillRate ?? null
        },
        {
          id: 'budget', label: 'kpi.budget', subtitle: 'kpi.budget.text',
          icon: 'pi pi-chart-line', iconClass: 'ic-red-orange', format: 'percent', target: 5, higherIsBetter: false,
          good: v => v <= 5, warn: v => v <= 15, value: s => s.core?.budgetVariancePercent ?? null
        }
      ]
    },
    {
      id: 'inventory', title: 'kpiGroup.inventory', icon: 'pi pi-box', color: 'var(--sms-ok)',
      available: s => !!s.core,
      cards: [
        {
          id: 'turnover', label: 'kpi.turnover', subtitle: 'kpi.turnover.text',
          icon: 'pi pi-sync', iconClass: 'ic-blue-cyan', format: 'times', target: 4, higherIsBetter: true,
          good: v => v >= 4, warn: v => v >= 2, value: s => s.core?.stockTurnoverRatio ?? null
        },
        {
          id: 'accuracy', label: 'kpi.accuracy', subtitle: 'kpi.accuracy.text',
          icon: 'pi pi-database', iconClass: 'ic-green-teal', format: 'percent', target: 98, higherIsBetter: true,
          good: v => v >= 98, warn: v => v >= 95, value: s => s.core?.inventoryAccuracy ?? null
        },
        {
          id: 'reorder', label: 'kpi.reorder', subtitle: 'kpi.reorder.text',
          icon: 'pi pi-exclamation-triangle', iconClass: 'ic-orange-yellow', format: 'count', target: 0, higherIsBetter: false,
          good: v => v === 0, warn: v => v <= 5, value: s => s.core ? s.core.reorderTriggerCount : null
        },
        {
          id: 'grnReject', label: 'kpi.grnReject', subtitle: 'kpi.grnReject.text',
          icon: 'pi pi-times-circle', iconClass: 'ic-red-pink', format: 'percent', target: 2, higherIsBetter: false,
          good: v => v <= 2, warn: v => v <= 5, value: s => s.core?.grnRejectionRate ?? null
        }
      ]
    },
    {
      id: 'payables', title: 'kpiGroup.payables', icon: 'pi pi-credit-card', color: 'var(--sms-warn)',
      available: s => !!s.core,
      cards: [
        {
          id: 'invoiceProcessing', label: 'kpi.invoiceProcessing', subtitle: 'kpi.invoiceProcessing.text',
          icon: 'pi pi-file-edit', iconClass: 'ic-purple-pink', format: 'days', target: 3, higherIsBetter: false,
          good: v => v <= 3, warn: v => v <= 7, value: s => s.core?.invoiceProcessingTimeDays ?? null
        },
        {
          id: 'threeWay', label: 'kpi.threeWay', subtitle: 'kpi.threeWay.text',
          icon: 'pi pi-verified', iconClass: 'ic-green-dark', format: 'percent', target: 90, higherIsBetter: true,
          good: v => v >= 90, warn: v => v >= 75, value: s => s.core?.threeWayMatchRate ?? null
        }
      ]
    }
  ];

  /** The sections this user can see, in display order. */
  get visibleSections(): KpiSection[] {
    return this.sections.filter(s => s.available(this.sources));
  }

  get allCards(): KpiCard[] {
    return this.visibleSections.flatMap(s => s.cards);
  }

  /** KPIs with something to measure — the health score is about these, never about empty areas. */
  get measuredCards(): KpiCard[] { return this.allCards.filter(c => c.value(this.sources) !== null); }

  /** What is off target, the worst first. */
  get lookFirst(): KpiCard[] { return [...this.allCards.filter(c => this.status(c) === 'bad'), ...this.allCards.filter(c => this.status(c) === 'warn')]; }
  get goodCount(): number { return this.allCards.filter(c => this.status(c) === 'good').length; }
  get warnCount(): number { return this.allCards.filter(c => this.status(c) === 'warn').length; }
  get badCount():  number { return this.allCards.filter(c => this.status(c) === 'bad').length; }
  get noDataCount(): number { return this.allCards.filter(c => this.status(c) === 'none').length; }
  get healthScore(): number {
    const measured = this.measuredCards.length;
    return measured ? Math.round((this.goodCount / measured) * 100) : 0;
  }

  get hasData(): boolean { return !!(this.sources.core || this.sources.ops); }

  constructor(private reports: ReportsService, private msg: MessageService) {}

  ngOnInit(): void {
    const cached = this.readCache();
    if (cached) {
      this.sources   = cached;
      this.isLoading = false;
      this.isRefreshing = true;
      this.fetchFresh();
    } else {
      this.load();
    }
  }

  load(): void {
    this.isLoading = true;
    this.fetchFresh();
  }

  setWindow(days: number): void {
    if (days === this.windowDays) return;
    this.windowDays   = days;
    this.isRefreshing = true;
    this.fetchFresh();
  }

  private fetchFresh(): void {
    // Two reads: the original KPIs and the operations KPIs. Either may fail on its own; the page shows what came back.
    forkJoin({
      core: this.reports.getKpis().pipe(catchError(() => of(null))),
      ops:  this.reports.getOperationsKpis(this.windowDays).pipe(catchError(() => of(null)))
    }).subscribe(r => {
      this.isLoading    = false;
      this.isRefreshing = false;

      const core = r.core?.success ? r.core.result : null;
      const ops  = r.ops?.success  ? r.ops.result  : null;

      if (!core && !ops) {
        if (!this.hasData) this.msg.add({ severity: 'error', summary: this.labels.get('rep.error'), detail: this.labels.get('rep.loadFailed') });
        return;
      }

      this.sources     = { core, ops };
      this.lastUpdated = new Date();
      this.writeCache(this.sources);
    });
  }

  private readCache(): KpiSources | null {
    try {
      const raw = sessionStorage.getItem(this.CACHE_KEY);
      if (!raw) return null;
      const { data, ts, window } = JSON.parse(raw);
      return Date.now() - ts < this.CACHE_TTL && window === this.windowDays ? (data as KpiSources) : null;
    } catch { return null; }
  }

  private writeCache(data: KpiSources): void {
    try {
      sessionStorage.setItem(this.CACHE_KEY, JSON.stringify({ data, ts: Date.now(), window: this.windowDays }));
    } catch { /* ignore quota errors */ }
  }

  // ── Per-card ──────────────────────────────────────────────────────────────

  getValue(card: KpiCard): number | null {
    return card.value(this.sources);
  }

  getBasis(card: KpiCard): number | null {
    return card.basis ? card.basis(this.sources) : null;
  }

  status(card: KpiCard): KpiStatus {
    const v = this.getValue(card);
    if (v === null) return 'none';
    if (card.good(v)) return 'good';
    if (card.warn(v)) return 'warn';
    return 'bad';
  }

  formatValue(card: KpiCard): string {
    const v = this.getValue(card);
    if (v === null) return '—';
    switch (card.format) {
      case 'percent': return +v.toFixed(1) + '%';
      case 'times':   return this.labels.get('kpi.times', { n: +v.toFixed(1) });
      case 'count':   return v.toString();
      default:        return this.labels.get(+v.toFixed(1) === 1 ? 'rep.oneDay' : 'rep.nDays', { n: +v.toFixed(1) });
    }
  }

  formatTarget(card: KpiCard): string {
    const orSo = (n: string) => this.labels.get(card.higherIsBetter ? 'kpi.orMore' : 'kpi.orLess', { n });
    switch (card.format) {
      case 'percent': return orSo(card.target + '%');
      case 'times':   return orSo(this.labels.get('kpi.times', { n: card.target }));
      case 'count':   return card.target === 0 ? this.labels.get('kpi.zero') : card.target.toString();
      default:        return orSo(this.labels.get('rep.nDays', { n: card.target }));
    }
  }

  statusClass(card: KpiCard): string { return 'status-' + this.status(card); }

  statusLabel(card: KpiCard): string {
    return this.labels.get(({ good: 'kpi.good', warn: 'kpi.warn', bad: 'kpi.bad', none: 'kpi.noData' } as const)[this.status(card)]);
  }

  basisText(card: KpiCard): string {
    const n = this.getBasis(card);
    if (n === null) return '';
    return this.labels.get(n === 0 ? 'kpi.nothing' : n === 1 ? 'kpi.fromOne' : 'kpi.from', { n: n.toLocaleString() });
  }

  progressPct(card: KpiCard): number {
    const v = this.getValue(card);
    if (v === null) return 0;
    if (card.format === 'count') {
      if (v === 0) return 100;
      return Math.max(0, Math.round((1 - v / 10) * 100));
    }
    if (card.higherIsBetter) {
      return card.target > 0 ? Math.min(100, Math.round((v / card.target) * 100)) : 100;
    }
    if (v <= card.target) return 100;
    return Math.max(0, Math.round((card.target / v) * 100));
  }

  sectionHealth(section: KpiSection): { good: number; measured: number } {
    const measured = section.cards.filter(c => this.status(c) !== 'none');
    return { good: measured.filter(c => this.status(c) === 'good').length, measured: measured.length };
  }
}
