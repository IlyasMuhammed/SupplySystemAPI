import {
  AgingReceivablesCustomer, AgingReceivablesReport, MarginAnalysisReport, ProfitabilityReport, SalesVsPurchaseReport
} from '../../../services/sales-reports.service';
import type { LabelKey } from '../../../layout/labels/labels.en';
import type { LabelValues } from '../../../layout/labels/labels';

// The charts of the aging and margin reports, worked out from the report as it came back.
//
// Every figure in these reports is kept per currency, because there is no exchange rate to add one currency to
// another with — so a chart is never drawn across currencies: each currency has its own, and its title says which.

/** The words of a chart, in the reader's language. */
export type Say = (key: LabelKey, values?: LabelValues) => string;

export interface ChartSpec {
  id: string;
  title: string;
  /** What the chart is of, when the title does not say enough: which rows it covers. */
  subtitle?: string;
  currency: string;
  type: 'bar' | 'line';
  data: any;
  options: any;
}

/** Bars that are more than this many rows are unreadable, so a chart shows the first of them. */
export const CHART_TOP_N = 10;

export const AGING_LABELS = ['0-30', '31-60', '61-90', '90+'];
// Series colours: the aging scale and the margin/loss pair are pinned by sales-report-charts.spec.ts, so they stay.
const AGING_COLORS = ['#2e9d62', '#c27a00', '#d9631e', '#c62f25'];

const REVENUE_COLOR = '#0064d9';
const COST_COLOR    = '#8797a8';
const MARGIN_COLOR  = '#2e9d62';
const LOSS_COLOR    = '#c62f25';

/** An SMS Flow token's current value (Chart.js cannot read CSS vars). Read when a chart is built, so a chart drawn
 *  before a light/dark switch keeps its old axis colours until it is built again. */
function token(name: string, fallback: string): string {
  try {
    return getComputedStyle(document.documentElement).getPropertyValue(name).trim() || fallback;
  } catch {
    return fallback;
  }
}
const textColor = () => token('--sms-text-muted', '#5a6b7d');
const gridColor = () => token('--sms-border', '#dce2e9');

const money = (v: number) => Number(v ?? 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const percent = (v: number) => `${Number(v ?? 0).toFixed(1)}%`;
const compact = (v: number | string) => Number(v).toLocaleString(undefined, { notation: 'compact', maximumFractionDigits: 1 });

const tooltip = () => ({
  backgroundColor: token('--sms-navy', '#13233a'), titleColor: '#ffffff', bodyColor: token('--sms-navy-text', '#c3cfdc'),
  padding: 12, cornerRadius: 10, boxPadding: 4
});

/** A tooltip line: money for a money series, a percentage for the series drawn against the percentage axis. */
function label(currency: string) {
  return (ctx: any) => {
    const isPercent = ctx.dataset.yAxisID === 'percent';
    const value = ctx.parsed.y ?? ctx.parsed.x;
    return ` ${ctx.dataset.label}: ${isPercent ? percent(value) : `${money(value)} ${currency}`}`;
  };
}

/** Vertical bars, with the percentage axis on the right when a series asks for it. */
function verticalOptions(currency: string, withPercent: boolean, legend = true): any {
  const text = textColor();
  return {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: legend, position: 'bottom', labels: { color: text, usePointStyle: true } },
      tooltip: { ...tooltip(), callbacks: { label: label(currency) } }
    },
    scales: {
      x: { ticks: { color: text }, grid: { display: false } },
      y: { beginAtZero: true, ticks: { color: text, callback: compact }, grid: { color: gridColor() } },
      ...(withPercent ? {
        percent: {
          position: 'right', ticks: { color: text, callback: (v: number | string) => `${v}%` },
          grid: { drawOnChartArea: false }
        }
      } : {})
    }
  };
}

/** Horizontal bars, one per row, which is what a ranking or a customer's name wants: room to be read. */
function horizontalOptions(currency: string, stacked: boolean, legend: boolean, extra?: (ctx: any) => string): any {
  const text = textColor();
  return {
    indexAxis: 'y',
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: legend, position: 'bottom', labels: { color: text, usePointStyle: true } },
      tooltip: { ...tooltip(), callbacks: { label: label(currency), ...(extra ? { afterLabel: extra } : {}) } }
    },
    scales: {
      x: { stacked, beginAtZero: true, ticks: { color: text, callback: compact }, grid: { color: gridColor() } },
      y: { stacked, ticks: { color: text }, grid: { display: false } }
    }
  };
}

const currenciesOf = (rows: { currencyCode: string }[]) => [...new Set(rows.map(r => r.currencyCode))];

// ── R3 Aging receivables ─────────────────────────────────────────────────────

const bucketsOf = (row: { days0To30: number; days31To60: number; days61To90: number; over90: number }) =>
  [row.days0To30, row.days31To60, row.days61To90, row.over90];

/**
 * For each currency, what is owed by age, and which customers owe it. The customers chart is left out when one
 * customer owes it all: a single stacked bar says nothing the first chart does not.
 */
export function agingCharts(report: AgingReceivablesReport, say: Say): ChartSpec[] {
  const specs: ChartSpec[] = [];

  for (const total of report.totals ?? []) {
    const currency = total.currencyCode;

    specs.push({
      id: `aging-buckets-${currency}`,
      title: say('chart.late', { currency }),
      subtitle: say('chart.lateText'),
      currency,
      type: 'bar',
      data: {
        labels: AGING_LABELS,
        datasets: [{ label: say('col.left'), data: bucketsOf(total), backgroundColor: AGING_COLORS, borderRadius: 4 }]
      },
      options: verticalOptions(currency, false, false)
    });

    const owing: AgingReceivablesCustomer[] = (report.customers ?? [])
      .filter(c => c.currencyCode === currency)
      .sort((a, b) => b.total - a.total)
      .slice(0, CHART_TOP_N);

    if (owing.length > 1) {
      specs.push({
        id: `aging-customers-${currency}`,
        title: say('chart.who', { currency }),
        subtitle: owing.length === CHART_TOP_N ? say('chart.whoText', { n: CHART_TOP_N }) : undefined,
        currency,
        type: 'bar',
        data: {
          labels: owing.map(c => c.customerName || say('chart.noCustomer')),
          datasets: AGING_LABELS.map((bucket, i) => ({
            label: say('chart.days', { n: bucket }),
            data: owing.map(c => bucketsOf(c)[i]),
            backgroundColor: AGING_COLORS[i],
            stack: 'age'
          }))
        },
        options: horizontalOptions(currency, true, true)
      });
    }
  }

  return specs;
}

// ── R7 Margin analysis ───────────────────────────────────────────────────────

const GROUP_TEXT: Record<string, LabelKey> = { PRODUCT: 'chart.topItems', CUSTOMER: 'chart.topCustomers', ORDER: 'chart.topOrders' };

/** What each product, customer or order sells for against what it cost, with the margin it makes. */
export function marginCharts(report: MarginAnalysisReport, say: Say): ChartSpec[] {
  return currenciesOf(report.items ?? []).map(currency => {
    const rows = report.items.filter(i => i.currencyCode === currency).slice(0, CHART_TOP_N);

    return {
      id: `margin-${currency}`,
      title: say('chart.margin', { currency }),
      subtitle: say(GROUP_TEXT[report.criteria?.groupBy] ?? 'chart.topRows', { n: rows.length }),
      currency,
      type: 'bar' as const,
      data: {
        labels: rows.map(r => r.name || say('chart.noName')),
        datasets: [
          { type: 'bar', label: say('col.sellFor'), data: rows.map(r => r.sellingValue), backgroundColor: REVENUE_COLOR, borderRadius: 4 },
          { type: 'bar', label: say('col.cost'), data: rows.map(r => r.cost), backgroundColor: COST_COLOR, borderRadius: 4 },
          {
            type: 'line', label: say('col.profitPct'), data: rows.map(r => r.marginPercent ?? null), yAxisID: 'percent',
            borderColor: MARGIN_COLOR, backgroundColor: MARGIN_COLOR, tension: 0.3, pointRadius: 4
          }
        ]
      },
      options: verticalOptions(currency, true)
    };
  });
}

// ── R8 Sales vs purchase ─────────────────────────────────────────────────────

/** Revenue against the cost of the goods sold, period by period, with the gross margin they leave. */
export function salesVsPurchaseCharts(report: SalesVsPurchaseReport, say: Say): ChartSpec[] {
  return currenciesOf(report.items ?? []).map(currency => {
    const rows = report.items.filter(i => i.currencyCode === currency);

    return {
      id: `sales-vs-purchase-${currency}`,
      title: say('chart.sales', { currency }),
      subtitle: say('chart.salesText'),
      currency,
      type: 'bar' as const,
      data: {
        labels: rows.map(r => r.periodLabel),
        datasets: [
          { type: 'bar', label: say('col.soldFor'), data: rows.map(r => r.revenue), backgroundColor: REVENUE_COLOR, borderRadius: 4 },
          { type: 'bar', label: say('col.costOf'), data: rows.map(r => r.costOfGoodsSold), backgroundColor: COST_COLOR, borderRadius: 4 },
          {
            type: 'line', label: say('col.profitPct'), data: rows.map(r => r.grossMarginPercent ?? null), yAxisID: 'percent',
            borderColor: MARGIN_COLOR, backgroundColor: MARGIN_COLOR, tension: 0.3, pointRadius: 4
          }
        ]
      },
      options: verticalOptions(currency, true)
    };
  });
}

// ── R10 Product profitability ────────────────────────────────────────────────

/** Gross profit by product, most profitable first: a loss is red. */
export function profitabilityCharts(report: ProfitabilityReport, say: Say): ChartSpec[] {
  return currenciesOf(report.items ?? []).map(currency => {
    const rows = report.items.filter(i => i.currencyCode === currency).slice(0, CHART_TOP_N);

    return {
      id: `profitability-${currency}`,
      title: say('chart.best', { currency }),
      subtitle: say('chart.bestText', { n: rows.length }),
      currency,
      type: 'bar' as const,
      data: {
        labels: rows.map(r => `${r.rank}. ${r.productName || say('chart.noName')}`),
        datasets: [{
          label: say('col.profit'),
          data: rows.map(r => r.grossProfit),
          backgroundColor: rows.map(r => r.grossProfit < 0 ? LOSS_COLOR : MARGIN_COLOR),
          borderRadius: 4
        }]
      },
      options: horizontalOptions(currency, false, false, (ctx: any) => {
        const row = rows[ctx.dataIndex];
        return row?.marginPercent == null ? '' : say('chart.pct', { n: percent(row.marginPercent) });
      })
    };
  });
}
