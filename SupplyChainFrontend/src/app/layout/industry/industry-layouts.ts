import type { MenuFeature } from './menu-features';

/**
 * The menu and home page of a kind of business. All industries share one code base: the groups below are the same for every
 * shop, and an industry only says what things are called there.
 *
 * To add one (retail, say), add a value to INDUSTRY_LAYOUTS with the module that marks it and its display names. A business
 * no layout matches keeps the full menu and the general dashboard.
 */
export type ShopGroupId = 'sales' | 'items' | 'buying' | 'money' | 'reports' | 'staff' | 'settings';

export interface ShopGroup {
    id: ShopGroupId;
    name: string;
    /** Used every day: always listed. */
    daily: MenuFeature[];
    /** The rest: under "More". */
    more: MenuFeature[];
    /** Links no list names (an optional module switched on later) join this group's More when their path starts with one of these. */
    owns: string[];
}

export interface IndustryLayout {
    id: string;
    /** The module that marks an organization of this industry. */
    module: string;
    groupNames?: Partial<Record<ShopGroupId, string>>;
    /** Display names; a feature left out shows its generic name. */
    names?: Partial<Record<MenuFeature, string>>;
    /** What the business calls the things it sells. */
    words: { item: string; items: string };
    /** Days ahead the home page's expiry card looks; leave out where nothing expires. */
    expiryDays?: number;
}

/** Above the groups, in this order. */
export const TOP_LINKS: MenuFeature[] = ['openPos', 'dashboard', 'inbox'];

export const SHOP_GROUPS: ShopGroup[] = [
    {
        id: 'sales', name: 'Sales',
        daily: ['counterBills', 'counterReturns', 'shifts', 'customers'],
        more: ['storeCredit', 'inquiries', 'quotations', 'saleOrders', 'salesInvoices', 'newServiceInvoice'],
        owns: ['pos', 'customers', 'sales', 'crm', 'services', 'logistics']
    },
    {
        id: 'items', name: 'Items',
        daily: ['items', 'newItem', 'stockPriceEntry', 'expiry', 'lowStock'],
        more: ['catalogImport', 'categories', 'subCategories', 'stockAdjustments', 'stockAllocations', 'warehouses', 'newWarehouse'],
        owns: ['inventory', 'material', 'manufacturing']
    },
    {
        id: 'buying', name: 'Buying',
        daily: ['purchaseOrders', 'newPurchaseOrder', 'newGoodsReceipt', 'goodsReceipts', 'suppliers', 'newSupplier'],
        more: ['supplierReturns', 'newSupplierReturn', 'supplierPrices', 'requisitions', 'newRequisition'],
        owns: ['demand', 'suppliers', 'warehouse']
    },
    {
        id: 'money', name: 'Money',
        daily: ['paySupplier', 'supplierPayments', 'receivePayment', 'customerPayments', 'supplierInvoices', 'customerLedger'],
        more: [
            'newSupplierInvoice', 'receivables', 'creditControl', 'customerStatements', 'creditMemos', 'paymentReminders', 'reminderRules', 'payables',
            'invoiceMatching', 'paymentSchedules', 'paymentRuns', 'supplierStatements', 'debitMemos', 'moneySettings'
        ],
        owns: ['finance']
    },
    {
        id: 'reports', name: 'Reports',
        daily: ['salesReports', 'stockReport', 'keyNumbers'],
        more: ['purchaseSummary', 'supplierPerformance', 'waitingApproval', 'receivingDifferences', 'overdueInvoices', 'exchangeDifferences'],
        owns: ['reports']
    },
    {
        id: 'staff', name: 'Staff',
        daily: ['employees', 'myProfile'],
        more: ['branches', 'departments', 'costCenters', 'designations', 'grades', 'hrSettings'],
        owns: ['hrm']
    },
    {
        id: 'settings', name: 'Settings',
        daily: ['stores', 'users', 'roles', 'tax'],
        more: [
            'returnReasons', 'returnPolicy', 'documentTemplates', 'emailTemplates', 'sampleData', 'saleOrderSettings', 'leadTimes', 'rejectionReasons',
            'currencies', 'exchangeRates', 'currencyConfiguration', 'portalSettings', 'modules'
        ],
        owns: []   // everything else
    }
];

export const PHARMACY_LAYOUT: IndustryLayout = {
    id: 'pharmacy',
    module: 'MODULE_PHARMACY',
    groupNames: { items: 'Medicines' },
    names: {
        counterBills: 'Bills', counterReturns: 'Returns',
        items: 'All Medicines', newItem: 'New Medicine',
        newGoodsReceipt: 'Receive Stock', goodsReceipts: 'Stock Received'
    },
    words: { item: 'medicine', items: 'medicines' },
    expiryDays: 90
};

export const INDUSTRY_LAYOUTS: IndustryLayout[] = [PHARMACY_LAYOUT];

/** The layout of an organization with these features, or null: the full menu and the general dashboard. */
export function industryLayout(featureCodes: readonly string[] | null | undefined, layouts: IndustryLayout[] = INDUSTRY_LAYOUTS): IndustryLayout | null {
    return layouts.find((l) => featureCodes?.includes(l.module)) ?? null;
}
