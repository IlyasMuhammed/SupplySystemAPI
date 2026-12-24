import { Component, Optional, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { MenuItem } from 'primeng/api';
import { AppMenuitem } from './app.menuitem';
import { AuthService } from '../../pages/service/auth.service';
import { FeatureState, TenantService } from '../../pages/service/tenant.service';
import { ModuleService } from '../../services/module.service';
import { AccountingService } from '../../services/accounting.service';
import { hrmMenuGroup, HRM_ROUTE } from '../../pages/hrm/core/hrm.nav';
import { organizationSettingsGroup } from '../../pages/onboarding/onboarding.nav';
import { arrangeMenu } from '../industry/arrange-menu';
import { industryLayout } from '../industry/industry-layouts';
import { Labels } from '../labels/labels';
import {
    AP_READ, ARAP_SETTINGS_READ, AR_READ, CREDIT_MEMO_READ, CREDIT_READ, DEBIT_MEMO_READ, DUNNING_PROCEDURE_READ, DUNNING_RUN_READ, MATCH_READ, PAYMENT_RUN_READ, SCHEDULE_READ,
    STATEMENT_READ, VENDOR_STATEMENT_READ
} from '../../services/ar-ap.service';

/** A42 — the General Ledger group's first entry (Dashboard / "Set up general ledger"). */
export const GL_DASHBOARD_ID = 'gl-dashboard';

/**
 * MenuItem extended with:
 * - permRequired: role-permission gate — the user needs at least one of these JWT permissions.
 * - alsoRequired: a second permission gate that must pass too (any one of these). Used where an item
 *   keeps a group-level gate it used to inherit from a group it was moved out of.
 * - featureCode: org feature-toggle gate (MT-005) — GET /api/tenant/current's enabledFeatureCodes. A list
 *   means every listed feature must be enabled (an item moved out of a gated group keeps that group's code).
 * - superAdminOnly: visible only to Super Admin, bypassing both gates above entirely (Super Admin
 *   is outside org scope, per MT-005).
 *
 * Visibility (see filterItems): Super Admin sees every item unfiltered, plus the superAdminOnly
 * group; everyone else needs every feature enabled AND the permission gates passed. A group whose
 * children are all hidden is hidden too.
 *
 * The groups follow the work: sales → production → procurement → warehouse → fulfilment → finance,
 * then reports (in the same order) and administration.
 */
export type NavItem = MenuItem & {
    permRequired?: string[];
    alsoRequired?: string[];
    featureCode?: string | string[];
    /** At least one of these features (A49 G-8: AR needs a source of invoices, AP a source of bills). */
    anyFeature?: string[];
    superAdminOnly?: boolean;
    items?: NavItem[];
    /** Set by filterItems on a visible ComingSoon item (A51 P4). */
    comingSoon?: boolean;
    /** Industry menu: a link above the groups. */
    topLink?: boolean;
    /** Industry menu: the "More (n)" entry of a group; reads "Show less" while open. */
    moreToggle?: boolean;
};

/** A42 — the three GL codes every A42 page opens for. */
const GL_READ_PERMS = ['GL_VIEW', 'GL_ACCOUNT_MANAGE', 'GL_SETUP_MANAGE'];
/** A47 contract §0 "JE-READ" — journal entries and journal types (same as their routes). */
const GL_JOURNAL_MENU_PERMS = [...GL_READ_PERMS, 'GL_JOURNAL_CREATE', 'GL_JOURNAL_EDIT', 'GL_JOURNAL_DELETE', 'GL_JOURNAL_POST', 'GL_JOURNAL_REVERSE'];
const GL_RECONCILE_PERMS = ['GL_RECONCILE_VIEW', 'GL_RECONCILE_EXECUTE'];
const GL_PERIOD_CLOSE_PERMS = ['GL_PERIOD_CLOSE_VIEW', 'GL_PERIOD_CLOSE_EXECUTE', 'GL_PERIOD_CLOSE_ADMIN'];

/**
 * A49 G-8 (BR-G8-002) — an HR + Finance organization has no invoices or bills to manage: the AR side hides without a source of
 * customer documents, the AP side without a source of vendor bills. P2-S keeps Customers and Suppliers, so it keeps both (A-14, A-17).
 */
const AR_SOURCES = ['MODULE_DEMAND', 'MODULE_CUSTOMERS', 'MODULE_POS'];
const AP_SOURCES = ['MODULE_DEMAND', 'MODULE_SUPPLIERS'];

/** The permissions the Reports group used to require of every report in it. */
const REPORT_PERMS = ['REPORT_VIEW', 'REPORT_EXPORT', 'AUDIT_LOG_VIEW'];

@Component({
    selector: 'app-menu',
    standalone: true,
    imports: [CommonModule, AppMenuitem, RouterModule],
    template: `<ul class="layout-menu">
        <ng-container *ngFor="let item of model(); let i = index">
            <li app-menuitem *ngIf="!item.separator" [item]="item" [index]="i" [root]="!item.topLink"></li>
            <li *ngIf="item.separator" class="menu-separator"></li>
        </ng-container>
    </ul> `
})
export class AppMenu {
    constructor(
        private authService: AuthService,
        private tenantService: TenantService,
        // A37 — optional so the filtering can be unit-tested with plain fakes. ModuleService.refresh() also reloads
        // GET /api/tenant/current, whose enabledFeatureCodes drive the gates below.
        @Optional() private moduleService?: ModuleService,
        // A42 — the GL setup status (the General Ledger group's first entry); optional for the same reason.
        @Optional() private accounting?: AccountingService,
        @Optional() private labels?: Labels
    ) {}

    // Static structure — the underlying nav tree never changes mid-session, only its filtered
    // visibility does (see `model`), so this is built once rather than in ngOnInit.
    // A51 P4 - static so the route guard (featureVisibilityGuard) reads the very same route -> feature map the menu uses.
    static readonly FULL_MENU: NavItem[] = [

        // ── Home ──────────────────────────────────────────────────────────
        // What most people open first: the dashboard, their approvals, the KPIs.
        {
            label: 'Home',
            items: [
                {
                    label: 'Dashboard',
                    icon: 'pi pi-fw pi-home',
                    routerLink: ['/portal/dashboard']
                },
                // All authenticated users — the inbox shows only their own tasks.
                {
                    label: 'My Inbox',
                    icon: 'pi pi-fw pi-inbox',
                    routerLink: ['/portal/pages/workflow-inbox'],
                    featureCode: 'MODULE_WORKFLOW_ENGINE'
                },
                {
                    label: 'KPI Dashboard',
                    icon: 'pi pi-fw pi-chart-bar',
                    routerLink: ['/portal/pages/reports/kpi-dashboard'],
                    featureCode: 'MODULE_REPORTS',
                    permRequired: ['REPORT_VIEW', 'REPORT_EXPORT']
                }
            ]
        },

        // ── Sales (Addendum 29) ───────────────────────────────────────────
        // Order-to-cash starts here. Sale orders live in the Demand module, so the same feature gate as procurement —
        // set per item, not on the group, so the always-on Customers item stays visible without Demand (A37 R-1).
        {
            label: 'Sales',
            items: [
                // A37 D-13 — the Customer Master (always-on module); same code as the route.
                { label: 'Customers', icon: 'pi pi-fw pi-users',
                  routerLink: ['/portal/pages/customers'],
                  featureCode: 'MODULE_CUSTOMERS',
                  permRequired: ['CUSTOMER_VIEW'] },
                // A32-PB-08 — customer inquiries, first step of the pre-order chain; same code as the route.
                { label: 'Inquiries', icon: 'pi pi-fw pi-inbox',
                  routerLink: ['/portal/pages/sales/inquiries'],
                  featureCode: 'MODULE_DEMAND',
                  permRequired: ['SALE_INQUIRY_VIEW'] },
                // A32-PC-10 — seller-side quotations (not the procurement RFQ quotations); same code as the route.
                { label: 'Customer Quotations', icon: 'pi pi-fw pi-file-edit',
                  routerLink: ['/portal/pages/sales/quotations'],
                  featureCode: 'MODULE_DEMAND',
                  permRequired: ['SALE_QUOTATION_VIEW'] },
                {
                    label: 'Sale Orders',
                    icon: 'pi pi-fw pi-shopping-bag',
                    featureCode: 'MODULE_DEMAND',
                    items: [
                        { label: 'All Sale Orders', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/sales/orders'],
                          permRequired: ['SALE_ORDER_VIEW', 'SALE_ORDER_CREATE', 'SALE_ORDER_EDIT', 'SALE_ORDER_CONFIRM'] }
                    ]
                }
            ]
        },

        // ── CRM (Addendum 41) ─────────────────────────────────────────────
        // Before the sale: leads, the opportunity pipeline, the conversations with prospects, campaigns. Same codes as the routes.
        {
            label: 'Lead Management',
            featureCode: 'MODULE_CRM',
            items: [
                { label: 'Leads', icon: 'pi pi-fw pi-user-plus',
                  routerLink: ['/portal/pages/crm/leads'],
                  permRequired: ['CRM_VIEW_LEADS'] },
                { label: 'Opportunities', icon: 'pi pi-fw pi-chart-line',
                  routerLink: ['/portal/pages/crm/opportunities'],
                  permRequired: ['CRM_VIEW_OPPORTUNITIES'] },
                { label: 'Activities', icon: 'pi pi-fw pi-calendar',
                  routerLink: ['/portal/pages/crm/activities'],
                  permRequired: ['CRM_VIEW_ACTIVITIES'] },
                { label: 'Campaigns', icon: 'pi pi-fw pi-megaphone',
                  routerLink: ['/portal/pages/crm/campaigns'],
                  featureCode: 'FEATURE_CRM_CAMPAIGN_TRACKING',
                  permRequired: ['CRM_VIEW_CAMPAIGNS', 'CRM_MANAGE_CAMPAIGNS'] }
            ]
        },

        // ── Manufacturing (Addendum 30) ────────────────────────────────────
        // What is made to order or for stock, and what it needs bought. Its reports are under Reports.
        {
            label: 'Manufacturing',
            featureCode: 'MODULE_MANUFACTURING',
            items: [
                // A31-C4/A31-PB-09 — "Bills of Materials" removed from the nav; BOM management is
                // now inline on each product's own "Bill of Materials" tab.
                {
                    label: 'Production Orders',
                    icon: 'pi pi-fw pi-cog',
                    items: [
                        { label: 'New Order', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/manufacturing/production-orders/new'],
                          permRequired: ['PROD_CREATE'] },
                        { label: 'All Orders', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/manufacturing/production-orders'],
                          permRequired: ['PROD_VIEW'] },
                        // A31 C9 — consolidated per-product view of what production needs bought.
                        { label: 'Purchase Required', icon: 'pi pi-fw pi-shopping-cart',
                          routerLink: ['/portal/pages/manufacturing/purchase-required'],
                          permRequired: ['SUPPLY_VIEW'] }
                    ]
                }
            ]
        },

        // ── Services (Addendum 36 D-15) ───────────────────────────────────────
        // Service orders: field/workshop jobs, their materials and what they consumed.
        {
            label: 'Services',
            featureCode: 'MODULE_SERVICES',
            items: [
                {
                    label: 'Service Orders',
                    icon: 'pi pi-fw pi-wrench',
                    items: [
                        { label: 'New Service Order', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/services/service-orders/new'],
                          permRequired: ['SERVICE_ORDER_CREATE'] },
                        { label: 'All Service Orders', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/services/service-orders'],
                          permRequired: ['SERVICE_ORDER_VIEW'] },
                        { label: 'Dashboard', icon: 'pi pi-fw pi-chart-bar',
                          routerLink: ['/portal/pages/services/service-orders/dashboard'],
                          permRequired: ['SERVICE_ORDER_VIEW'] }
                    ]
                }
            ]
        },

        // ── Point of Sale (Addendum 38, docs/pos/API-CONTRACT.md §11) ──────────
        // Back office for the tills; "Open POS" opens the full-screen /pos app (outside the portal) in a new tab.
        {
            label: 'Point of Sale',
            featureCode: 'MODULE_POS',
            items: [
                { label: 'Stores', icon: 'pi pi-fw pi-shop',
                  routerLink: ['/portal/pages/pos/stores'],
                  permRequired: ['POS_STORE_VIEW'] },
                { label: 'Shifts', icon: 'pi pi-fw pi-clock',
                  routerLink: ['/portal/pages/pos/shifts'],
                  permRequired: ['POS_SHIFT_VIEW'] },
                { label: 'POS Orders', icon: 'pi pi-fw pi-receipt',
                  routerLink: ['/portal/pages/pos/orders'],
                  permRequired: ['POS_ORDER_VIEW'] },
                // A39 — "credit notes" in the API are POS store credit (CN-…), labelled so to stay apart from Finance SCN-….
                { label: 'Store credit', icon: 'pi pi-fw pi-wallet',
                  routerLink: ['/portal/pages/pos/credit-notes'],
                  featureCode: 'FEATURE_POS_CREDIT_NOTES',
                  permRequired: ['POS_CREDIT_NOTE_VIEW'] },
                { label: 'Return reasons', icon: 'pi pi-fw pi-list',
                  routerLink: ['/portal/pages/pos/return-reasons'],
                  permRequired: ['POS_RETURN_REASON_MANAGE'] },
                { label: 'Return policy', icon: 'pi pi-fw pi-shield',
                  routerLink: ['/portal/pages/pos/return-policy'],
                  permRequired: ['POS_RETURN_POLICY_MANAGE'] },
                { label: 'Open POS', icon: 'pi pi-fw pi-external-link',
                  url: '/pos', target: '_blank',
                  permRequired: ['POS_ORDER_CREATE'] }
            ]
        },

        // ── Procurement ───────────────────────────────────────────────────
        // Requisitions/Quotations/POs are backed by the Demand module (MODULE_DEMAND) — the
        // ticket's own catalog names MODULE_PROCUREMENT as an unimplemented placeholder ("functionality
        // currently lives under Demand"), so gating on it would hide this group for every plan tier
        // that has MODULE_DEMAND on but MODULE_PROCUREMENT off (i.e. everyone except Enterprise).
        {
            label: 'Procurement',
            items: [
                {
                    label: 'Requisitions',
                    icon: 'pi pi-fw pi-file-edit',
                    featureCode: 'MODULE_DEMAND',
                    items: [
                        { label: 'New Requisition', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/demand/requisitions/create'],
                          permRequired: ['REQUISITION_CREATE'] },
                        { label: 'All Requisitions', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/demand/requisitions'],
                          permRequired: ['REQUISITION_VIEW_OWN', 'REQUISITION_VIEW_ALL', 'REQUISITION_CREATE', 'REQUISITION_APPROVE'] }
                    ]
                },
                {
                    // Quotes suppliers send us. Not the Sales "Customer Quotations" (quotes we send).
                    label: 'Supplier Quotes (RFQ)',
                    icon: 'pi pi-fw pi-envelope',
                    // A37 §1.3 — RFQs are a switchable sub-feature of Demand.
                    featureCode: ['MODULE_DEMAND', 'FEATURE_RFQ_MANAGEMENT'],
                    items: [
                        { label: 'New RFQ', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/demand/quotations/create'],
                          permRequired: ['RFQ_CREATE', 'RFQ_MANAGE'] },
                        { label: 'All Supplier Quotes', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/demand/quotations'],
                          permRequired: ['RFQ_VIEW', 'RFQ_CREATE', 'RFQ_MANAGE'] }
                    ]
                },
                {
                    label: 'Purchase Orders',
                    icon: 'pi pi-fw pi-shopping-cart',
                    featureCode: 'MODULE_DEMAND',
                    items: [
                        { label: 'New Purchase Order', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/demand/purchase-orders/create'],
                          permRequired: ['PO_CREATE'] },
                        { label: 'All Purchase Orders', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/demand/purchase-orders'],
                          permRequired: ['PO_VIEW', 'PO_CREATE', 'PO_EDIT', 'PO_APPROVE'] }
                    ]
                },
                // A45 — what each vendor charges per product; prices purchase order lines automatically.
                { label: 'Supplier Pricelists', icon: 'pi pi-fw pi-dollar',
                  routerLink: ['/portal/pages/demand/supplier-pricelists'],
                  featureCode: 'MODULE_DEMAND',
                  permRequired: ['PO_VIEW', 'PO_CREATE', 'PO_EDIT', 'PO_APPROVE'] },
                {
                    label: 'Suppliers',
                    icon: 'pi pi-fw pi-building',
                    featureCode: 'MODULE_SUPPLIERS',
                    items: [
                        { label: 'New Supplier', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/suppliers/supplier-create'],
                          permRequired: ['SUPPLIER_CREATE', 'SUPPLIER_MANAGE'] },
                        { label: 'All Suppliers', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/suppliers/supplier-list'],
                          permRequired: ['SUPPLIER_VIEW', 'SUPPLIER_CREATE', 'SUPPLIER_EDIT', 'SUPPLIER_MANAGE'] },
                        { label: 'Supplier Scorecard', icon: 'pi pi-fw pi-star',
                          routerLink: ['/portal/pages/suppliers/supplier-scorecard'],
                          featureCode: 'SCREEN_SUPPLIER_SCORECARD',
                          permRequired: ['SUPPLIER_VIEW', 'SUPPLIER_EDIT', 'SUPPLIER_MANAGE'] },
                        // Purchase prices per supplier — not the carriers' freight tariffs.
                        { label: 'Supplier Price Lists', icon: 'pi pi-fw pi-tags',
                          routerLink: ['/portal/pages/suppliers/rate-cards'],
                          featureCode: 'FEATURE_SUPPLIER_PRICE_LISTS',
                          permRequired: ['SUPPLIER_MANAGE'] },
                        { label: 'New Business Partner', icon: 'pi pi-fw pi-plus-circle',
                          routerLink: ['/portal/pages/suppliers/partner-create'],
                          featureCode: 'FEATURE_BUSINESS_PARTNERS',
                          permRequired: ['SUPPLIER_CREATE', 'SUPPLIER_MANAGE'] },
                        { label: 'Business Partners', icon: 'pi pi-fw pi-sitemap',
                          routerLink: ['/portal/pages/suppliers/partner-list'],
                          featureCode: 'FEATURE_BUSINESS_PARTNERS',
                          permRequired: ['SUPPLIER_VIEW', 'SUPPLIER_CREATE', 'SUPPLIER_EDIT', 'SUPPLIER_MANAGE'] }
                    ]
                }
            ]
        },

        // ── Warehouse & Inventory ─────────────────────────────────────────
        // Its ledger is under Reports → Inventory & Warehouse.
        {
            label: 'Warehouse & Inventory',
            items: [
                {
                    label: 'Products',
                    icon: 'pi pi-fw pi-box',
                    featureCode: 'MODULE_INVENTORY',
                    items: [
                        { label: 'New Product', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/inventory/products/new'],
                          permRequired: ['STOCK_MANAGE'] },
                        { label: 'All Products', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/inventory/products'],
                          permRequired: ['INVENTORY_VIEW', 'STOCK_MANAGE'] },
                        // A51 — copy standard products from the platform's catalog.
                        { label: 'Import from Catalog', icon: 'pi pi-fw pi-download',
                          routerLink: ['/portal/pages/inventory/catalog'],
                          permRequired: ['INVENTORY_VIEW', 'STOCK_MANAGE'] },
                        { label: 'Categories', icon: 'pi pi-fw pi-tags',
                          routerLink: ['/portal/pages/inventory/categories'],
                          permRequired: ['INVENTORY_VIEW', 'STOCK_MANAGE'] },
                        { label: 'Sub-Categories', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/inventory/sub-categories'],
                          permRequired: ['INVENTORY_VIEW', 'STOCK_MANAGE'] }
                    ]
                },
                {
                    label: 'Allocations',
                    icon: 'pi pi-fw pi-share-alt',
                    featureCode: 'MODULE_INVENTORY',
                    items: [
                        { label: 'Allocation Dashboard', icon: 'pi pi-fw pi-chart-bar',
                          routerLink: ['/portal/pages/inventory/allocations'],
                          permRequired: ['ALLOCATION_VIEW'] }
                    ]
                },
                {
                    label: 'Warehouses',
                    icon: 'pi pi-fw pi-warehouse',
                    featureCode: 'MODULE_INVENTORY',
                    items: [
                        { label: 'New Warehouse', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/inventory/warehouses'],
                          queryParams: { action: 'create' },
                          permRequired: ['STOCK_MANAGE'] },
                        { label: 'All Warehouses', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/inventory/warehouses'],
                          permRequired: ['INVENTORY_VIEW', 'STOCK_MANAGE'] }
                    ]
                },
                {
                    label: 'Goods Receipts',
                    icon: 'pi pi-fw pi-truck',
                    featureCode: 'MODULE_WAREHOUSE',
                    items: [
                        { label: 'New GRN', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/warehouse/grn/create'],
                          permRequired: ['GOODS_RECEIVE'] },
                        { label: 'All GRNs', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/warehouse/grn'],
                          permRequired: ['GOODS_RECEIVE', 'GRN_APPROVE', 'GRN_FINANCE_APPROVE', 'GRN_QC_CONFIRM'] }
                    ]
                },
                {
                    label: 'Supplier Returns',
                    icon: 'pi pi-fw pi-reply',
                    // A37 §1.3 — SROs are the Purchase Returns sub-feature of Warehouse.
                    featureCode: ['MODULE_WAREHOUSE', 'FEATURE_PURCHASE_RETURNS'],
                    items: [
                        { label: 'New Return Order', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/warehouse/sro/create'],
                          permRequired: ['GOODS_RECEIVE', 'WAREHOUSE_TRANSFER'] },
                        { label: 'All Return Orders', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/warehouse/sro'],
                          permRequired: ['GOODS_RECEIVE', 'WAREHOUSE_TRANSFER'] }
                    ]
                },
                {
                    label: 'Stock & Price Entry',
                    icon: 'pi pi-fw pi-table',
                    routerLink: ['/portal/pages/inventory/bulk-stock-entry'],
                    featureCode: 'MODULE_INVENTORY',
                    permRequired: ['STOCK_ADJUST', 'STOCK_MANAGE', 'STOCK_BULK_ENTRY_POST']
                },
                {
                    label: 'Stock Adjustments',
                    icon: 'pi pi-fw pi-arrows-v',
                    routerLink: ['/portal/pages/inventory/stock-adjustments'],
                    featureCode: 'MODULE_INVENTORY',
                    permRequired: ['STOCK_ADJUST']
                },
                {
                    label: 'Reorder Alerts',
                    icon: 'pi pi-fw pi-bell',
                    routerLink: ['/portal/pages/inventory/reorder-alerts'],
                    featureCode: 'MODULE_INVENTORY',
                    permRequired: ['REORDER_MANAGE', 'INVENTORY_VIEW']
                },
                {
                    label: 'Expiry Stock',
                    icon: 'pi pi-fw pi-calendar-times',
                    routerLink: ['/portal/pages/inventory/expiry-stock'],
                    featureCode: 'MODULE_PHARMACY',
                    permRequired: ['INVENTORY_VIEW']
                }
            ]
        },

        // ── Material Management ───────────────────────────────────────────
        // Issuing stock to projects and departments. Its registers and ledgers are under Reports → Material.
        {
            label: 'Material Management',
            featureCode: 'MODULE_MIR',
            items: [
                {
                    label: 'Projects',
                    icon: 'pi pi-fw pi-briefcase',
                    items: [
                        { label: 'New Project', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/material/projects/new'],
                          permRequired: ['MATERIAL_MANAGE'] },
                        { label: 'All Projects', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/material/projects'],
                          permRequired: ['MATERIAL_VIEW', 'MATERIAL_MANAGE'] }
                    ]
                },
                {
                    label: 'Issue Requests (MIR)',
                    icon: 'pi pi-fw pi-file-export',
                    items: [
                        { label: 'New MIR', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/material/mir/create'],
                          permRequired: ['MATERIAL_MANAGE'] },
                        { label: 'All MIRs', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/material/mir'],
                          permRequired: ['MATERIAL_VIEW', 'MATERIAL_MANAGE'] }
                    ]
                },
                {
                    label: 'Issue Vouchers (MIV)',
                    icon: 'pi pi-fw pi-receipt',
                    items: [
                        { label: 'All MIVs', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/material/miv'],
                          permRequired: ['MATERIAL_VIEW', 'MATERIAL_MANAGE'] }
                    ]
                },
                {
                    label: 'Material Returns',
                    icon: 'pi pi-fw pi-replay',
                    routerLink: ['/portal/pages/material/returns'],
                    permRequired: ['MATERIAL_VIEW', 'MATERIAL_MANAGE']
                },
                {
                    label: 'Wastage Records',
                    icon: 'pi pi-fw pi-trash',
                    routerLink: ['/portal/pages/material/wastage'],
                    permRequired: ['MATERIAL_VIEW', 'MATERIAL_MANAGE']
                }
            ]
        },

        // ── Logistics ─────────────────────────────────────────────────────
        {
            label: 'Logistics',
            featureCode: 'MODULE_LOGISTICS',
            items: [
                {
                    label: 'Deliveries',
                    icon: 'pi pi-fw pi-truck',
                    items: [
                        { label: 'New Delivery', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/logistics/deliveries/create'],
                          permRequired: ['DELIVERY_CREATE'] },
                        { label: 'All Deliveries', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/logistics/deliveries'],
                          permRequired: ['DELIVERY_VIEW'] },
                        // The pack station is reached from a delivery — it needs one — so only
                        // picking earns a menu entry of its own: a picker starts from the queue.
                        { label: 'Picking', icon: 'pi pi-fw pi-list-check',
                          routerLink: ['/portal/pages/logistics/picking'],
                          featureCode: 'FEATURE_PICK_LISTS',   // A37 §1.3
                          permRequired: ['PICKING'] }
                    ]
                },
                // Tracking what is out on the road. Same codes as each route's guard.
                {
                    label: 'Tracking',
                    icon: 'pi pi-fw pi-map',
                    // Not gated by FEATURE_SHIPMENT_TRACKING: that sub-feature guards consignments and tracking links
                    // (no menu entry of their own), not exceptions, POD or carrier scorecards (A37 §1.3).
                    items: [
                        { label: 'Exception Queue', icon: 'pi pi-fw pi-exclamation-triangle',
                          routerLink: ['/portal/pages/logistics/exceptions'],
                          permRequired: ['DELIVERY_VIEW'] },
                        { label: 'Proof of Delivery', icon: 'pi pi-fw pi-check-circle',
                          routerLink: ['/portal/pages/logistics/proof-of-delivery'],
                          permRequired: ['DELIVERY_VIEW'] },
                        { label: 'Carrier Scorecard', icon: 'pi pi-fw pi-star',
                          routerLink: ['/portal/pages/logistics/carrier-scorecard'],
                          permRequired: ['DELIVERY_VIEW'] }
                    ]
                },
                {
                    label: 'Carriers',
                    icon: 'pi pi-fw pi-car',
                    items: [
                        { label: 'New Carrier', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/logistics/carriers/create'],
                          permRequired: ['DELIVERY_TRACK'] },
                        { label: 'All Carriers', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/logistics/carriers'],
                          permRequired: ['DELIVERY_TRACK'] },
                        { label: 'Shipping Rules', icon: 'pi pi-fw pi-sliders-h',
                          routerLink: ['/portal/pages/logistics/shipping-rules'],
                          permRequired: ['SHIPPING_RULE_MANAGE'] }
                    ]
                },
                // What carriers bill us and the cash they hold for us. Same codes as each route's guard.
                {
                    label: 'Freight Settlement',
                    icon: 'pi pi-fw pi-money-bill',
                    items: [
                        { label: 'Carrier Invoices', icon: 'pi pi-fw pi-file',
                          routerLink: ['/portal/pages/logistics/settlement/carrier-invoices'],
                          permRequired: ['FREIGHT_INVOICE_VIEW'] },
                        { label: 'Match Queue', icon: 'pi pi-fw pi-link',
                          routerLink: ['/portal/pages/logistics/settlement/match-queue'],
                          permRequired: ['FREIGHT_INVOICE_VIEW'] },
                        { label: 'COD Reconciliation', icon: 'pi pi-fw pi-wallet',
                          routerLink: ['/portal/pages/logistics/settlement/cod'],
                          permRequired: ['FREIGHT_INVOICE_VIEW'] },
                        { label: 'Freight Accruals', icon: 'pi pi-fw pi-calculator',
                          routerLink: ['/portal/pages/logistics/settlement/freight-accruals'],
                          permRequired: ['SHIPMENT_RATE_VIEW'] }
                    ]
                },
                // The old shipments table, read-only. New movements are deliveries (above).
                { label: 'Shipments (Legacy)', icon: 'pi pi-fw pi-history',
                  routerLink: ['/portal/pages/logistics/shipments'],
                  permRequired: ['DELIVERY_TRACK'] }
            ]
        },

        // ── Finance ───────────────────────────────────────────────────────
        // The ledgers are under Reports → Finance.
        {
            label: 'Finance',
            featureCode: 'MODULE_FINANCE',
            items: [
                {
                    label: 'Invoices',
                    anyFeature: AP_SOURCES,
                    icon: 'pi pi-fw pi-file-invoice',
                    items: [
                        { label: 'New Invoice', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/finance/invoices/create'],
                          permRequired: ['INVOICE_PROCESS'] },
                        { label: 'All Invoices', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/finance/invoices'],
                          permRequired: ['INVOICE_VIEW'] }
                    ]
                },
                {
                    label: 'Payments',
                    anyFeature: AP_SOURCES,
                    icon: 'pi pi-fw pi-credit-card',
                    items: [
                        { label: 'Record Payment', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/finance/payments/create'],
                          permRequired: ['PAYMENT_PROCESS'] },
                        // Legacy payment history is reached from All Payments (and old invoices), not the menu.
                        { label: 'All Payments', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/finance/payments'],
                          permRequired: ['PAYMENT_VIEW', 'PAYMENT_PROCESS'] }
                    ]
                },

                // ── Receivables (Addendum 29): what customers are billed and what they pay ──
                {
                    label: 'Sales Invoices',
                    anyFeature: AR_SOURCES,
                    icon: 'pi pi-fw pi-file',
                    routerLink: ['/portal/pages/finance/sales-invoices'],
                    permRequired: ['SALES_INVOICE_VIEW', 'SALES_INVOICE_MANAGE']
                },
                {
                    label: 'New Service Invoice',
                    anyFeature: AR_SOURCES,
                    icon: 'pi pi-fw pi-file-plus',
                    routerLink: ['/portal/pages/finance/sales-invoices/service/new'],
                    permRequired: ['SALES_INVOICE_MANAGE']
                },
                {
                    label: 'Customer Payments',
                    anyFeature: AR_SOURCES,
                    icon: 'pi pi-fw pi-wallet',
                    items: [
                        { label: 'Record Payment', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/finance/customer-payments/new'],
                          permRequired: ['CUSTOMER_PAYMENT_RECORD'] },
                        { label: 'All Customer Payments', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/finance/customer-payments'],
                          permRequired: ['CUSTOMER_PAYMENT_VIEW', 'CUSTOMER_PAYMENT_RECORD'] }
                    ]
                },

                // ── A48 D-18 — AR & AP sub-ledgers. Every entry carries its route's own D-14 gate (same lists as the routes).
                {
                    label: 'Receivables (AR)',
                    anyFeature: AR_SOURCES,
                    icon: 'pi pi-fw pi-arrow-down-left',
                    items: [
                        { label: 'AR Dashboard', icon: 'pi pi-fw pi-chart-bar', routerLink: ['/portal/pages/finance/ar'], permRequired: AR_READ },
                        { label: 'Credit Control', icon: 'pi pi-fw pi-shield', routerLink: ['/portal/pages/finance/ar/credit'], permRequired: CREDIT_READ },
                        { label: 'Customer Statements', icon: 'pi pi-fw pi-file', routerLink: ['/portal/pages/finance/ar/statements'], permRequired: STATEMENT_READ },
                        { label: 'Credit Memos', icon: 'pi pi-fw pi-minus-circle', routerLink: ['/portal/pages/finance/ar/credit-memos'], permRequired: CREDIT_MEMO_READ },
                        { label: 'Dunning Runs', icon: 'pi pi-fw pi-bell', routerLink: ['/portal/pages/finance/ar/dunning/runs'], permRequired: DUNNING_RUN_READ },
                        { label: 'Dunning Procedures', icon: 'pi pi-fw pi-cog', routerLink: ['/portal/pages/finance/ar/dunning/procedures'], permRequired: DUNNING_PROCEDURE_READ }
                    ]
                },
                {
                    label: 'Payables (AP)',
                    anyFeature: AP_SOURCES,
                    icon: 'pi pi-fw pi-arrow-up-right',
                    items: [
                        { label: 'AP Dashboard', icon: 'pi pi-fw pi-chart-bar', routerLink: ['/portal/pages/finance/ap'], permRequired: AP_READ },
                        { label: 'Invoice Matching', icon: 'pi pi-fw pi-check-square', routerLink: ['/portal/pages/finance/ap/matching'], permRequired: MATCH_READ },
                        { label: 'Payment Schedules', icon: 'pi pi-fw pi-calendar', routerLink: ['/portal/pages/finance/ap/payment-schedules'], permRequired: SCHEDULE_READ },
                        { label: 'Payment Runs', icon: 'pi pi-fw pi-send', routerLink: ['/portal/pages/finance/ap/payment-runs'], permRequired: PAYMENT_RUN_READ },
                        { label: 'Vendor Statements', icon: 'pi pi-fw pi-file', routerLink: ['/portal/pages/finance/ap/vendor-statement'], permRequired: VENDOR_STATEMENT_READ },
                        { label: 'Debit Memos', icon: 'pi pi-fw pi-minus-circle', routerLink: ['/portal/pages/finance/ap/debit-memos'], permRequired: DEBIT_MEMO_READ }
                    ]
                },
                // Credit control mode, tolerance rules, early-payment terms (one page for both sides).
                { label: 'AR & AP Settings', icon: 'pi pi-fw pi-sliders-h', anyFeature: [...AR_SOURCES, ...AP_SOURCES], routerLink: ['/portal/pages/finance/ap/settings'], permRequired: ARAP_SETTINGS_READ },

                // ── General Ledger (Addendum 42 D-26) — same codes as the routes. The first entry reads "Set up general
                // ledger" (→ the wizard) until setup is Complete; see withGlState().
                // A47 D-20 — the journal-engine pages joined the group; since their codes (D-15) can be held without an A42
                // code, the group opens for any GL code and every entry carries its route's own gate (D-FE-1).
                {
                    label: 'General Ledger',
                    icon: 'pi pi-fw pi-book',
                    featureCode: 'FEATURE_GENERAL_LEDGER',
                    permRequired: [...GL_READ_PERMS, ...GL_JOURNAL_MENU_PERMS, ...GL_RECONCILE_PERMS, 'GL_REPORTS_VIEW', ...GL_PERIOD_CLOSE_PERMS],
                    items: [
                        // alsoRequired, not permRequired: the dashboard's route also waits for setup (glSetupCompleteGuard).
                        { id: GL_DASHBOARD_ID, label: 'Dashboard', icon: 'pi pi-fw pi-chart-bar',
                          routerLink: ['/portal/pages/finance/gl'], alsoRequired: GL_READ_PERMS },
                        { label: 'Chart of Accounts', icon: 'pi pi-fw pi-sitemap',
                          routerLink: ['/portal/pages/finance/gl/accounts'], permRequired: GL_READ_PERMS },
                        { label: 'Journal Entries', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/finance/gl/journal-entries'], permRequired: GL_JOURNAL_MENU_PERMS },
                        { label: 'Journal Types', icon: 'pi pi-fw pi-tags',
                          routerLink: ['/portal/pages/finance/gl/journal-types'], permRequired: GL_JOURNAL_MENU_PERMS },
                        { label: 'Reconciliation', icon: 'pi pi-fw pi-link',
                          routerLink: ['/portal/pages/finance/gl/reconciliation'], permRequired: GL_RECONCILE_PERMS },
                        { label: 'Trial Balance', icon: 'pi pi-fw pi-table',
                          routerLink: ['/portal/pages/finance/gl/trial-balance'], permRequired: ['GL_REPORTS_VIEW'] },
                        { label: 'Period Close', icon: 'pi pi-fw pi-lock',
                          routerLink: ['/portal/pages/finance/gl/period-close'], permRequired: GL_PERIOD_CLOSE_PERMS },
                        { label: 'Fiscal Years', icon: 'pi pi-fw pi-calendar',
                          routerLink: ['/portal/pages/finance/gl/fiscal-years'], permRequired: GL_READ_PERMS },
                        { label: 'Defaults', icon: 'pi pi-fw pi-sliders-h',
                          routerLink: ['/portal/pages/finance/gl/defaults'], permRequired: GL_READ_PERMS },
                        { label: 'Opening Balances', icon: 'pi pi-fw pi-book',
                          routerLink: ['/portal/pages/finance/gl/opening-balances'], permRequired: GL_READ_PERMS },
                        { label: 'Integrations', icon: 'pi pi-fw pi-share-alt',
                          routerLink: ['/portal/pages/finance/gl/integrations'], permRequired: GL_READ_PERMS },
                        // A44 D-30 — internal GL switches + the posting log across targets (same codes as its route).
                        { label: 'Posting', icon: 'pi pi-fw pi-send',
                          routerLink: ['/portal/pages/finance/gl/posting'], permRequired: [...GL_READ_PERMS, 'INTEGRATION_VIEW', 'INTEGRATION_MANAGE'] },
                        { label: 'Setup Status', icon: 'pi pi-fw pi-list-check',
                          routerLink: ['/portal/pages/finance/gl/setup-status'], permRequired: GL_READ_PERMS }
                    ]
                }
            ]
        },

        // ── HR & Payroll (Addendum 49) ──────────────────────────────────────
        // Built from one table with the routes (hrm.nav.ts): MODULE_HRM on the group, the sub-feature and permission on each entry.
        hrmMenuGroup(),

        // ── Reports & Analytics ───────────────────────────────────────────
        // Every report and ledger, in the same order as the groups above. No group-level gate: each
        // item carries the feature and permission gates it had where it came from, so moving it here
        // changed nobody's access (Reports' own items keep MODULE_REPORTS; a ledger moved from Finance
        // keeps MODULE_FINANCE, and so on).
        {
            label: 'Reports & Analytics',
            items: [
                {
                    label: 'Sales',
                    icon: 'pi pi-fw pi-shopping-bag',
                    items: [
                        { label: 'Sales Reports', icon: 'pi pi-fw pi-chart-bar',
                          routerLink: ['/portal/pages/reports/sales-reports'],
                          featureCode: 'MODULE_REPORTS',
                          permRequired: ['REPORT_VIEW', 'REPORT_EXPORT'] }
                    ]
                },
                {
                    label: 'Manufacturing',
                    icon: 'pi pi-fw pi-cog',
                    items: [
                        { label: 'Manufacturing Reports', icon: 'pi pi-fw pi-chart-line',
                          routerLink: ['/portal/pages/reports/manufacturing'],
                          featureCode: 'MODULE_MANUFACTURING',
                          permRequired: ['PROD_LEDGER_VIEW'] }
                    ]
                },
                {
                    label: 'Procurement',
                    icon: 'pi pi-fw pi-shopping-cart',
                    items: [
                        { label: 'Supplier Performance', icon: 'pi pi-fw pi-star',
                          routerLink: ['/portal/pages/reports/supplier-performance'],
                          featureCode: 'MODULE_REPORTS',
                          permRequired: ['REPORT_VIEW', 'REPORT_EXPORT'] },
                        { label: 'PO Summary & Spend', icon: 'pi pi-fw pi-chart-pie',
                          routerLink: ['/portal/pages/reports/po-reports'],
                          featureCode: 'MODULE_REPORTS',
                          permRequired: ['REPORT_VIEW', 'REPORT_EXPORT'] },
                        // Everything waiting organization-wide — "My Inbox" (Home) is your own tasks.
                        { label: 'Approval Backlog (All)', icon: 'pi pi-fw pi-clock',
                          routerLink: ['/portal/pages/reports/pending-approvals'],
                          featureCode: 'MODULE_REPORTS',
                          permRequired: ['REPORT_VIEW', 'REPORT_EXPORT'] }
                    ]
                },
                {
                    label: 'Inventory & Warehouse',
                    icon: 'pi pi-fw pi-box',
                    items: [
                        { label: 'Stock Levels & Valuation', icon: 'pi pi-fw pi-database',
                          routerLink: ['/portal/pages/reports/inventory-reports'],
                          featureCode: 'MODULE_REPORTS',
                          permRequired: ['REPORT_VIEW', 'REPORT_EXPORT'] },
                        // Was under Reports → Material Reports, which needed MODULE_MIR and a report permission
                        // on top of its own; it keeps both.
                        { label: 'Stock Movement / Ledger', icon: 'pi pi-fw pi-database',
                          routerLink: ['/portal/pages/reports/stock-reports'],
                          featureCode: ['MODULE_REPORTS', 'MODULE_MIR'],
                          permRequired: ['INVENTORY_VIEW', 'REPORT_VIEW'],
                          alsoRequired: REPORT_PERMS },
                        { label: 'Master Product Ledger', icon: 'pi pi-fw pi-sitemap',
                          routerLink: ['/portal/pages/inventory/master-product-ledger'],
                          featureCode: 'FEATURE_MASTER_LEDGERS',
                          permRequired: ['INVENTORY_VIEW', 'STOCK_MANAGE'] },
                        { label: 'GRN Variance', icon: 'pi pi-fw pi-exchange',
                          routerLink: ['/portal/pages/reports/grn-variance'],
                          featureCode: 'MODULE_REPORTS',
                          permRequired: ['REPORT_VIEW', 'REPORT_EXPORT'] }
                    ]
                },
                {
                    label: 'Material',
                    icon: 'pi pi-fw pi-box',
                    items: [
                        { label: 'Issue Register', icon: 'pi pi-fw pi-file-edit',
                          routerLink: ['/portal/pages/reports/material-issue-register'],
                          featureCode: ['MODULE_REPORTS', 'MODULE_MIR'],
                          permRequired: ['REPORT_VIEW'] },
                        // Line by line per issue request — the totals are Consumption (Summary), below.
                        { label: 'Consumption (Detail)', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/material/consumption-register'],
                          featureCode: 'MODULE_MIR',
                          permRequired: ['MATERIAL_VIEW', 'MATERIAL_MANAGE'] },
                        { label: 'Consumption (Summary)', icon: 'pi pi-fw pi-chart-bar',
                          routerLink: ['/portal/pages/reports/material-consumption-reports'],
                          featureCode: ['MODULE_REPORTS', 'MODULE_MIR'],
                          permRequired: ['REPORT_VIEW'] },
                        { label: 'Returns / Wastage / Reserved', icon: 'pi pi-fw pi-exclamation-triangle',
                          routerLink: ['/portal/pages/reports/material-ops-reports'],
                          featureCode: ['MODULE_REPORTS', 'MODULE_MIR'],
                          permRequired: ['REPORT_VIEW'] },
                        { label: 'Batch / Serial Trace', icon: 'pi pi-fw pi-search',
                          routerLink: ['/portal/pages/material/batch-serial/trace'],
                          featureCode: 'MODULE_MIR',
                          permRequired: ['MATERIAL_VIEW', 'MATERIAL_MANAGE'] },
                        { label: 'Department Cost Ledger', icon: 'pi pi-fw pi-wallet',
                          routerLink: ['/portal/pages/material/cost-ledger/departments'],
                          featureCode: 'MODULE_MIR',
                          permRequired: ['MATERIAL_VIEW', 'MATERIAL_MANAGE'] }
                    ]
                },
                {
                    label: 'Finance',
                    icon: 'pi pi-fw pi-wallet',
                    items: [
                        { label: 'Invoice Aging & Payments', icon: 'pi pi-fw pi-file-invoice',
                          routerLink: ['/portal/pages/reports/finance-reports'],
                          featureCode: 'MODULE_REPORTS',
                          permRequired: ['REPORT_VIEW', 'REPORT_EXPORT'] },
                        { label: 'Master Payables Ledger', icon: 'pi pi-fw pi-book',
                          routerLink: ['/portal/pages/finance/master-ledger'],
                          featureCode: ['MODULE_FINANCE', 'FEATURE_MASTER_LEDGERS'],
                          permRequired: ['PAYMENT_VIEW', 'INVOICE_VIEW'] },
                        { label: 'Customer Ledger', icon: 'pi pi-fw pi-book',
                          routerLink: ['/portal/pages/finance/customer-ledger'],
                          featureCode: 'MODULE_FINANCE',
                          permRequired: ['CUSTOMER_LEDGER_VIEW'] },
                        // A35-E-06 — realized / unrealized exchange differences; same codes as the route (contract §7.1).
                        { label: 'Exchange Differences', icon: 'pi pi-fw pi-sort-alt',
                          routerLink: ['/portal/pages/finance/exchange-differences'],
                          featureCode: 'MODULE_FINANCE',
                          permRequired: ['INVOICE_VIEW', 'SALES_INVOICE_VIEW', 'CUSTOMER_PAYMENT_VIEW', 'PAYMENT_VIEW', 'EXCHANGE_REVALUATION_RUN'] }
                    ]
                },
                {
                    label: 'Audit & Compliance',
                    icon: 'pi pi-fw pi-shield',
                    items: [
                        { label: 'Audit Trail', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/reports/audit-trail'],
                          featureCode: ['MODULE_REPORTS', 'SCREEN_AUDIT_LOG'],
                          permRequired: ['AUDIT_LOG_VIEW', 'REPORT_VIEW'] },
                        { label: 'User Activity', icon: 'pi pi-fw pi-users',
                          routerLink: ['/portal/pages/reports/user-activity'],
                          featureCode: ['MODULE_REPORTS', 'SCREEN_AUDIT_LOG'],
                          permRequired: ['AUDIT_LOG_VIEW', 'REPORT_VIEW'] }
                    ]
                }
            ]
        },

        // ── Administration ────────────────────────────────────────────────
        {
            label: 'Administration',
            items: [
                {
                    label: 'Users & Access',
                    icon: 'pi pi-fw pi-users',
                    items: [
                        { label: 'Users', icon: 'pi pi-fw pi-user',
                          routerLink: ['/portal/pages/users'],
                          featureCode: 'SCREEN_USER_MANAGEMENT',
                          permRequired: ['USER_MANAGE'] },
                        { label: 'Roles', icon: 'pi pi-fw pi-shield',
                          routerLink: ['/portal/pages/admin/roles'],
                          featureCode: 'SCREEN_ROLE_MANAGEMENT',
                          permRequired: ['USER_MANAGE'] }
                    ]
                },
                {
                    label: 'Master Data',
                    icon: 'pi pi-fw pi-database',
                    featureCode: 'MODULE_MASTER_DATA',
                    items: [
                        { label: 'Countries', icon: 'pi pi-fw pi-globe',
                          routerLink: ['/portal/pages/countries'],
                          permRequired: ['SYSTEM_CONFIGURE', 'LOCATION_MANAGE'] },
                        { label: 'Cities', icon: 'pi pi-fw pi-map-marker',
                          routerLink: ['/portal/pages/cities/cities-list'],
                          permRequired: ['SYSTEM_CONFIGURE', 'LOCATION_MANAGE'] },
                        // The global ISO currency catalog. The organization's own currencies (formatting, active)
                        // are Settings → Finance Setup → Currencies (A35).
                        { label: 'Currency Catalog', icon: 'pi pi-fw pi-dollar',
                          routerLink: ['/portal/pages/currencies'],
                          permRequired: ['SYSTEM_CONFIGURE'] },
                        { label: 'Payment Terms', icon: 'pi pi-fw pi-calendar',
                          routerLink: ['/portal/pages/payment-terms'],
                          permRequired: ['SYSTEM_CONFIGURE'] }
                    ]
                },
                // Grouped by what they configure. The sub-groups carry no gates of their own.
                {
                    label: 'Settings',
                    icon: 'pi pi-fw pi-cog',
                    items: [
                        // A50 D-29 — Settings › Organization (one shared definition: pages/onboarding/onboarding.nav.ts).
                        organizationSettingsGroup(),
                        {
                            label: 'Sales & Fulfilment',
                            icon: 'pi pi-fw pi-shopping-bag',
                            items: [
                                { label: 'Sale Order Settings', icon: 'pi pi-fw pi-sliders-h',
                                  routerLink: ['/portal/pages/sale-order-settings'],
                                  featureCode: 'MODULE_DEMAND',
                                  permRequired: ['SALE_ORDER_CONFIG_READ'] },
                                // A33 — same codes as the route; api/fulfillment-routes needs MODULE_LOGISTICS.
                                { label: 'Fulfillment Routes', icon: 'pi pi-fw pi-directions',
                                  routerLink: ['/portal/pages/logistics/fulfillment-routes'],
                                  featureCode: 'MODULE_LOGISTICS',
                                  permRequired: ['FULFILLMENT_ROUTE_VIEW', 'FULFILLMENT_ROUTE_MANAGE'] },
                                // A34-PB-08 — same codes as the route; api/lead-time/* needs MODULE_INVENTORY.
                                { label: 'Lead Time Defaults', icon: 'pi pi-fw pi-clock',
                                  routerLink: ['/portal/pages/lead-time-defaults'],
                                  featureCode: 'MODULE_INVENTORY',
                                  permRequired: ['LEAD_TIME_DEFAULTS_MANAGE', 'INVENTORY_VIEW'] },
                                // A32 C5 — why inquiry/quotation lines are declined; same code as the route.
                                { label: 'Rejection Reasons', icon: 'pi pi-fw pi-ban',
                                  routerLink: ['/portal/pages/sales/rejection-reasons'],
                                  featureCode: 'MODULE_DEMAND',
                                  permRequired: ['SALE_REJECTION_REASON_MANAGE'] },
                                // A41 — lead sources, pipeline stages, sales teams, public lead API keys; same code as the route.
                                { label: 'Lead Management Settings', icon: 'pi pi-fw pi-comments',
                                  routerLink: ['/portal/pages/crm/settings'],
                                  featureCode: 'MODULE_CRM',
                                  permRequired: ['CRM_ADMIN'] }
                            ]
                        },
                        {
                            label: 'Finance Setup',
                            icon: 'pi pi-fw pi-wallet',
                            items: [
                                // Any one of these, as the routes: FINANCE_SETUP_MANAGE maintains them; INVOICE_VIEW
                                // opens them read-only for finance viewers. The server gates every write on MANAGE.
                                { label: 'Tax Codes', icon: 'pi pi-fw pi-percentage',
                                  routerLink: ['/portal/pages/finance-setup/tax-codes'],
                                  featureCode: 'MODULE_FINANCE',
                                  permRequired: ['FINANCE_SETUP_MANAGE', 'INVOICE_VIEW'] },
                                // A35 — same codes as the routes (the *_VIEW codes every role holds would put these in
                                // everyone's menu; the MANAGE code, finance setup and finance viewers open them).
                                { label: 'Currencies', icon: 'pi pi-fw pi-dollar',
                                  routerLink: ['/portal/pages/finance-setup/currencies'],
                                  featureCode: 'MODULE_FINANCE',
                                  permRequired: ['CURRENCY_MANAGE', 'FINANCE_SETUP_MANAGE', 'INVOICE_VIEW'] },
                                { label: 'Exchange Rates', icon: 'pi pi-fw pi-arrow-right-arrow-left',
                                  routerLink: ['/portal/pages/finance-setup/exchange-rates'],
                                  featureCode: 'MODULE_FINANCE',
                                  permRequired: ['CURRENCY_RATE_MANAGE', 'FINANCE_SETUP_MANAGE', 'INVOICE_VIEW'] },
                                { label: 'Currency Configuration', icon: 'pi pi-fw pi-globe',
                                  routerLink: ['/portal/pages/finance-setup/currency-configuration'],
                                  featureCode: 'MODULE_FINANCE',
                                  permRequired: ['ORG_CURRENCY_SETTINGS_MANAGE', 'FINANCE_SETUP_MANAGE', 'INVOICE_VIEW'] }
                            ]
                        },
                        {
                            label: 'Documents',
                            icon: 'pi pi-fw pi-file',
                            items: [
                                { label: 'Purchase Order Templates', icon: 'pi pi-fw pi-file-edit',
                                  routerLink: ['/portal/pages/po-document-template'],
                                  featureCode: 'SCREEN_PO_DOCUMENT_TEMPLATE',
                                  permRequired: ['PO_TEMPLATE_MANAGE'] }
                            ]
                        },
                        {
                            label: 'System',
                            icon: 'pi pi-fw pi-server',
                            items: [
                                { label: 'Lookup Types', icon: 'pi pi-fw pi-tags',
                                  routerLink: ['/portal/pages/lookup-types/lookup-types-list'],
                                  featureCode: 'MODULE_MASTER_DATA',
                                  permRequired: ['SYSTEM_CONFIGURE'] },
                                { label: 'Lookup Values', icon: 'pi pi-fw pi-tag',
                                  routerLink: ['/portal/pages/lookup-values/lookup-values-list'],
                                  featureCode: 'MODULE_MASTER_DATA',
                                  permRequired: ['SYSTEM_CONFIGURE'] },
                                { label: 'Portal Settings', icon: 'pi pi-fw pi-link',
                                  routerLink: ['/portal/pages/portal-settings'],
                                  permRequired: ['SYSTEM_CONFIGURE'] },
                                // A37 — the organization's modules (org admin switches licensed modules on/off).
                                { label: 'Modules', icon: 'pi pi-fw pi-th-large',
                                  routerLink: ['/portal/pages/settings/modules'],
                                  permRequired: ['MODULES_VIEW', 'MODULES_MANAGE'] },
                                // A40 — upload / map / validate / import master data and opening balances; same code as the route.
                                { label: 'Data Import', icon: 'pi pi-fw pi-file-import',
                                  routerLink: ['/portal/pages/settings/import'],
                                  featureCode: 'MODULE_DATA_IMPORT',
                                  permRequired: ['IMPORT_PROFILE_VIEW'] }
                            ]
                        },
                        {
                            label: 'Integrations',
                            icon: 'pi pi-fw pi-sync',
                            items: [
                                { label: 'QuickBooks Integration', icon: 'pi pi-fw pi-sync',
                                  routerLink: ['/portal/pages/integrations/quickbooks'],
                                  featureCode: 'MODULE_INTEGRATION',
                                  permRequired: ['INTEGRATION_VIEW'] },
                                // A49 task 331 — the cost center → Class map, beside the QuickBooks page. Same route and codes as its HR Settings entry.
                                { label: 'Cost Center Mapping', icon: 'pi pi-fw pi-arrow-right-arrow-left',
                                  routerLink: [`${HRM_ROUTE}/settings/cost-center-mapping`],
                                  featureCode: ['MODULE_INTEGRATION', 'MODULE_HRM'],
                                  permRequired: ['INTEGRATION_VIEW', 'HRM_ACCOUNT_MAPPING_VIEW'] },
                                // A44 D-34 — the QuickBooks page opened on its Logs tab.
                                { label: 'QuickBooks Logs', icon: 'pi pi-fw pi-history',
                                  routerLink: ['/portal/pages/integrations/quickbooks'], queryParams: { tab: 'logs' },
                                  featureCode: 'MODULE_INTEGRATION',
                                  permRequired: ['INTEGRATION_VIEW'] },
                                // A44 D-80 — the same posting page, for organizations with QuickBooks but no general
                                // ledger (the Finance › General Ledger group is hidden for them).
                                { label: 'Posting Log', icon: 'pi pi-fw pi-send',
                                  routerLink: ['/portal/pages/finance/gl/posting'],
                                  featureCode: 'MODULE_INTEGRATION',
                                  permRequired: ['INTEGRATION_VIEW', 'INTEGRATION_MANAGE', 'GL_VIEW', 'GL_ACCOUNT_MANAGE', 'GL_SETUP_MANAGE'] }
                            ]
                        }
                    ]
                },
                {
                    label: 'Workflow Engine',
                    icon: 'pi pi-fw pi-sitemap',
                    featureCode: 'SCREEN_WORKFLOW_CONFIG',
                    items: [
                        { label: 'Workflow Definitions', icon: 'pi pi-fw pi-list',
                          routerLink: ['/portal/pages/workflow-admin/workflows'],
                          permRequired: ['WORKFLOW_ADMIN'] },
                        { label: 'New Workflow', icon: 'pi pi-fw pi-plus',
                          routerLink: ['/portal/pages/workflow-admin/workflows/new'],
                          permRequired: ['WORKFLOW_ADMIN'] }
                    ]
                }
            ]
        },

        // ── Super Admin only — outside org scope. Three sidebar groups: Organization, Master data, Features/Plans. ──
        {
            label: 'Organization',
            superAdminOnly: true,
            items: [
                { label: 'Organizations', icon: 'pi pi-fw pi-sitemap',
                  routerLink: ['/portal/pages/organizations'] },
                // A50 — the setup wizard's master defaults (country x industry x category).
                { label: 'Setup Defaults', icon: 'pi pi-fw pi-clone',
                  routerLink: ['/portal/pages/system/setup-defaults'] }
            ]
        },
        {
            label: 'Master data',
            superAdminOnly: true,
            items: [
                // A51 P1 — the country and industry masters a new organization is created from.
                { label: 'Countries', icon: 'pi pi-fw pi-globe',
                  routerLink: ['/portal/pages/system/countries'] },
                { label: 'Industries', icon: 'pi pi-fw pi-briefcase',
                  routerLink: ['/portal/pages/system/industries'] },
                // A51 — the standard products organizations can copy.
                { label: 'Product Catalog', icon: 'pi pi-fw pi-book',
                  items: [
                      { label: 'Dashboard', icon: 'pi pi-fw pi-chart-bar',
                        routerLink: ['/portal/pages/system/product-catalog'] },
                      { label: 'Categories', icon: 'pi pi-fw pi-tags',
                        routerLink: ['/portal/pages/system/product-catalog/categories'] },
                      { label: 'Products', icon: 'pi pi-fw pi-box',
                        routerLink: ['/portal/pages/system/product-catalog/products'] },
                      { label: 'Suggestions', icon: 'pi pi-fw pi-inbox',
                        routerLink: ['/portal/pages/system/product-catalog/suggestions'] }
                  ] }
            ]
        },
        {
            label: 'Features',
            superAdminOnly: true,
            items: [
                // A51 P2 - the platform feature catalog (status / visibility). Plans are no longer managed here: tenants are
                // created without a plan and pick their features directly.
                { label: 'Features', icon: 'pi pi-fw pi-th-large',
                  routerLink: ['/portal/pages/system/features'] }
            ]
        }    ];

    private readonly fullMenu: NavItem[] = AppMenu.FULL_MENU;

    readonly model = computed<NavItem[]>(() => {
        const tenant = this.tenantService.tenant();
        // A37 — re-evaluate whenever the enabled modules are reloaded (Settings › Modules, a module 403).
        this.moduleService?.version();
        // Nothing renders until GET /api/tenant/current resolves — avoids a flash of the wrong
        // (fully-open or fully-closed) sidebar while it's in flight.
        if (!tenant) return [];

        // The platform super admin manages tenants only (organizations, their features, platform settings); the
        // organization menus belong to the organizations' own users, so they are not shown here.
        const menu = tenant.isSuperAdmin ? this.fullMenu.filter(item => item.superAdminOnly) : this.fullMenu;

        const visible = this.withGlState(this.filterItems(menu, {
            isSuperAdmin: tenant.isSuperAdmin,
            states: new Map((tenant.featureStates ?? []).map(s => [s.code, s] as const))
        }));
        // What may be seen is settled above; an industry's layout only orders and names it.
        const layout = tenant.isSuperAdmin ? null : industryLayout(tenant.enabledFeatureCodes);
        return layout ? arrangeMenu(visible, layout, this.labels?.language()) : visible;
    });

    /**
     * A42 — while GL setup is not Complete, the General Ledger group's first entry is "Set up general ledger" (→ the wizard).
     * The status is read once when the group is visible (and refreshed by every GL page that reads it); unknown ⇒ "Dashboard".
     */
    private withGlState(items: NavItem[]): NavItem[] {
        const state = this.accounting?.setupState();
        let visible = false;
        const walk = (list: NavItem[]): NavItem[] => list.map(item => {
            if (item.id === GL_DASHBOARD_ID) {
                visible = true;
                if (state && state.status !== 'Complete') {
                    return { ...item, label: 'Set up general ledger', icon: 'pi pi-fw pi-cog', routerLink: ['/portal/pages/finance/gl/setup'] };
                }
                return item;
            }
            return item.items?.length ? { ...item, items: walk(item.items) } : item;
        });
        const result = walk(items);
        if (visible && !state) this.accounting?.ensureSetupState();
        return result;
    }

    /**
     * A51 P4 - the verdict of the feature gates of one item. 'show': every feature usable. 'comingSoon': the only thing missing
     * is features that are visible, ComingSoon and in the org's plan (rendered greyed with a badge). 'hide': anything else -
     * hidden by the super admin, not in the plan, not licensed, switched off. The server's featureStates are optional, so an
     * older API (or a test double without them) behaves exactly as before: usable or hidden.
     */
    private featureVerdict(features: string[], states: ReadonlyMap<string, FeatureState>): 'show' | 'hide' | 'comingSoon' {
        let comingSoon = false;
        for (const code of features) {
            if (this.tenantService.hasFeature(code)) continue;
            const state = states.get(code);
            if (state && state.isVisible && state.status === 'ComingSoon' && state.includedInPlan) { comingSoon = true; continue; }
            return 'hide';
        }
        return comingSoon ? 'comingSoon' : 'show';
    }

    private filterItems(items: NavItem[], ctx: { isSuperAdmin: boolean; states?: ReadonlyMap<string, FeatureState>; ignoreFeatures?: boolean }): NavItem[] {
        const result: NavItem[] = [];
        for (const item of items) {
            if (item.separator) { result.push(item); continue; }
            let comingSoon = false;

            // Super Admin sees only the superAdminOnly System Administration group (model() drops the rest
            // before this runs). Everyone else never sees that group.
            if (item.superAdminOnly) {
                if (!ctx.isSuperAdmin) continue;
            } else if (!ctx.isSuperAdmin) {
                const features = item.featureCode === undefined ? [] : ([] as string[]).concat(item.featureCode);
                const verdict = ctx.ignoreFeatures ? 'show' : this.featureVerdict(features, ctx.states ?? new Map());
                if (verdict === 'hide') continue;
                comingSoon = verdict === 'comingSoon';
                if (item.anyFeature && !item.anyFeature.some(code => this.tenantService.hasFeature(code))) continue;

                // Org Admin is a real permission holder like anyone else now (USER_MANAGE,
                // PO_TEMPLATE_MANAGE by default) — no special-case bypass. Menu visibility must
                // match what the route guard and backend actually allow, or the menu lies.
                if (item.permRequired?.length && !this.authService.hasAnyPermission(...item.permRequired)) {
                    continue;
                }
                if (item.alsoRequired?.length && !this.authService.hasAnyPermission(...item.alsoRequired)) {
                    continue;
                }
            }

            if (comingSoon) {
                // A51 P4 - visible but not usable yet: no link, no children, a badge; the click is swallowed (AppMenuitem).
                // A group is shown only when the user could open at least one of its entries (permissions), as it would if the feature were on.
                if (item.items?.length && this.filterItems(item.items, { ...ctx, ignoreFeatures: true }).length === 0) continue;
                const { items: _children, routerLink: _link, queryParams: _query, ...rest } = item;
                result.push({ ...rest, disabled: true, badge: 'Coming Soon', styleClass: 'menuitem-coming-soon', comingSoon: true });
                continue;
            }

            if (item.items?.length) {
                const filtered = this.filterItems(item.items, ctx);
                if (filtered.length === 0) continue;  // hide parent with no visible children
                result.push({ ...item, items: filtered });
            } else {
                result.push(item);
            }
        }
        return result;
    }
}
