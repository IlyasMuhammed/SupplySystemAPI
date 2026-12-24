import { Params } from '@angular/router';

/**
 * The fixed name of every feature the industry menus place. The key and `name` are generic and the same for every business;
 * what a user reads is the industry's display name (industry-layouts.ts), or `name` when the industry gives none.
 *
 * Nothing here decides who may see a link: AppMenu.FULL_MENU keeps the permissions and features, and a feature named here
 * only points at the FULL_MENU link it stands for.
 */
export interface MenuFeatureDef {
    name: string;
    /** routerLink or url of the FULL_MENU entry. */
    link: string;
    /** The entry's query parameters, when it has any. */
    query?: Params;
    /** A shortcut into another feature's page: shown whenever that feature is, with these query parameters. */
    shortcutOf?: string;
    icon?: string;
}

const P = '/portal/pages';
const f = (name: string, link: string, extra: Partial<MenuFeatureDef> = {}): MenuFeatureDef => ({ name, link: link.startsWith('/') ? link : `${P}/${link}`, ...extra });

export const MENU_FEATURES = {
    // Always at hand
    openPos: f('Open POS', '/pos'),
    dashboard: f('Dashboard', '/portal/dashboard'),
    inbox: f('My Inbox', 'workflow-inbox'),

    // Selling
    counterBills: f('Counter Bills', 'pos/orders'),
    counterReturns: f('Counter Returns', 'pos/orders', { query: { type: 'RETURN' }, shortcutOf: 'counterBills', icon: 'pi pi-fw pi-undo' }),
    shifts: f('Shifts', 'pos/shifts'),
    customers: f('Customers', 'customers'),
    storeCredit: f('Store Credit', 'pos/credit-notes'),
    inquiries: f('Inquiries', 'sales/inquiries'),
    quotations: f('Customer Quotations', 'sales/quotations'),
    saleOrders: f('Sale Orders', 'sales/orders'),
    salesInvoices: f('Sales Invoices', 'finance/sales-invoices'),
    newServiceInvoice: f('New Service Invoice', 'finance/sales-invoices/service/new'),

    // Items and stock
    items: f('All Items', 'inventory/products'),
    newItem: f('New Item', 'inventory/products/new'),
    stockPriceEntry: f('Stock & Price Entry', 'inventory/bulk-stock-entry'),
    expiry: f('Expiry', 'inventory/expiry-stock'),
    lowStock: f('Low Stock', 'inventory/reorder-alerts'),
    catalogImport: f('Import from Catalog', 'inventory/catalog'),
    categories: f('Categories', 'inventory/categories'),
    subCategories: f('Sub-Categories', 'inventory/sub-categories'),
    stockAdjustments: f('Stock Adjustments', 'inventory/stock-adjustments'),
    stockAllocations: f('Stock Allocations', 'inventory/allocations'),
    warehouses: f('All Warehouses', 'inventory/warehouses'),
    newWarehouse: f('New Warehouse', 'inventory/warehouses', { query: { action: 'create' } }),

    // Buying
    purchaseOrders: f('Purchase Orders', 'demand/purchase-orders'),
    newPurchaseOrder: f('New Purchase Order', 'demand/purchase-orders/create'),
    newGoodsReceipt: f('New Goods Receipt', 'warehouse/grn/create'),
    goodsReceipts: f('Goods Receipts', 'warehouse/grn'),
    suppliers: f('Suppliers', 'suppliers/supplier-list'),
    newSupplier: f('New Supplier', 'suppliers/supplier-create'),
    supplierPrices: f('Supplier Prices', 'demand/supplier-pricelists'),
    requisitions: f('Requisitions', 'demand/requisitions'),
    newRequisition: f('New Requisition', 'demand/requisitions/create'),
    supplierReturns: f('Returns to Suppliers', 'warehouse/sro'),
    newSupplierReturn: f('New Return to Supplier', 'warehouse/sro/create'),

    // Money
    paySupplier: f('Pay a Supplier', 'finance/payments/create'),
    supplierPayments: f('Supplier Payments', 'finance/payments'),
    receivePayment: f('Receive from Customer', 'finance/customer-payments/new'),
    customerPayments: f('Customer Payments', 'finance/customer-payments'),
    supplierInvoices: f('Supplier Invoices', 'finance/invoices'),
    customerLedger: f('Customer Ledger', 'finance/customer-ledger'),
    newSupplierInvoice: f('New Supplier Invoice', 'finance/invoices/create'),
    receivables: f('Customers Owe Us', 'finance/ar'),
    creditControl: f('Credit Control', 'finance/ar/credit'),
    customerStatements: f('Customer Statements', 'finance/ar/statements'),
    creditMemos: f('Credit Memos', 'finance/ar/credit-memos'),
    paymentReminders: f('Payment Reminders', 'finance/ar/dunning/runs'),
    reminderRules: f('Reminder Rules', 'finance/ar/dunning/procedures'),
    payables: f('We Owe Suppliers', 'finance/ap'),
    invoiceMatching: f('Invoice Matching', 'finance/ap/matching'),
    paymentSchedules: f('Payment Schedules', 'finance/ap/payment-schedules'),
    paymentRuns: f('Payment Runs', 'finance/ap/payment-runs'),
    supplierStatements: f('Supplier Statements', 'finance/ap/vendor-statement'),
    debitMemos: f('Debit Memos', 'finance/ap/debit-memos'),
    moneySettings: f('Money Settings', 'finance/ap/settings'),

    // Reports
    salesReports: f('Sales Reports', 'reports/sales-reports'),
    stockReport: f('Stock Levels & Value', 'reports/inventory-reports'),
    keyNumbers: f('Key Numbers', 'reports/kpi-dashboard'),
    purchaseSummary: f('Purchase Summary', 'reports/po-reports'),
    supplierPerformance: f('Supplier Performance', 'reports/supplier-performance'),
    waitingApproval: f('Waiting for Approval', 'reports/pending-approvals'),
    receivingDifferences: f('Receiving Differences', 'reports/grn-variance'),
    overdueInvoices: f('Overdue Invoices', 'reports/finance-reports'),
    exchangeDifferences: f('Exchange Differences', 'finance/exchange-differences'),

    // Staff
    employees: f('Employees', 'hrm/employees'),
    myProfile: f('My Profile', 'hrm/me/profile'),
    branches: f('Branches', 'hrm/org/branches'),
    departments: f('Departments', 'hrm/org/departments'),
    costCenters: f('Cost Centers', 'hrm/org/cost-centers'),
    designations: f('Designations', 'hrm/org/designations'),
    grades: f('Grades', 'hrm/org/grades'),
    hrSettings: f('HR Settings', 'hrm/settings'),

    // Settings
    stores: f('Shops and Tills', 'pos/stores'),
    users: f('Users', 'users'),
    roles: f('Roles', 'admin/roles'),
    tax: f('Tax', 'finance-setup/tax-codes'),
    returnReasons: f('Return Reasons', 'pos/return-reasons'),
    returnPolicy: f('Return Policy', 'pos/return-policy'),
    documentTemplates: f('Document Templates', 'onboarding/document-templates'),
    emailTemplates: f('Email Templates', 'onboarding/email-templates'),
    sampleData: f('Sample Data', 'onboarding/sample-data'),
    saleOrderSettings: f('Sale Order Settings', 'sale-order-settings'),
    leadTimes: f('Lead Time Defaults', 'lead-time-defaults'),
    rejectionReasons: f('Rejection Reasons', 'sales/rejection-reasons'),
    currencies: f('Currencies', 'finance-setup/currencies'),
    exchangeRates: f('Exchange Rates', 'finance-setup/exchange-rates'),
    currencyConfiguration: f('Currency Configuration', 'finance-setup/currency-configuration'),
    portalSettings: f('Portal Settings', 'portal-settings'),
    modules: f('Modules', 'settings/modules')
} as const satisfies Record<string, MenuFeatureDef>;

export type MenuFeature = keyof typeof MENU_FEATURES;

/** Identifies a link: its path and query parameters. */
export function linkKey(link: string, query?: Params | null): string {
    const q = Object.entries(query ?? {}).filter(([, v]) => v != null).sort(([a], [b]) => a.localeCompare(b)).map(([k, v]) => `${k}=${v}`).join('&');
    return q ? `${link}?${q}` : link;
}
