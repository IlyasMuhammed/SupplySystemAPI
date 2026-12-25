import { SalesReportKey } from '../../../services/sales-reports.service';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { Severity, LEDGER_ENTRY_SEVERITY } from '../../finance/receivables/receivables.shared';
import { SALE_ORDER_STATUS_SEVERITY } from '../../sales/sale-orders/sale-order-list/sale-order-list.component';
import { DELIVERY_STATUS_SEVERITY } from '../../logistics/deliveries/delivery-list/delivery-list.component';
import { ChartSpec, Say, agingCharts, marginCharts, profitabilityCharts, salesVsPurchaseCharts } from './sales-report-charts';

// The ten sales reports (A29 §15), as data: what each is called, what it needs, what can be filtered, and which
// tables and charts make it up. The dashboard draws every one of them from this, so what a report needs from the
// user, and from the server, is written down in one place.

export type CellKind = 'text' | 'code' | 'tag' | 'int' | 'qty' | 'money' | 'cost' | 'percent' | 'date';

export interface ColumnDef {
  /** A function when the heading depends on the report, as R7's does on what it is grouped by. */
  header: LabelKey | ((report: any) => LabelKey);
  field: string;
  /** Text when left out. A code is shown as words; a tag as words with a colour from `severity`. */
  kind?: CellKind;
  /** The list the code's words are in, before the shared list of statuses. */
  words?: string;
  severity?: Record<string, Severity>;
  /** What is said when there is nothing: a dash when left out. */
  empty?: LabelKey;
}

export interface SectionDef {
  id: string;
  title: LabelKey;
  rows: (report: any) => any[];
  columns: ColumnDef[];
  /** The report's own list, which the server pages. The other sections are whole. */
  paged?: boolean;
}

/**
 * What a filter is. Its `id` is the query parameter the server reads it as, and the key its value is held under:
 * a customer is `partnerId`, a product `productId`, and so on.
 */
export type FilterKind = 'dateFrom' | 'dateTo' | 'asOf' | 'customer' | 'select' | 'product' | 'variant' | 'warehouse';

export interface FilterDef {
  id: string;
  kind: FilterKind;
  label: LabelKey;
  /** A choice with no label is a code, shown in the words of its status. */
  options?: { label?: LabelKey; value: string }[];
  /** For a select: what it starts as, when that is not "all". */
  defaultValue?: string;
  /** The report cannot be run without it. */
  required?: boolean;
}

export interface ReportDef {
  key: SalesReportKey;
  /** R1 to R10, as §15 numbers them. */
  code: string;
  title: LabelKey;
  description: LabelKey;
  /** What the figures mean and what they leave out, for whoever reads them. */
  note: LabelKey;
  icon: string;
  /** Every one of these is needed to see the report: the reports themselves, and the books it is made of. */
  viewPermissions: string[];
  /** Every one of these is needed to download it. */
  exportPermissions: string[];
  filters: FilterDef[];
  sections: SectionDef[];
  charts?: (report: any, say: Say) => ChartSpec[];
}

// ── Shared pieces ────────────────────────────────────────────────────────────

const REPORT_VIEW = 'REPORT_VIEW';
const REPORT_EXPORT = 'REPORT_EXPORT';

/** The permissions behind a report: the reports themselves, and what the report is made of. */
const needs = (...books: string[]) => ({
  viewPermissions: [REPORT_VIEW, ...books],
  exportPermissions: [REPORT_EXPORT, ...books]
});

const dateFrom: FilterDef = { id: 'dateFrom', kind: 'dateFrom', label: 'invoices.from' };
const dateTo: FilterDef   = { id: 'dateTo',   kind: 'dateTo',   label: 'invoices.to' };
const customer: FilterDef = { id: 'partnerId', kind: 'customer', label: 'rep.customer' };

const all: { label?: LabelKey; value: string } = { label: 'rep.all', value: '' };

const SALE_ORDER_STATUSES = ['DRAFT', 'CONFIRMED', 'PARTIALLY_FULFILLED', 'FULFILLED', 'INVOICED', 'CLOSED', 'CANCELLED'];

/** Every delivery status that is not finished with: the ones R6 lists. */
export const OPEN_DELIVERY_STATUSES = [
  'DRAFT', 'RELEASED', 'PICKING', 'PICKED', 'PACKED', 'STAGED', 'PENDING_APPROVAL',
  'GOODS_ISSUED', 'IN_TRANSIT', 'PARTIALLY_DELIVERED', 'ON_HOLD'
];

const codeOptions = (codes: string[]) => [all, ...codes.map(value => ({ value }))];

const DELIVERY_MODES: { label?: LabelKey; value: string }[] = [
  { label: 'sendBy.SHIP', value: 'SHIP' },
  { label: 'sendBy.SELF_PICKUP', value: 'SELF_PICKUP' }
];

const AGING_SEVERITY: Record<string, Severity> = { '0-30': 'success', '31-60': 'info', '61-90': 'warn', '90+': 'danger' };

const text = (header: ColumnDef['header'], field: string): ColumnDef => ({ header, field });
const code = (header: LabelKey, field: string, words?: string): ColumnDef => ({ header, field, kind: 'code', words });
const tag = (header: LabelKey, field: string, severity: Record<string, Severity>, words?: string): ColumnDef => ({ header, field, kind: 'tag', severity, words });
const int = (header: LabelKey, field: string): ColumnDef => ({ header, field, kind: 'int' });
const qty = (header: LabelKey, field: string): ColumnDef => ({ header, field, kind: 'qty' });
const money = (header: LabelKey, field: string): ColumnDef => ({ header, field, kind: 'money' });
const cost = (header: LabelKey, field: string): ColumnDef => ({ header, field, kind: 'cost' });
const percent = (header: LabelKey, field: string): ColumnDef => ({ header, field, kind: 'percent' });
const date = (header: LabelKey, field: string): ColumnDef => ({ header, field, kind: 'date' });

const currency = text('col.cur', 'currencyCode');

const agingBuckets: ColumnDef[] = [
  money('col.d30', 'days0To30'), money('col.d60', 'days31To60'), money('col.d90', 'days61To90'), money('col.dMore', 'over90'), money('col.total', 'total')
];

// ── The ten ──────────────────────────────────────────────────────────────────

export const SALES_REPORTS: ReportDef[] = [
  {
    key: 'order-register', code: 'R1', title: 'report.order-register', icon: 'pi pi-shopping-bag',
    description: 'report.order-register.text',
    note: 'report.order-register.note',
    ...needs('SALE_ORDER_VIEW'),
    filters: [
      dateFrom, dateTo,
      { id: 'status', kind: 'select', label: 'rep.status', options: codeOptions(SALE_ORDER_STATUSES) },
      customer,
      { id: 'deliveryMode', kind: 'select', label: 'col.how', options: [all, ...DELIVERY_MODES] }
    ],
    sections: [
      {
        id: 'totals', title: 'part.total', rows: r => r.totals,
        columns: [currency, int('col.orders', 'orderCount'), money('col.sub', 'subtotal'), money('col.disc', 'discountAmount'), money('col.tax', 'taxAmount'), money('col.total', 'grandTotal')]
      },
      {
        id: 'orders', title: 'part.orders', paged: true, rows: r => r.items,
        columns: [
          text('col.order', 'soNumber'), date('col.orderDate', 'orderDate'), text('col.customer', 'customerName'),
          tag('col.status', 'status', SALE_ORDER_STATUS_SEVERITY), code('col.how', 'deliveryMode', 'sendBy'), currency,
          int('col.lines', 'lineCount'), money('col.sub', 'subtotal'), money('col.disc', 'discountAmount'),
          money('col.tax', 'taxAmount'), money('col.total', 'grandTotal')
        ]
      }
    ]
  },
  {
    key: 'customer-ledger', code: 'R2', title: 'report.customer-ledger', icon: 'pi pi-book',
    description: 'report.customer-ledger.text',
    note: 'report.customer-ledger.note',
    ...needs('CUSTOMER_LEDGER_VIEW'),
    filters: [{ ...customer, required: true }, dateFrom, dateTo],
    sections: [
      {
        id: 'summary', title: 'part.summary', rows: r => r.summaries,
        columns: [currency, money('col.opening', 'openingBalance'), money('col.bought', 'totalDebit'), money('col.paidBack', 'totalCredit'), money('col.closing', 'closingBalance'), int('col.entries', 'entryCount')]
      },
      {
        id: 'entries', title: 'part.entries', paged: true, rows: r => r.entries,
        columns: [
          date('col.date', 'entryDate'), tag('col.type', 'entryType', LEDGER_ENTRY_SEVERITY, 'entry'), text('col.ref', 'referenceNumber'),
          text('col.details', 'narration'), currency, money('col.bought', 'debitAmount'), money('col.paidBack', 'creditAmount'), money('col.balance', 'balance')
        ]
      }
    ]
  },
  {
    key: 'aging-receivables', code: 'R3', title: 'report.aging-receivables', icon: 'pi pi-clock',
    description: 'report.aging-receivables.text',
    note: 'report.aging-receivables.note',
    ...needs('SALES_INVOICE_VIEW'),
    filters: [{ id: 'asOf', kind: 'asOf', label: 'report.onDate' }, customer],
    sections: [
      { id: 'totals', title: 'part.total', rows: r => r.totals, columns: [currency, int('col.invoices', 'invoiceCount'), ...agingBuckets] },
      { id: 'customers', title: 'part.byCustomer', rows: r => r.customers, columns: [text('col.customer', 'customerName'), currency, int('col.invoices', 'invoiceCount'), ...agingBuckets] },
      {
        id: 'invoices', title: 'part.unpaid', paged: true, rows: r => r.invoices,
        columns: [
          text('col.invoice', 'invoiceNumber'), text('col.order', 'saleOrderNumber'), text('col.customer', 'customerName'), currency,
          date('col.invoiceDate', 'invoiceDate'), date('col.payBy', 'dueDate'), int('col.daysLate', 'daysPastDue'),
          tag('col.group', 'bucket', AGING_SEVERITY), money('col.total', 'grandTotal'), money('col.paid', 'amountPaid'), money('col.left', 'outstanding')
        ]
      }
    ],
    charts: agingCharts
  },
  {
    key: 'sales-by-product', code: 'R4', title: 'report.sales-by-product', icon: 'pi pi-box',
    description: 'report.sales-by-product.text',
    note: 'report.sales-by-product.note',
    ...needs('SALES_INVOICE_VIEW'),
    filters: [dateFrom, dateTo, customer],
    sections: [
      { id: 'totals', title: 'part.total', rows: r => r.totals, columns: [currency, int('col.items', 'productCount'), money('col.soldFor', 'revenue')] },
      {
        id: 'products', title: 'part.items', paged: true, rows: r => r.items,
        columns: [text('col.item', 'productName'), currency, qty('col.sold', 'quantitySold'), money('col.soldFor', 'revenue'), cost('col.avgPrice', 'averageUnitPrice')]
      }
    ]
  },
  {
    key: 'sales-by-customer', code: 'R5', title: 'report.sales-by-customer', icon: 'pi pi-users',
    description: 'report.sales-by-customer.text',
    note: 'report.sales-by-customer.note',
    ...needs('SALES_INVOICE_VIEW'),
    filters: [dateFrom, dateTo],
    sections: [
      {
        id: 'totals', title: 'part.total', rows: r => r.totals,
        columns: [currency, int('col.customers', 'customerCount'), int('col.orders', 'orderCount'), int('col.invoices', 'invoiceCount'), money('col.soldFor', 'revenue'), money('col.avgOrder', 'averageOrderValue')]
      },
      {
        id: 'customers', title: 'part.customers', paged: true, rows: r => r.items,
        columns: [text('col.customer', 'customerName'), currency, int('col.orders', 'orderCount'), int('col.invoices', 'invoiceCount'), money('col.soldFor', 'revenue'), money('col.avgOrder', 'averageOrderValue')]
      }
    ]
  },
  {
    key: 'fulfillment-status', code: 'R6', title: 'report.fulfillment-status', icon: 'pi pi-truck',
    description: 'report.fulfillment-status.text',
    note: 'report.fulfillment-status.note',
    ...needs('DELIVERY_VIEW'),
    filters: [
      { id: 'status', kind: 'select', label: 'rep.status', options: codeOptions(OPEN_DELIVERY_STATUSES) },
      { id: 'warehouseId', kind: 'warehouse', label: 'col.place' },
      { id: 'deliveryMode', kind: 'select', label: 'col.how', options: [all, ...DELIVERY_MODES] }
    ],
    sections: [
      { id: 'by-status', title: 'part.byStatus', rows: r => r.byStatus, columns: [tag('col.status', 'status', DELIVERY_STATUS_SEVERITY, 'sendState'), int('col.deliveries', 'count')] },
      { id: 'by-warehouse', title: 'part.byPlace', rows: r => r.byWarehouse ?? [], columns: [{ ...text('col.place', 'warehouseName'), empty: 'report.noPlace' }, int('col.deliveries', 'count')] },
      { id: 'by-mode', title: 'part.byHow', rows: r => r.byDeliveryMode, columns: [code('col.how', 'deliveryMode', 'sendBy'), int('col.deliveries', 'count')] },
      {
        id: 'deliveries', title: 'part.open', paged: true, rows: r => r.items,
        columns: [
          text('col.delivery', 'deliveryNumber'), text('col.order', 'saleOrderNumber'), text('col.customer', 'customerName'),
          tag('col.status', 'status', DELIVERY_STATUS_SEVERITY, 'sendState'), code('col.how', 'deliveryMode', 'sendBy'), text('col.place', 'warehouseName'),
          date('col.asked', 'requestedDate'), date('col.promised', 'promisedDate'), int('col.daysOpen', 'daysOpen'),
          int('col.lines', 'lineCount'), qty('col.ordered', 'quantityOrdered'), qty('col.delivered', 'quantityDelivered')
        ]
      }
    ]
  },
  {
    key: 'margin-analysis', code: 'R7', title: 'report.margin-analysis', icon: 'pi pi-percentage',
    description: 'report.margin-analysis.text',
    note: 'report.margin-analysis.note',
    ...needs('SALE_ORDER_VIEW'),
    filters: [
      dateFrom, dateTo,
      {
        id: 'groupBy', kind: 'select', label: 'report.groupBy', defaultValue: 'PRODUCT',
        options: [{ label: 'rep.item', value: 'PRODUCT' }, { label: 'rep.customer', value: 'CUSTOMER' }, { label: 'rep.order', value: 'ORDER' }]
      }
    ],
    sections: [
      {
        id: 'totals', title: 'part.total', rows: r => r.totals,
        columns: [currency, int('col.groups', 'groupCount'), int('col.costed', 'lineCount'), int('col.uncosted', 'uncostedLineCount'), money('col.sellFor', 'sellingValue'), money('col.cost', 'cost'), money('col.profit', 'margin'), percent('col.profitPct', 'marginPercent')]
      },
      {
        id: 'margins', title: 'part.profits', paged: true, rows: r => r.items,
        columns: [
          text(r => ({ PRODUCT: 'rep.item', CUSTOMER: 'rep.customer', ORDER: 'rep.order' } as Record<string, LabelKey>)[r?.criteria?.groupBy] ?? 'report.name', 'name'),
          text('col.customer', 'detail'), currency, int('col.lines', 'lineCount'), qty('col.qty', 'quantity'),
          money('col.sellFor', 'sellingValue'), money('col.cost', 'cost'), money('col.profit', 'margin'), percent('col.profitPct', 'marginPercent'),
          cost('col.avgPrice', 'averageSellingPrice'), cost('col.avgCost', 'averageCost')
        ]
      }
    ],
    charts: marginCharts
  },
  {
    key: 'sales-vs-purchase', code: 'R8', title: 'report.sales-vs-purchase', icon: 'pi pi-chart-line',
    description: 'report.sales-vs-purchase.text',
    note: 'report.sales-vs-purchase.note',
    ...needs('SALES_INVOICE_VIEW', 'PRODUCT_LEDGER_VIEW'),
    filters: [
      dateFrom, dateTo,
      {
        id: 'period', kind: 'select', label: 'col.period', defaultValue: 'MONTH',
        options: [{ label: 'report.day', value: 'DAY' }, { label: 'report.week', value: 'WEEK' }, { label: 'report.month', value: 'MONTH' }]
      }
    ],
    sections: [
      {
        id: 'totals', title: 'part.total', rows: r => r.totals,
        columns: [currency, int('col.periods', 'periodCount'), int('col.invoices', 'invoiceCount'), money('col.soldFor', 'revenue'), money('col.costOf', 'costOfGoodsSold'), money('col.profit', 'grossMargin'), percent('col.profitPct', 'grossMarginPercent'), money('col.noCost', 'uncostedRevenue')]
      },
      {
        id: 'periods', title: 'part.periods', paged: true, rows: r => r.items,
        columns: [text('col.period', 'periodLabel'), currency, int('col.invoices', 'invoiceCount'), money('col.soldFor', 'revenue'), money('col.costOf', 'costOfGoodsSold'), money('col.profit', 'grossMargin'), percent('col.profitPct', 'grossMarginPercent'), money('col.noCost', 'uncostedRevenue')]
      }
    ],
    charts: salesVsPurchaseCharts
  },
  {
    key: 'product-ledger', code: 'R9', title: 'report.product-ledger', icon: 'pi pi-list',
    description: 'report.product-ledger.text',
    note: 'report.product-ledger.note',
    ...needs('PRODUCT_LEDGER_VIEW'),
    filters: [
      { id: 'productId', kind: 'product', label: 'rep.item', required: true },
      { id: 'variantId', kind: 'variant', label: 'col.variant' },
      dateFrom, dateTo
    ],
    sections: [
      {
        id: 'summary', title: 'part.summary', rows: r => (r.summary ? [r.summary] : []),
        columns: [
          qty('col.openQty', 'openingQuantity'), money('col.openVal', 'openingValue'), qty('col.qtyIn', 'quantityIn'), money('col.valIn', 'valueIn'),
          qty('col.qtyOut', 'quantityOut'), money('col.valOut', 'valueOut'), qty('col.closeQty', 'closingQuantity'), money('col.closeVal', 'closingValue'),
          cost('col.closeCost', 'closingWeightedAverageCost'), int('col.moves', 'movementCount')
        ]
      },
      {
        id: 'movements', title: 'part.moves', paged: true, rows: r => r.items,
        columns: [
          date('col.date', 'entryDate'), text('col.variant', 'variantName'), text('col.code', 'sku'), code('col.type', 'entryType', 'move'), text('col.ref', 'referenceNumber'),
          text('col.partner', 'partnerName'), code('col.dir', 'direction', 'move'), qty('col.qty', 'quantity'), cost('col.unitCost', 'unitCost'), money('col.totalCost', 'totalCost'),
          qty('col.heldQty', 'runningQty'), money('col.heldVal', 'runningValue'), cost('col.avgCost', 'weightedAverageCost')
        ]
      }
    ]
  },
  {
    key: 'product-profitability', code: 'R10', title: 'report.product-profitability', icon: 'pi pi-star',
    description: 'report.product-profitability.text',
    note: 'report.product-profitability.note',
    ...needs('PRODUCT_LEDGER_VIEW', 'SALES_INVOICE_VIEW'),
    filters: [dateFrom, dateTo],
    sections: [
      {
        id: 'totals', title: 'part.total', rows: r => r.totals,
        columns: [currency, int('col.items', 'productCount'), money('col.soldFor', 'revenue'), money('col.costOf', 'costOfGoodsSold'), money('col.profit', 'grossProfit'), percent('col.profitPct', 'marginPercent')]
      },
      {
        id: 'products', title: 'part.items', paged: true, rows: r => r.items,
        columns: [int('col.rank', 'rank'), text('col.item', 'productName'), currency, qty('col.sold', 'quantitySold'), money('col.soldFor', 'revenue'), money('col.costOf', 'costOfGoodsSold'), money('col.profit', 'grossProfit'), percent('col.profitPct', 'marginPercent')]
      }
    ],
    charts: profitabilityCharts
  }
];

export function findReport(key: string | null | undefined): ReportDef | undefined {
  return SALES_REPORTS.find(r => r.key === key);
}

/** The ten as people ask for them: the sales first, then what they earn, then the accounts. */
export const REPORT_GROUPS: { title: LabelKey; keys: SalesReportKey[] }[] = [
  { title: 'group.sales', keys: ['sales-by-product', 'sales-by-customer', 'order-register', 'fulfillment-status'] },
  { title: 'report.profitGroup', keys: ['sales-vs-purchase', 'product-profitability', 'margin-analysis'] },
  { title: 'report.accountsGroup', keys: ['aging-receivables', 'customer-ledger', 'product-ledger'] }
];
