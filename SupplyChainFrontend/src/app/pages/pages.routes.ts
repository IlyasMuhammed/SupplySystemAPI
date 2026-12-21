import { Routes } from '@angular/router';
import { ModulesComponent } from './settings/modules/modules.component';
import { ImportDashboardComponent } from './settings/import/import-dashboard/import-dashboard.component';
import { ImportWizardComponent } from './settings/import/import-wizard/import-wizard.component';
import { ImportMigrationComponent } from './settings/import/import-migration/import-migration.component';
import { ImportSessionDetailComponent } from './settings/import/import-session-detail/import-session-detail.component';
import { PrListComponent } from './demand/requisitions/pr-list/pr-list.component';
import { PrCreateComponent } from './demand/requisitions/pr-create/pr-create.component';
import { PrDetailComponent } from './demand/requisitions/pr-detail/pr-detail.component';
import { PrEditComponent } from './demand/requisitions/pr-edit/pr-edit.component';
import { QuotationListComponent } from './demand/quotations/quotation-list/quotation-list.component';
import { QuotationCreateComponent } from './demand/quotations/quotation-create/quotation-create.component';
import { QuotationDetailComponent } from './demand/quotations/quotation-detail/quotation-detail.component';
import { QuotationEditComponent } from './demand/quotations/quotation-edit/quotation-edit.component';
import { PoListComponent } from './demand/purchase-orders/po-list/po-list.component';
import { PoCreateComponent } from './demand/purchase-orders/po-create/po-create.component';
import { PoDetailComponent } from './demand/purchase-orders/po-detail/po-detail.component';
import { PoEditComponent } from './demand/purchase-orders/po-edit/po-edit.component';
import { SupplierPricelistListComponent } from './demand/supplier-pricelists/supplier-pricelist-list.component';
import { SaleOrderListComponent } from './sales/sale-orders/sale-order-list/sale-order-list.component';
import { SaleOrderDetailComponent } from './sales/sale-orders/sale-order-detail/sale-order-detail.component';
import { SaleOrderFormComponent } from './sales/sale-orders/sale-order-form/sale-order-form.component';
import { SaleInquiryListComponent } from './sales/sale-inquiries/sale-inquiry-list/sale-inquiry-list.component';
import { SaleInquiryFormComponent } from './sales/sale-inquiries/sale-inquiry-form/sale-inquiry-form.component';
import { SaleInquiryDetailComponent } from './sales/sale-inquiries/sale-inquiry-detail/sale-inquiry-detail.component';
import { RejectionReasonsComponent } from './sales/rejection-reasons/rejection-reasons.component';
import { SaleQuotationListComponent } from './sales/quotations/sale-quotation-list/sale-quotation-list.component';
import { SaleQuotationFormComponent } from './sales/quotations/sale-quotation-form/sale-quotation-form.component';
import { SaleQuotationDetailComponent } from './sales/quotations/sale-quotation-detail/sale-quotation-detail.component';
import { UsersComponent } from './users/users';
import { SupplierListComponent } from './suppliers/supplier-list/supplier-list.component';
import { SupplierCreateComponent } from './suppliers/supplier-create/supplier-create.component';
import { SupplierDetailComponent } from './suppliers/supplier-detail/supplier-detail.component';
import { SupplierScorecardDashboardComponent } from './suppliers/supplier-scorecard/supplier-scorecard-dashboard.component';
import { RateCardsComponent } from './suppliers/rate-cards/rate-cards.component';
import { PartnerListComponent } from './suppliers/partner-list/partner-list.component';
import { PartnerCreateComponent } from './suppliers/partner-create/partner-create.component';
import { PartnerDetailComponent } from './suppliers/partner-detail/partner-detail.component';
import { CitiesListComponent } from './cities/cities-list/cities-list.component';
import { CitiesCreateComponent } from './cities/cities-create/cities-create.component';
import { CountriesListComponent } from './countries/countries-list/countries-list.component';
import { CountriesCreateComponent } from './countries/countries-create/countries-create.component';
import { LookupValuesListComponent } from './lookup-values/lookup-values-list/lookup-values-list.component';
import { LookupValuesCreateComponent } from './lookup-values/lookup-values-create/lookup-values-create.component';
import { LookupTypesListComponent } from './lookup-types/lookup-types-list/lookup-types-list.component';
import { LookupTypesCreateComponent } from './lookup-types/lookup-types-create/lookup-types-create.component';
import { CurrenciesComponent } from './currencies/currencies.component';
import { PaymentTermsComponent } from './payment-terms/payment-terms.component';
import { PoDocumentTemplateComponent } from './po-document-template/po-document-template.component';
import { PortalSettingsComponent } from './portal-settings/portal-settings.component';
import { SaleOrderSettingsComponent } from './sale-order-settings/sale-order-settings.component';
import { FulfillmentRoutesComponent } from './logistics/fulfillment-routes/fulfillment-routes.component';
import { LeadTimeDefaultsComponent } from './lead-time-defaults/lead-time-defaults.component';
import { QuickBooksIntegrationComponent } from './integrations/quickbooks/quickbooks-integration.component';
import { TaxCodesComponent } from './finance-setup/tax-codes/tax-codes.component';
import { ExchangeRatesComponent } from './finance-setup/exchange-rates/exchange-rates.component';
import { OrgCurrenciesComponent } from './finance-setup/org-currencies/org-currencies.component';
import { CurrencyConfigurationComponent } from './finance-setup/currency-configuration/currency-configuration.component';
import { AllocationsComponent } from './inventory/allocations/allocations.component';
import { ProductionOrderListComponent } from './manufacturing/production-orders/production-order-list/production-order-list.component';
import { ProductionOrderFormComponent } from './manufacturing/production-orders/production-order-form/production-order-form.component';
import { ProductionOrderDetailComponent } from './manufacturing/production-orders/production-order-detail/production-order-detail.component';
import { PurchaseRequiredComponent } from './manufacturing/purchase-required/purchase-required.component';
import { ManufacturingReportsComponent } from './reports/manufacturing-reports/manufacturing-reports.component';
import { ServiceOrderListComponent } from './services/service-orders/service-order-list/service-order-list.component';
import { ServiceOrderFormComponent } from './services/service-orders/service-order-form/service-order-form.component';
import { ServiceOrderDetailComponent } from './services/service-orders/service-order-detail/service-order-detail.component';
import { ServiceOrderDashboardComponent } from './services/service-orders/service-order-dashboard/service-order-dashboard.component';
import { OrganizationsListComponent } from './organizations/organizations-list/organizations-list.component';
import { OrganizationFeaturesComponent } from './organizations/organization-features/organization-features.component';
import { QuickBooksAppSettingsComponent } from './system/quickbooks-app/quickbooks-app-settings.component';
import { permissionGuard } from './gaurds/permission.guard';
import { ProductListComponent } from './inventory/products/product-list/product-list.component';
import { ProductCreateComponent } from './inventory/products/product-create/product-create.component';
import { ProductDetailComponent } from './inventory/products/product-detail/product-detail.component';
import { WarehouseListComponent } from './inventory/warehouses/warehouse-list/warehouse-list.component';
import { WarehouseDetailComponent } from './inventory/warehouses/warehouse-detail/warehouse-detail.component';
import { BulkStockEntryComponent } from './inventory/bulk-stock-entry/bulk-stock-entry.component';
import { StockAdjustmentsComponent } from './inventory/stock-adjustments/stock-adjustments.component';
import { MasterProductLedgerComponent } from './inventory/master-product-ledger/master-product-ledger.component';
import { ReorderAlertsComponent } from './inventory/reorder-alerts/reorder-alerts.component';
import { ExpiryStockComponent } from './inventory/expiry-stock/expiry-stock.component';
import { CategoryListComponent } from './inventory/categories/category-list.component';
import { CategoryAttributesConfigComponent } from './inventory/category-attributes-config/category-attributes-config.component';
import { ProfileComponent } from './profile/profile.component';
import { GrnListComponent } from './warehouse/grn/grn-list/grn-list.component';
import { GrnCreateComponent } from './warehouse/grn/grn-create/grn-create.component';
import { GrnDetailComponent } from './warehouse/grn/grn-detail/grn-detail.component';
import { GrnEditComponent } from './warehouse/grn/grn-edit/grn-edit.component';
import { SroListComponent } from './warehouse/sro/sro-list/sro-list.component';
import { SroCreateComponent } from './warehouse/sro/sro-create/sro-create.component';
import { SroDetailComponent } from './warehouse/sro/sro-detail/sro-detail.component';
import { DeliveryListComponent } from './logistics/deliveries/delivery-list/delivery-list.component';
import { DeliveryCreateComponent } from './logistics/deliveries/delivery-create/delivery-create.component';
import { DeliveryDetailComponent } from './logistics/deliveries/delivery-detail/delivery-detail.component';
import { PackStationComponent } from './logistics/deliveries/pack-station/pack-station.component';
import { PickListQueueComponent } from './logistics/picking/pick-list-queue/pick-list-queue.component';
import { PickWalkComponent } from './logistics/picking/pick-walk/pick-walk.component';
import { CarrierListComponent } from './logistics/carriers/carrier-list/carrier-list.component';
import { CarrierCreateComponent } from './logistics/carriers/carrier-create/carrier-create.component';
import { CarrierAccountsComponent } from './logistics/carriers/carrier-accounts/carrier-accounts.component';
import { ConsignmentDetailComponent } from './logistics/consignments/consignment-detail/consignment-detail.component';
import { CarrierRateCardsComponent } from './logistics/rating/rate-cards/rate-cards.component';
import { ShippingRulesComponent } from './logistics/rating/shipping-rules/shipping-rules.component';
import { CarrierInvoicesComponent } from './logistics/settlement/carrier-invoices/carrier-invoices.component';
import { CarrierInvoiceDetailComponent } from './logistics/settlement/carrier-invoice-detail/carrier-invoice-detail.component';
import { MatchQueueComponent } from './logistics/settlement/match-queue/match-queue.component';
import { CodReconciliationComponent } from './logistics/settlement/cod-reconciliation/cod-reconciliation.component';
import { FreightAccrualsComponent } from './logistics/settlement/freight-accruals/freight-accruals.component';
import { ExceptionQueueComponent } from './logistics/visibility/exception-queue/exception-queue.component';
import { ProofOfDeliveryComponent } from './logistics/visibility/proof-of-delivery/proof-of-delivery.component';
import { CarrierScorecardComponent } from './logistics/visibility/carrier-scorecard/carrier-scorecard.component';
import { ShipmentListComponent } from './logistics/shipments/shipment-list/shipment-list.component';
import { ShipmentDetailComponent } from './logistics/shipments/shipment-detail/shipment-detail.component';
import { InvoiceListComponent } from './finance/invoices/invoice-list/invoice-list.component';
import { InvoiceCreateComponent } from './finance/invoices/invoice-create/invoice-create.component';
import { InvoiceDetailComponent } from './finance/invoices/invoice-detail/invoice-detail.component';
import { PaymentListComponent } from './finance/payments/payment-list/payment-list.component';
import { PaymentDetailComponent } from './finance/payments/payment-detail/payment-detail.component';
import { SupplierPaymentListComponent } from './finance/supplier-payments/supplier-payment-list/supplier-payment-list.component';
import { SupplierPaymentCreateComponent } from './finance/supplier-payments/supplier-payment-create/supplier-payment-create.component';
import { MasterLedgerComponent } from './finance/master-ledger/master-ledger.component';
import { SalesInvoiceListComponent } from './finance/sales-invoices/sales-invoice-list/sales-invoice-list.component';
import { SalesInvoiceDetailComponent } from './finance/sales-invoices/sales-invoice-detail/sales-invoice-detail.component';
import { CustomerPaymentListComponent } from './finance/customer-payments/customer-payment-list/customer-payment-list.component';
import { CustomerPaymentFormComponent } from './finance/customer-payments/customer-payment-form/customer-payment-form.component';
import { CustomerPaymentDetailComponent } from './finance/customer-payments/customer-payment-detail/customer-payment-detail.component';
import { CustomerLedgerComponent } from './finance/customer-ledger/customer-ledger.component';
import { CustomerListComponent } from './customers/customer-list/customer-list.component';
import { CustomerDetailComponent } from './customers/customer-detail/customer-detail.component';
import { ExchangeDifferencesComponent } from './finance/exchange-differences/exchange-differences.component';
import { SupplierPaymentDetailComponent } from './finance/supplier-payments/supplier-payment-detail/supplier-payment-detail.component';
import { KpiDashboardComponent } from './reports/kpi-dashboard/kpi-dashboard.component';
import { SupplierPerformanceComponent } from './reports/supplier-performance/supplier-performance.component';
import { PoReportsComponent } from './reports/po-reports/po-reports.component';
import { PendingApprovalsComponent } from './reports/pending-approvals/pending-approvals.component';
import { InventoryReportsComponent } from './reports/inventory-reports/inventory-reports.component';
import { GrnVarianceComponent } from './reports/grn-variance/grn-variance.component';
import { FinanceReportsComponent } from './reports/finance-reports/finance-reports.component';
import { SalesReportsComponent } from './reports/sales-reports/sales-reports.component';
import { AuditTrailComponent } from './reports/audit-trail/audit-trail.component';
import { UserActivityComponent } from './reports/user-activity/user-activity.component';
import { MaterialIssueRegisterComponent } from './reports/material-issue-register/material-issue-register.component';
import { MaterialConsumptionReportsComponent } from './reports/material-consumption-reports/material-consumption-reports.component';
import { StockReportsComponent } from './reports/stock-reports/stock-reports.component';
import { MaterialOpsReportsComponent } from './reports/material-ops-reports/material-ops-reports.component';
import { NotificationsComponent } from './notifications/notifications.component';
import { WorkflowListComponent } from './workflow-admin/workflow-list/workflow-list.component';
import { WorkflowFormComponent } from './workflow-admin/workflow-form/workflow-form.component';
import { ApprovalInboxComponent } from './workflow-inbox/approval-inbox/approval-inbox.component';
import { ApprovalDetailComponent } from './workflow-inbox/approval-detail/approval-detail.component';
import { DocumentHistoryComponent } from './workflow-inbox/document-history/document-history.component';
import { SubCategoryListComponent } from './inventory/sub-categories/sub-category-list.component';
import { RolesComponent } from './admin/roles/roles.component';
import { ProjectListComponent } from './material/projects/project-list/project-list.component';
import { ProjectCreateComponent } from './material/projects/project-create/project-create.component';
import { ProjectDetailComponent } from './material/projects/project-detail/project-detail.component';
import { MirListComponent } from './material/mir/mir-list/mir-list.component';
import { MirCreateComponent } from './material/mir/mir-create/mir-create.component';
import { MirDetailComponent } from './material/mir/mir-detail/mir-detail.component';
import { MivListComponent } from './material/miv/miv-list/miv-list.component';
import { MivCreateComponent } from './material/miv/miv-create/miv-create.component';
import { MivDetailComponent } from './material/miv/miv-detail/miv-detail.component';
import { BatchSerialTraceComponent } from './material/batch-serial-trace/batch-serial-trace.component';
import { DepartmentCostLedgerComponent } from './material/department-cost-ledger/department-cost-ledger.component';
import { ReturnListComponent } from './material/material-return/return-list/return-list.component';
import { ReturnCreateComponent } from './material/material-return/return-create/return-create.component';
import { ReturnDetailComponent } from './material/material-return/return-detail/return-detail.component';
import { WastageListComponent } from './material/wastage/wastage-list/wastage-list.component';
import { WastageDetailComponent } from './material/wastage/wastage-detail/wastage-detail.component';
import { ConsumptionRegisterComponent } from './material/consumption-register/consumption-register.component';
import { PosStoreListComponent } from './pos/store-list/store-list.component';
import { PosStoreDetailComponent } from './pos/store-detail/store-detail.component';
import { PosShiftListComponent } from './pos/shift-list/shift-list.component';
import { PosShiftDetailComponent } from './pos/shift-detail/shift-detail.component';
import { PosOrderListComponent } from './pos/order-list/order-list.component';
import { PosOrderDetailComponent } from './pos/order-detail/order-detail.component';
import { PosReturnPolicyPageComponent } from './pos/return-policy-page/return-policy-page.component';
import { PosReturnReasonsComponent } from './pos/return-reasons/return-reasons.component';
import { PosStoreCreditListComponent } from './pos/store-credit-list/store-credit-list.component';
import { PosStoreCreditDetailComponent } from './pos/store-credit-detail/store-credit-detail.component';
import { LeadListComponent } from './crm/leads/lead-list.component';
import { LeadDetailComponent } from './crm/leads/lead-detail.component';
import { OpportunityListComponent } from './crm/opportunities/opportunity-list.component';
import { OpportunityDetailComponent } from './crm/opportunities/opportunity-detail.component';
import { CrmActivityListComponent } from './crm/activities/activity-list.component';
import { CampaignListComponent } from './crm/campaigns/campaign-list.component';
import { CrmSettingsComponent } from './crm/settings/crm-settings.component';
import { GlDashboardComponent } from './finance/gl/dashboard/gl-dashboard.component';
import { GlSetupWizardComponent } from './finance/gl/setup-wizard/gl-setup-wizard.component';
import { GlAccountsComponent } from './finance/gl/accounts/gl-accounts.component';
import { GlFiscalYearsComponent } from './finance/gl/fiscal-years/gl-fiscal-years.component';
import { GlDefaultsComponent } from './finance/gl/defaults/gl-defaults.component';
import { GlOpeningBalancesComponent } from './finance/gl/opening-balances/gl-opening-balances.component';
import { GlIntegrationsComponent } from './finance/gl/integrations/gl-integrations.component';
import { GlSetupStatusComponent } from './finance/gl/setup-status/gl-setup-status.component';
import { glFeatureGuard, glSetupCompleteGuard, postingFeatureGuard } from './finance/gl/gl.guards';
import { GlPostingComponent } from './finance/gl/posting/gl-posting.component';
import { GlJournalEntriesComponent } from './finance/gl/journal-entries/gl-journal-entries.component';
import { GlJournalEntryFormComponent } from './finance/gl/journal-entries/gl-journal-entry-form.component';
import { GlJournalEntryDetailComponent } from './finance/gl/journal-entries/gl-journal-entry-detail.component';
import { GlJournalTypesComponent } from './finance/gl/journal-types/gl-journal-types.component';
import { GlReconciliationComponent } from './finance/gl/reconciliation/gl-reconciliation.component';
import { GlTrialBalanceComponent } from './finance/gl/trial-balance/gl-trial-balance.component';
import { GlPeriodCloseComponent } from './finance/gl/period-close/gl-period-close.component';
import { hrmModuleGuard } from './hrm/core/hrm.guards';
import { ArDashboardComponent } from './finance/ar-ap/ar-dashboard/ar-dashboard.component';
import { CreditControlComponent } from './finance/ar-ap/credit-control/credit-control.component';
import { CustomerStatementComponent } from './finance/ar-ap/customer-statement/customer-statement.component';
import { DunningProceduresComponent } from './finance/ar-ap/dunning-procedures/dunning-procedures.component';
import { DunningRunsComponent } from './finance/ar-ap/dunning-runs/dunning-runs.component';
import { ApDashboardComponent } from './finance/ar-ap/ap-dashboard/ap-dashboard.component';
import { PaymentSchedulesComponent } from './finance/ar-ap/payment-schedules/payment-schedules.component';
import { PaymentRunListComponent } from './finance/ar-ap/payment-runs/payment-run-list.component';
import { PaymentRunWizardComponent } from './finance/ar-ap/payment-runs/payment-run-wizard.component';
import { MatchingListComponent } from './finance/ar-ap/matching/matching-list.component';
import { InvoiceMatchingComponent } from './finance/ar-ap/matching/invoice-matching.component';
import { ApSettingsComponent } from './finance/ar-ap/ap-settings/ap-settings.component';
import { VendorStatementComponent } from './finance/ar-ap/vendor-statement/vendor-statement.component';
import { CreditMemosComponent } from './finance/ar-ap/credit-memos/credit-memos.component';
import { DebitMemosComponent } from './finance/ar-ap/debit-memos/debit-memos.component';
import {
  AP_READ, ARAP_SETTINGS_READ, AR_READ, CREDIT_MEMO_READ, CREDIT_READ, DEBIT_MEMO_READ, DUNNING_PROCEDURE_READ, DUNNING_RUN_READ, MATCH_READ, PAYMENT_RUN_READ, SCHEDULE_READ,
  STATEMENT_READ, VENDOR_STATEMENT_READ
} from '../services/ar-ap.service';

// Permission code constants (mirrors PermissionCodes.cs)
const P = {
  SYSTEM_CONFIGURE:     'SYSTEM_CONFIGURE',
  PLATFORM_SUPER_ADMIN: 'PLATFORM_SUPER_ADMIN',
  USER_MANAGE:          'USER_MANAGE',
  // A37 — Settings › Modules (VIEW opens it read-only; MANAGE switches modules/features).
  MODULES_VIEW:         'MODULES_VIEW',
  MODULES_MANAGE:       'MODULES_MANAGE',
  AUDIT_LOG_VIEW:       'AUDIT_LOG_VIEW',
  LOCATION_MANAGE:      'LOCATION_MANAGE',
  SUPPLIER_VIEW:        'SUPPLIER_VIEW',
  SUPPLIER_CREATE:      'SUPPLIER_CREATE',
  SUPPLIER_EDIT:        'SUPPLIER_EDIT',
  SUPPLIER_MANAGE:      'SUPPLIER_MANAGE',
  RFQ_VIEW:             'RFQ_VIEW',
  RFQ_CREATE:           'RFQ_CREATE',
  RFQ_MANAGE:           'RFQ_MANAGE',
  PO_VIEW:              'PO_VIEW',
  PO_CREATE:            'PO_CREATE',
  PO_EDIT:              'PO_EDIT',
  PO_APPROVE:           'PO_APPROVE',
  PO_TEMPLATE_MANAGE:   'PO_TEMPLATE_MANAGE',
  SALE_ORDER_CONFIG_READ: 'SALE_ORDER_CONFIG_READ',
  ALLOCATION_VIEW:      'ALLOCATION_VIEW',
  BOM_VIEW:             'BOM_VIEW',
  BOM_CREATE:           'BOM_CREATE',
  BOM_EDIT:             'BOM_EDIT',
  PROD_VIEW:            'PROD_VIEW',
  PROD_CREATE:          'PROD_CREATE',
  PROD_LEDGER_VIEW:     'PROD_LEDGER_VIEW',
  SERVICE_ORDER_VIEW:   'SERVICE_ORDER_VIEW',     // A36 D-12
  SERVICE_ORDER_CREATE: 'SERVICE_ORDER_CREATE',
  SUPPLY_VIEW:          'SUPPLY_VIEW',
  REQUISITION_CREATE:   'REQUISITION_CREATE',
  REQUISITION_VIEW_OWN: 'REQUISITION_VIEW_OWN',
  REQUISITION_VIEW_ALL: 'REQUISITION_VIEW_ALL',
  REQUISITION_APPROVE:  'REQUISITION_APPROVE',
  INVENTORY_VIEW:       'INVENTORY_VIEW',
  STOCK_MANAGE:         'STOCK_MANAGE',
  STOCK_ADJUST:         'STOCK_ADJUST',
  REORDER_MANAGE:       'REORDER_MANAGE',
  LEAD_TIME_DEFAULTS_MANAGE: 'LEAD_TIME_DEFAULTS_MANAGE',   // A34 D-24
  WAREHOUSE_TRANSFER:   'WAREHOUSE_TRANSFER',
  GOODS_RECEIVE:        'GOODS_RECEIVE',
  // Warehouse execution. Both pre-date the delivery rebuild and gated nothing until it reused
  // them: PICKING is "pick items to fulfil outbound orders", DISPATCH is "prepare goods for
  // dispatch". A second delivery-specific pair would mean two switches for one job.
  PICKING:              'PICKING',
  DISPATCH:             'DISPATCH',
  // Carrier configuration. CARRIER_CREDENTIAL_MANAGE is narrower again — it gates the secrets,
  // and the server enforces it on the credential endpoints regardless of what the UI offers.
  CARRIER_MANAGE:            'CARRIER_MANAGE',
  CARRIER_CREDENTIAL_MANAGE: 'CARRIER_CREDENTIAL_MANAGE',
  // Rating. RATE_CARD_MANAGE and SHIPPING_RULE_MANAGE are separate from viewing rates because
  // both decide what the company is deemed to pay, and a rule is applied without anybody looking.
  SHIPMENT_RATE_VIEW:   'SHIPMENT_RATE_VIEW',
  RATE_CARD_MANAGE:     'RATE_CARD_MANAGE',
  SHIPPING_RULE_MANAGE: 'SHIPPING_RULE_MANAGE',
  // Freight settlement. Viewing a bill and deciding what the company accepts it owes are
  // deliberately separate, and the server enforces the narrower one on every write.
  FREIGHT_INVOICE_VIEW:      'FREIGHT_INVOICE_VIEW',
  FREIGHT_INVOICE_RECONCILE: 'FREIGHT_INVOICE_RECONCILE',
  // Capturing a signature is what drivers and gate staff do, and it is also the act that closes a
  // movement — so it is separate from DELIVERY_EDIT rather than folded into it.
  POD_CAPTURE:          'POD_CAPTURE',
  GRN_QC_CONFIRM:       'GRN_QC_CONFIRM',
  GRN_APPROVE:          'GRN_APPROVE',
  GRN_FINANCE_APPROVE:  'GRN_FINANCE_APPROVE',
  MATERIAL_VIEW:        'MATERIAL_VIEW',
  MATERIAL_MANAGE:      'MATERIAL_MANAGE',
  INVOICE_VIEW:         'INVOICE_VIEW',
  INVOICE_PROCESS:      'INVOICE_PROCESS',
  PAYMENT_VIEW:         'PAYMENT_VIEW',
  PAYMENT_PROCESS:      'PAYMENT_PROCESS',
  PAYMENT_APPROVE:      'PAYMENT_APPROVE',
  DELIVERY_TRACK:       'DELIVERY_TRACK',
  DELIVERY_VIEW:        'DELIVERY_VIEW',
  DELIVERY_CREATE:      'DELIVERY_CREATE',
  DELIVERY_EDIT:        'DELIVERY_EDIT',
  // Addendum 33 — fulfillment routes (docs/fulfillment-routes/API-CONTRACT.md §2). VIEW (or MANAGE) opens the
  // routes settings screen; MANAGE edits routes; ASSIGN sets a variant's route; APPROVE is "Approve dispatch".
  DELIVERY_APPROVE:         'DELIVERY_APPROVE',
  FULFILLMENT_ROUTE_VIEW:   'FULFILLMENT_ROUTE_VIEW',
  FULFILLMENT_ROUTE_MANAGE: 'FULFILLMENT_ROUTE_MANAGE',
  FULFILLMENT_ROUTE_ASSIGN: 'FULFILLMENT_ROUTE_ASSIGN',
  // Addendum 29 — sale orders (Demand). Fulfilment of an order is delivery work and keeps the
  // DELIVERY_* codes; these gate the order screens themselves.
  SALE_ORDER_VIEW:      'SALE_ORDER_VIEW',
  SALE_ORDER_CREATE:    'SALE_ORDER_CREATE',
  SALE_ORDER_EDIT:      'SALE_ORDER_EDIT',
  SALE_ORDER_CONFIRM:   'SALE_ORDER_CONFIRM',
  SALE_ORDER_CANCEL:    'SALE_ORDER_CANCEL',
  // Addendum 32 — sales pre-order pipeline (inquiries, quotations, manual reservation, rejection reasons).
  SALE_ORDER_RESERVE:             'SALE_ORDER_RESERVE',
  SALE_ORDER_RELEASE_RESERVATION: 'SALE_ORDER_RELEASE_RESERVATION',
  SALE_INQUIRY_VIEW:              'SALE_INQUIRY_VIEW',
  SALE_INQUIRY_CREATE:            'SALE_INQUIRY_CREATE',
  SALE_INQUIRY_EDIT:              'SALE_INQUIRY_EDIT',
  SALE_QUOTATION_VIEW:            'SALE_QUOTATION_VIEW',
  SALE_QUOTATION_CREATE:          'SALE_QUOTATION_CREATE',
  SALE_QUOTATION_EDIT:            'SALE_QUOTATION_EDIT',
  SALE_QUOTATION_SEND:            'SALE_QUOTATION_SEND',
  SALE_REJECTION_REASON_MANAGE:   'SALE_REJECTION_REASON_MANAGE',
  // Addendum 29 — receivables (Finance). Separate from INVOICE_* and PAYMENT_*, which are the supplier side.
  SALES_INVOICE_VIEW:      'SALES_INVOICE_VIEW',
  SALES_INVOICE_MANAGE:    'SALES_INVOICE_MANAGE',
  CUSTOMER_PAYMENT_VIEW:   'CUSTOMER_PAYMENT_VIEW',
  CUSTOMER_PAYMENT_RECORD: 'CUSTOMER_PAYMENT_RECORD',
  CUSTOMER_LEDGER_VIEW:    'CUSTOMER_LEDGER_VIEW',
  SHIPMENT_BOOK:        'SHIPMENT_BOOK',
  REPORT_VIEW:          'REPORT_VIEW',
  REPORT_EXPORT:        'REPORT_EXPORT',
  WORKFLOW_ADMIN:       'WORKFLOW_ADMIN',
  WORKFLOW_VIEW:        'WORKFLOW_VIEW',
  // QuickBooks Online integration (plan §5.1). VIEW opens the screen and the sync badges; MANAGE
  // connects, maps, matches, switches Live and manages API clients; SYNC retries and pushes records.
  INTEGRATION_VIEW:     'INTEGRATION_VIEW',
  INTEGRATION_MANAGE:   'INTEGRATION_MANAGE',
  INTEGRATION_SYNC:     'INTEGRATION_SYNC',
  // SAP alignment — tax codes and exchange rates (Finance master data). Reading them needs only a
  // sign-in on the server (they feed pickers); the settings screens open for whoever maintains them
  // and, read-only, for finance viewers (INVOICE_VIEW).
  FINANCE_SETUP_MANAGE: 'FINANCE_SETUP_MANAGE',
  // Addendum 35 — multi-currency (docs/multi-currency/API-CONTRACT.md, D-16). The *_VIEW codes are held by every role
  // (document forms need the currency picker), so the settings screens open for the MANAGE code, for whoever maintains
  // finance setup, and read-only for finance viewers (INVOICE_VIEW) — like Tax Codes.
  CURRENCY_MANAGE:              'CURRENCY_MANAGE',
  CURRENCY_RATE_MANAGE:         'CURRENCY_RATE_MANAGE',
  ORG_CURRENCY_SETTINGS_MANAGE: 'ORG_CURRENCY_SETTINGS_MANAGE',
  EXCHANGE_REVALUATION_RUN:     'EXCHANGE_REVALUATION_RUN',
  // Addendum 38 — Point of Sale back office (docs/pos/API-CONTRACT.md §9).
  POS_STORE_VIEW:  'POS_STORE_VIEW',
  POS_SHIFT_VIEW:  'POS_SHIFT_VIEW',
  POS_ORDER_VIEW:  'POS_ORDER_VIEW',
  // Addendum 39 — returns, exchanges & store credit (docs/pos-returns/API-CONTRACT.md §8).
  POS_RETURN_POLICY_MANAGE: 'POS_RETURN_POLICY_MANAGE',
  POS_RETURN_REASON_MANAGE: 'POS_RETURN_REASON_MANAGE',
  POS_CREDIT_NOTE_VIEW:     'POS_CREDIT_NOTE_VIEW',
  // Addendum 40 — data import (docs/data-import/API-CONTRACT.md, D-9).
  IMPORT_PROFILE_VIEW: 'IMPORT_PROFILE_VIEW',
  IMPORT_UPLOAD:       'IMPORT_UPLOAD',
  IMPORT_MANAGE:       'IMPORT_MANAGE',
  // Addendum 41 — CRM (docs/crm/API-CONTRACT.md, D-3).
  CRM_VIEW_LEADS:         'CRM_VIEW_LEADS',
  CRM_VIEW_OPPORTUNITIES: 'CRM_VIEW_OPPORTUNITIES',
  CRM_VIEW_ACTIVITIES:    'CRM_VIEW_ACTIVITIES',
  CRM_VIEW_CAMPAIGNS:     'CRM_VIEW_CAMPAIGNS',
  CRM_MANAGE_CAMPAIGNS:   'CRM_MANAGE_CAMPAIGNS',
  CRM_ADMIN:              'CRM_ADMIN',
  // Addendum 42 — General Ledger (docs/general-ledger/API-CONTRACT.md, D-14).
  GL_VIEW:                'GL_VIEW',
  GL_ACCOUNT_MANAGE:      'GL_ACCOUNT_MANAGE',
  GL_SETUP_MANAGE:        'GL_SETUP_MANAGE',
  // Addendum 47 — General Ledger journal engine (docs/journal-engine/API-CONTRACT.md, D-15).
  GL_JOURNAL_CREATE:       'GL_JOURNAL_CREATE',
  GL_JOURNAL_EDIT:         'GL_JOURNAL_EDIT',
  GL_JOURNAL_DELETE:       'GL_JOURNAL_DELETE',
  GL_JOURNAL_POST:         'GL_JOURNAL_POST',
  GL_JOURNAL_REVERSE:      'GL_JOURNAL_REVERSE',
  GL_RECONCILE_VIEW:       'GL_RECONCILE_VIEW',
  GL_RECONCILE_EXECUTE:    'GL_RECONCILE_EXECUTE',
  GL_REPORTS_VIEW:         'GL_REPORTS_VIEW',
  GL_PERIOD_CLOSE_VIEW:    'GL_PERIOD_CLOSE_VIEW',
  GL_PERIOD_CLOSE_EXECUTE: 'GL_PERIOD_CLOSE_EXECUTE',
  GL_PERIOD_CLOSE_ADMIN:   'GL_PERIOD_CLOSE_ADMIN',
} as const;

/** A42 — every GL page opens for any of the three GL codes (custom roles may hold only one). */
const GL_READ = [P.GL_VIEW, P.GL_ACCOUNT_MANAGE, P.GL_SETUP_MANAGE];
/** A47 contract §0 "JE-READ" — what reads journal entries and journal types. */
const JE_READ = [...GL_READ, P.GL_JOURNAL_CREATE, P.GL_JOURNAL_EDIT, P.GL_JOURNAL_DELETE, P.GL_JOURNAL_POST, P.GL_JOURNAL_REVERSE];

export default [
    // ── Users & Roles (System Admin only) ─────────────────────────────────────
    { path: 'users', component: UsersComponent,
      canActivate: [permissionGuard(P.USER_MANAGE)] },
    { path: 'admin/roles', component: RolesComponent,
      canActivate: [permissionGuard(P.USER_MANAGE)] },

    // ── Customers (A37 D-13, API-CONTRACT §5) — the Customer Master over business partners. ──
    { path: 'customers', component: CustomerListComponent,
      canActivate: [permissionGuard('CUSTOMER_VIEW')] },
    { path: 'customers/:uuid', component: CustomerDetailComponent,
      canActivate: [permissionGuard('CUSTOMER_VIEW')] },

    // ── Suppliers ─────────────────────────────────────────────────────────────
    { path: 'suppliers/supplier-list', component: SupplierListComponent,
      canActivate: [permissionGuard(P.SUPPLIER_VIEW, P.SUPPLIER_CREATE, P.SUPPLIER_EDIT, P.SUPPLIER_MANAGE)] },
    { path: 'suppliers/rate-cards', component: RateCardsComponent,
      canActivate: [permissionGuard(P.SUPPLIER_MANAGE)] },
    { path: 'suppliers/supplier-create', component: SupplierCreateComponent,
      canActivate: [permissionGuard(P.SUPPLIER_CREATE, P.SUPPLIER_MANAGE)] },
    { path: 'suppliers/supplier-detail/:uuid', component: SupplierDetailComponent,
      canActivate: [permissionGuard(P.SUPPLIER_VIEW, P.SUPPLIER_EDIT, P.SUPPLIER_MANAGE)] },
    { path: 'suppliers/supplier-scorecard', component: SupplierScorecardDashboardComponent,
      canActivate: [permissionGuard(P.SUPPLIER_VIEW, P.SUPPLIER_EDIT, P.SUPPLIER_MANAGE)] },

    // ── Business Partners (Addendum 29 P1-08) — the new partner-type-aware surface, alongside
    // the legacy Supplier CRUD above. Reuses the same SUPPLIER_* permission codes: the backend
    // has no separate PARTNER_* codes yet (PartnersController's [RequirePermission] attributes
    // are commented out, same as SuppliersController's — see P1-05's task notes).
    { path: 'suppliers/partner-list', component: PartnerListComponent,
      canActivate: [permissionGuard(P.SUPPLIER_VIEW, P.SUPPLIER_CREATE, P.SUPPLIER_EDIT, P.SUPPLIER_MANAGE)] },
    { path: 'suppliers/partner-create', component: PartnerCreateComponent,
      canActivate: [permissionGuard(P.SUPPLIER_CREATE, P.SUPPLIER_MANAGE)] },
    { path: 'suppliers/partner-edit/:uuid', component: PartnerCreateComponent,
      canActivate: [permissionGuard(P.SUPPLIER_EDIT, P.SUPPLIER_MANAGE)] },
    { path: 'suppliers/partner-detail/:uuid', component: PartnerDetailComponent,
      canActivate: [permissionGuard(P.SUPPLIER_VIEW, P.SUPPLIER_EDIT, P.SUPPLIER_MANAGE)] },

    // ── Master Data (System Admin only) ───────────────────────────────────────
    // Cities/Countries specifically also admit LOCATION_MANAGE — adding new entries to the shared
    // catalog is assignable more broadly; editing/deleting existing ones still needs SYSTEM_CONFIGURE
    // (enforced server-side even though the same edit-capable route is reachable by either).
    { path: 'cities/cities-list', component: CitiesListComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE, P.LOCATION_MANAGE)] },
    { path: 'cities/cities-create', component: CitiesCreateComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE, P.LOCATION_MANAGE)] },
    { path: 'cities/cities-create/:id', component: CitiesCreateComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE, P.LOCATION_MANAGE)] },
    { path: 'countries', component: CountriesListComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE, P.LOCATION_MANAGE)] },
    { path: 'countries/countries-create', component: CountriesCreateComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE, P.LOCATION_MANAGE)] },
    { path: 'countries/countries-create/:id', component: CountriesCreateComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE, P.LOCATION_MANAGE)] },
    { path: 'lookup-values/lookup-values-list', component: LookupValuesListComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE)] },
    { path: 'lookup-values/lookup-values-create', component: LookupValuesCreateComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE)] },
    { path: 'lookup-types/lookup-types-list', component: LookupTypesListComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE)] },
    { path: 'lookup-types/lookup-types-create', component: LookupTypesCreateComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE)] },
    { path: 'currencies', component: CurrenciesComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE)] },
    { path: 'payment-terms', component: PaymentTermsComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE)] },
    { path: 'portal-settings', component: PortalSettingsComponent,
      canActivate: [permissionGuard(P.SYSTEM_CONFIGURE)] },
    // A37 — Settings › Modules (docs/module-registry/API-CONTRACT.md §1.1).
    { path: 'settings/modules', component: ModulesComponent,
      canActivate: [permissionGuard(P.MODULES_VIEW, P.MODULES_MANAGE)] },
    // A40 — Settings › Data Import (docs/data-import/API-CONTRACT.md). The dashboard and the migration checklist open
    // with IMPORT_PROFILE_VIEW (their buttons need IMPORT_UPLOAD); the wizard needs IMPORT_UPLOAD; a session opens for
    // its uploader (IMPORT_UPLOAD, own) or IMPORT_MANAGE. "migration" and "sessions" ahead of ":entityType".
    { path: 'settings/import', component: ImportDashboardComponent,
      canActivate: [permissionGuard(P.IMPORT_PROFILE_VIEW)] },
    { path: 'settings/import/migration', component: ImportMigrationComponent,
      canActivate: [permissionGuard(P.IMPORT_PROFILE_VIEW)] },
    { path: 'settings/import/sessions/:uuid', component: ImportSessionDetailComponent,
      canActivate: [permissionGuard(P.IMPORT_UPLOAD, P.IMPORT_MANAGE)] },
    { path: 'settings/import/:entityType', component: ImportWizardComponent,
      canActivate: [permissionGuard(P.IMPORT_UPLOAD)] },
    { path: 'sale-order-settings', component: SaleOrderSettingsComponent,
      canActivate: [permissionGuard(P.SALE_ORDER_CONFIG_READ)] },
    // A33 — Settings → Fulfillment Routes (API-CONTRACT.md §2). VIEW or MANAGE opens it; writes are gated on the page
    // (MANAGE; ASSIGN for "Assign to category") and by the server.
    { path: 'logistics/fulfillment-routes', component: FulfillmentRoutesComponent,
      canActivate: [permissionGuard(P.FULFILLMENT_ROUTE_VIEW, P.FULFILLMENT_ROUTE_MANAGE)] },
    // A34-PB-08 — Settings → Lead Time Defaults (docs/route-classification/API-CONTRACT.md §2/§4.4). Both codes can read
    // the defaults on the server (GET also accepts STOCK_MANAGE / SALE_ORDER_VIEW); Save needs LEAD_TIME_DEFAULTS_MANAGE.
    { path: 'lead-time-defaults', component: LeadTimeDefaultsComponent,
      canActivate: [permissionGuard(P.LEAD_TIME_DEFAULTS_MANAGE, P.INVENTORY_VIEW)] },
    // Intuit's OAuth callback returns here with ?result=connected|error&reason=… (the Connection tab reads it).
    // VIEW opens the page; each action is gated again on the page and by the server (MANAGE / SYNC).
    { path: 'integrations/quickbooks', component: QuickBooksIntegrationComponent,
      canActivate: [permissionGuard(P.INTEGRATION_VIEW)] },
    // Same permissions as the menu entries (any one of them). FINANCE_SETUP_MANAGE maintains the codes
    // and rates; INVOICE_VIEW lets finance viewers open the pages read-only (no write button is shown or
    // callable there). The server enforces FINANCE_SETUP_MANAGE on every write regardless.
    { path: 'finance-setup/tax-codes', component: TaxCodesComponent,
      canActivate: [permissionGuard(P.FINANCE_SETUP_MANAGE, P.INVOICE_VIEW)] },
    // A35 — the rates are now date ranges against the org's rate currency (api/currency-rates); writes need
    // CURRENCY_RATE_MANAGE (also granted to FINANCE_SETUP_MANAGE roles).
    { path: 'finance-setup/exchange-rates', component: ExchangeRatesComponent,
      canActivate: [permissionGuard(P.CURRENCY_RATE_MANAGE, P.FINANCE_SETUP_MANAGE, P.INVOICE_VIEW)] },
    // A35-P1-05 — the organization's currencies (api/currencies); Master Data → Currencies stays the global catalog.
    { path: 'finance-setup/currencies', component: OrgCurrenciesComponent,
      canActivate: [permissionGuard(P.CURRENCY_MANAGE, P.FINANCE_SETUP_MANAGE, P.INVOICE_VIEW)] },
    // A35-P2-05 — base currencies + exchange-difference accounts (api/organization/currency-settings).
    { path: 'finance-setup/currency-configuration', component: CurrencyConfigurationComponent,
      canActivate: [permissionGuard(P.ORG_CURRENCY_SETTINGS_MANAGE, P.FINANCE_SETUP_MANAGE, P.INVOICE_VIEW)] },
    { path: 'po-document-template', component: PoDocumentTemplateComponent,
      canActivate: [permissionGuard(P.PO_TEMPLATE_MANAGE)] },
    { path: 'organizations', component: OrganizationsListComponent,
      canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)] },
    { path: 'organizations/:id/features', component: OrganizationFeaturesComponent,
      canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)] },
    // docs/quickbooks/APP-CREDENTIALS.md D-7 — the platform's Intuit app keys (the API also demands a real super admin).
    { path: 'system/quickbooks-app', component: QuickBooksAppSettingsComponent,
      canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)] },
    // A50 — System Administration › Setup Defaults (docs/onboarding/API-CONTRACT.md D-CORE, super admin).
    { path: 'system/setup-defaults', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/setup-defaults/setup-defaults-list.component').then(m => m.SetupDefaultsListComponent) },
    { path: 'system/setup-defaults/:uuid', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/setup-defaults/setup-default-editor.component').then(m => m.SetupDefaultEditorComponent) },
    // A51 P1 — System Administration › Countries and Industries masters (super admin).
    { path: 'system/countries', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/countries/countries-list.component').then(m => m.CountriesListComponent) },
    { path: 'system/industries', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/industries/industries-list.component').then(m => m.IndustriesListComponent) },
    // A51 P2 - System Administration > Features (status / visibility) and Plans (included features), super admin.
    { path: 'system/features', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/features/features-list.component').then(m => m.FeaturesListComponent) },
    { path: 'system/plans', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/plans/plans-list.component').then(m => m.PlansListComponent) },
    // A51 — System Administration › Product Catalog (super admin; the API also demands a real super admin).
    { path: 'system/product-catalog', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/product-catalog/catalog-dashboard.component').then(m => m.CatalogDashboardComponent) },
    { path: 'system/product-catalog/categories', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/product-catalog/catalog-categories.component').then(m => m.CatalogCategoriesComponent) },
    { path: 'system/product-catalog/products', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/product-catalog/catalog-products.component').then(m => m.CatalogProductsComponent) },
    { path: 'system/product-catalog/suggestions', canActivate: [permissionGuard(P.PLATFORM_SUPER_ADMIN)],
      loadComponent: () => import('./system/product-catalog/catalog-suggestions.component').then(m => m.CatalogSuggestionsComponent) },
    // A50 — Settings › Organization: setup wizard, default data (FE-A50) + templates / sample data (FE-B50). Lazy.
    { path: 'onboarding', loadChildren: () => import('./onboarding/onboarding.routes') },

    // ── Inventory — Products ──────────────────────────────────────────────────
    { path: 'inventory/products', component: ProductListComponent,
      canActivate: [permissionGuard(P.INVENTORY_VIEW, P.STOCK_MANAGE)] },
    { path: 'inventory/products/new', component: ProductCreateComponent,
      canActivate: [permissionGuard(P.STOCK_MANAGE)] },
    // A51 — copy standard products from the platform's catalog.
    { path: 'inventory/catalog', canActivate: [permissionGuard(P.INVENTORY_VIEW, P.STOCK_MANAGE)],
      loadComponent: () => import('./inventory/catalog/catalog-browser.component').then(m => m.CatalogBrowserComponent) },
    { path: 'inventory/products/:id', component: ProductDetailComponent,
      canActivate: [permissionGuard(P.INVENTORY_VIEW, P.STOCK_MANAGE)] },
    // A30 §29.4 — the allocation dashboard.
    { path: 'inventory/allocations', component: AllocationsComponent,
      canActivate: [permissionGuard(P.ALLOCATION_VIEW)] },

    // A31-C4/A31-PB-09 — the standalone BOM module (list/create/edit pages) is removed. BOM
    // management is now inline on the Product form's own "Bill of Materials" tab
    // (pages/inventory/products/product-detail/bom-manager). The BOM API itself is unchanged.

    // ── Manufacturing — Production Orders (A30 §29.3) ─────────────────────────
    // "new" and "shortages" ahead of ":uuid", or the router reads either for an order's id.
    { path: 'manufacturing/production-orders', component: ProductionOrderListComponent,
      canActivate: [permissionGuard(P.PROD_VIEW)] },
    { path: 'manufacturing/production-orders/new', component: ProductionOrderFormComponent,
      canActivate: [permissionGuard(P.PROD_CREATE)] },
    { path: 'manufacturing/purchase-required', component: PurchaseRequiredComponent,
      canActivate: [permissionGuard(P.SUPPLY_VIEW)] },
    { path: 'manufacturing/production-orders/:uuid', component: ProductionOrderDetailComponent,
      canActivate: [permissionGuard(P.PROD_VIEW)] },

    // ── Services — Service Orders (A36 D-15) ──────────────────────────────────
    // "new" and "dashboard" ahead of ":uuid".
    // ── HRM (A49, docs/hrm/API-CONTRACT.md) — lazy. The setup wizard is reached with the module still off (§10.2), so it sits outside the gate.
    { path: 'hrm/setup', loadComponent: () => import('./hrm/setup/hrm-setup.component').then(m => m.HrmSetupComponent),
      canActivate: [permissionGuard('HRM_SETTINGS_MANAGE', P.MODULES_MANAGE)] },
    { path: 'hrm', canActivate: [hrmModuleGuard], loadChildren: () => import('./hrm/hrm.routes') },

    // ── CRM (A41, docs/crm/API-CONTRACT.md) — same codes as the menu; the API also needs MODULE_CRM. ──
    { path: 'crm/leads', component: LeadListComponent,
      canActivate: [permissionGuard(P.CRM_VIEW_LEADS)] },
    { path: 'crm/leads/:uuid', component: LeadDetailComponent,
      canActivate: [permissionGuard(P.CRM_VIEW_LEADS)] },
    { path: 'crm/opportunities', component: OpportunityListComponent,
      canActivate: [permissionGuard(P.CRM_VIEW_OPPORTUNITIES)] },
    { path: 'crm/opportunities/:uuid', component: OpportunityDetailComponent,
      canActivate: [permissionGuard(P.CRM_VIEW_OPPORTUNITIES)] },
    { path: 'crm/activities', component: CrmActivityListComponent,
      canActivate: [permissionGuard(P.CRM_VIEW_ACTIVITIES)] },
    { path: 'crm/campaigns', component: CampaignListComponent,
      canActivate: [permissionGuard(P.CRM_VIEW_CAMPAIGNS, P.CRM_MANAGE_CAMPAIGNS)] },
    { path: 'crm/settings', component: CrmSettingsComponent,
      canActivate: [permissionGuard(P.CRM_ADMIN)] },
    { path: 'services/service-orders', component: ServiceOrderListComponent,
      canActivate: [permissionGuard(P.SERVICE_ORDER_VIEW)] },
    { path: 'services/service-orders/new', component: ServiceOrderFormComponent,
      canActivate: [permissionGuard(P.SERVICE_ORDER_CREATE)] },
    { path: 'services/service-orders/dashboard', component: ServiceOrderDashboardComponent,
      canActivate: [permissionGuard(P.SERVICE_ORDER_VIEW)] },
    { path: 'services/service-orders/:uuid', component: ServiceOrderDetailComponent,
      canActivate: [permissionGuard(P.SERVICE_ORDER_VIEW)] },
    { path: 'reports/manufacturing', component: ManufacturingReportsComponent,
      canActivate: [permissionGuard(P.PROD_LEDGER_VIEW)] },
    { path: 'inventory/warehouses', component: WarehouseListComponent,
      canActivate: [permissionGuard(P.INVENTORY_VIEW, P.STOCK_MANAGE)] },
    { path: 'inventory/warehouses/:id', component: WarehouseDetailComponent,
      canActivate: [permissionGuard(P.INVENTORY_VIEW, P.STOCK_MANAGE)] },
    { path: 'inventory/bulk-stock-entry', component: BulkStockEntryComponent,
      canActivate: [permissionGuard('STOCK_ADJUST', 'STOCK_MANAGE', 'STOCK_BULK_ENTRY_POST')] },
    { path: 'inventory/stock-adjustments', component: StockAdjustmentsComponent,
      canActivate: [permissionGuard(P.STOCK_ADJUST)] },
    { path: 'inventory/master-product-ledger', component: MasterProductLedgerComponent,
      canActivate: [permissionGuard(P.INVENTORY_VIEW, P.STOCK_MANAGE)] },
    { path: 'inventory/reorder-alerts', component: ReorderAlertsComponent,
      canActivate: [permissionGuard(P.REORDER_MANAGE, P.INVENTORY_VIEW)] },
    { path: 'inventory/expiry-stock', component: ExpiryStockComponent,
      canActivate: [permissionGuard(P.INVENTORY_VIEW)] },
    { path: 'inventory/categories', component: CategoryListComponent,
      canActivate: [permissionGuard(P.INVENTORY_VIEW, P.STOCK_MANAGE)] },
    { path: 'inventory/categories/:id/attributes', component: CategoryAttributesConfigComponent,
      canActivate: [permissionGuard(P.STOCK_MANAGE)] },
    { path: 'inventory/sub-categories', component: SubCategoryListComponent,
      canActivate: [permissionGuard(P.INVENTORY_VIEW, P.STOCK_MANAGE)] },

    // ── Profile (all authenticated users) ────────────────────────────────────
    { path: 'profile', component: ProfileComponent },

    // ── Demand — Requisitions ─────────────────────────────────────────────────
    { path: 'demand/requisitions', component: PrListComponent,
      canActivate: [permissionGuard(P.REQUISITION_VIEW_OWN, P.REQUISITION_VIEW_ALL, P.REQUISITION_CREATE, P.REQUISITION_APPROVE)] },
    { path: 'demand/requisitions/create', component: PrCreateComponent,
      canActivate: [permissionGuard(P.REQUISITION_CREATE)] },
    { path: 'demand/requisitions/:uuid/edit', component: PrEditComponent,
      canActivate: [permissionGuard(P.REQUISITION_CREATE, P.REQUISITION_VIEW_ALL)] },
    { path: 'demand/requisitions/:uuid', component: PrDetailComponent,
      canActivate: [permissionGuard(P.REQUISITION_VIEW_OWN, P.REQUISITION_VIEW_ALL, P.REQUISITION_CREATE, P.REQUISITION_APPROVE)] },

    // ── Demand — Quotations ───────────────────────────────────────────────────
    { path: 'demand/quotations', component: QuotationListComponent,
      canActivate: [permissionGuard(P.RFQ_VIEW, P.RFQ_CREATE, P.RFQ_MANAGE)] },
    { path: 'demand/quotations/create', component: QuotationCreateComponent,
      canActivate: [permissionGuard(P.RFQ_CREATE, P.RFQ_MANAGE)] },
    { path: 'demand/quotations/:uuid/edit', component: QuotationEditComponent,
      canActivate: [permissionGuard(P.RFQ_CREATE, P.RFQ_MANAGE)] },
    { path: 'demand/quotations/:uuid', component: QuotationDetailComponent,
      canActivate: [permissionGuard(P.RFQ_VIEW, P.RFQ_CREATE, P.RFQ_MANAGE)] },

    // ── Demand — Purchase Orders ──────────────────────────────────────────────
    { path: 'demand/purchase-orders', component: PoListComponent,
      canActivate: [permissionGuard(P.PO_VIEW, P.PO_CREATE, P.PO_EDIT, P.PO_APPROVE)] },
    { path: 'demand/purchase-orders/create', component: PoCreateComponent,
      canActivate: [permissionGuard(P.PO_CREATE)] },
    { path: 'demand/purchase-orders/:uuid/edit', component: PoEditComponent,
      canActivate: [permissionGuard(P.PO_EDIT)] },
    { path: 'demand/purchase-orders/:uuid', component: PoDetailComponent,
      canActivate: [permissionGuard(P.PO_VIEW, P.PO_CREATE, P.PO_EDIT, P.PO_APPROVE)] },

    // ── Demand — Supplier Pricelists (Addendum 45 C4) ─────────────────────────
    { path: 'demand/supplier-pricelists', component: SupplierPricelistListComponent,
      canActivate: [permissionGuard(P.PO_VIEW, P.PO_CREATE, P.PO_EDIT, P.PO_APPROVE)] },

    // ── Sales — Sale Orders (Addendum 29 P6-08, P9-07) ────────────────────────
    // The list, the create/edit form and the detail page with its actions (confirm, cancel, create
    // delivery). The server gates each action on its own permission — SALE_ORDER_*, DELIVERY_*,
    // SALES_INVOICE_VIEW — so a viewer without one sees the order but not the button or the tab's data.
    // "new" comes before ":uuid", or it would be taken for an order's id.
    { path: 'sales/orders', component: SaleOrderListComponent,
      canActivate: [permissionGuard(P.SALE_ORDER_VIEW, P.SALE_ORDER_CREATE, P.SALE_ORDER_EDIT, P.SALE_ORDER_CONFIRM)] },
    { path: 'sales/orders/new', component: SaleOrderFormComponent,
      canActivate: [permissionGuard(P.SALE_ORDER_CREATE)] },
    { path: 'sales/orders/:uuid/edit', component: SaleOrderFormComponent,
      canActivate: [permissionGuard(P.SALE_ORDER_EDIT)] },
    { path: 'sales/orders/:uuid', component: SaleOrderDetailComponent,
      canActivate: [permissionGuard(P.SALE_ORDER_VIEW, P.SALE_ORDER_CREATE, P.SALE_ORDER_EDIT, P.SALE_ORDER_CONFIRM)] },

    // ── Sales — Sale Inquiries (Addendum 32 PB-08..11) and rejection reasons (C5) ──
    // Guards equal the server's (contract §2): list/detail SALE_INQUIRY_VIEW, new SALE_INQUIRY_CREATE; the
    // detail's buttons check SALE_INQUIRY_EDIT / SALE_QUOTATION_CREATE themselves. "new" before ":uuid".
    { path: 'sales/inquiries', component: SaleInquiryListComponent,
      canActivate: [permissionGuard(P.SALE_INQUIRY_VIEW)] },
    { path: 'sales/inquiries/new', component: SaleInquiryFormComponent,
      canActivate: [permissionGuard(P.SALE_INQUIRY_CREATE)] },
    { path: 'sales/inquiries/:uuid', component: SaleInquiryDetailComponent,
      canActivate: [permissionGuard(P.SALE_INQUIRY_VIEW)] },
    { path: 'sales/rejection-reasons', component: RejectionReasonsComponent,
      canActivate: [permissionGuard(P.SALE_REJECTION_REASON_MANAGE)] },

    // ── Sales — Sale Quotations (Addendum 32 PC-10..14) ───────────────────────
    // Guards equal the server's (contract §2): list/detail SALE_QUOTATION_VIEW, new SALE_QUOTATION_CREATE, the
    // draft header SALE_QUOTATION_EDIT; the detail's buttons check _EDIT / _SEND / SALE_ORDER_CREATE themselves.
    { path: 'sales/quotations', component: SaleQuotationListComponent,
      canActivate: [permissionGuard(P.SALE_QUOTATION_VIEW)] },
    { path: 'sales/quotations/new', component: SaleQuotationFormComponent,
      canActivate: [permissionGuard(P.SALE_QUOTATION_CREATE)] },
    { path: 'sales/quotations/:uuid/edit', component: SaleQuotationFormComponent,
      canActivate: [permissionGuard(P.SALE_QUOTATION_EDIT)] },
    { path: 'sales/quotations/:uuid', component: SaleQuotationDetailComponent,
      canActivate: [permissionGuard(P.SALE_QUOTATION_VIEW)] },

    // ── Warehouse — GRN ───────────────────────────────────────────────────────
    { path: 'warehouse/grn', component: GrnListComponent,
      canActivate: [permissionGuard(P.GOODS_RECEIVE, P.GRN_APPROVE, P.GRN_FINANCE_APPROVE, P.GRN_QC_CONFIRM)] },
    { path: 'warehouse/grn/create', component: GrnCreateComponent,
      canActivate: [permissionGuard(P.GOODS_RECEIVE)] },
    { path: 'warehouse/grn/:uuid/edit', component: GrnEditComponent,
      canActivate: [permissionGuard(P.GOODS_RECEIVE, P.GRN_APPROVE)] },
    { path: 'warehouse/grn/:uuid', component: GrnDetailComponent,
      canActivate: [permissionGuard(P.GOODS_RECEIVE, P.GRN_APPROVE, P.GRN_FINANCE_APPROVE, P.GRN_QC_CONFIRM)] },

    // ── Warehouse — SRO ───────────────────────────────────────────────────────
    { path: 'warehouse/sro', component: SroListComponent,
      canActivate: [permissionGuard(P.GOODS_RECEIVE, P.WAREHOUSE_TRANSFER)] },
    { path: 'warehouse/sro/create', component: SroCreateComponent,
      canActivate: [permissionGuard(P.GOODS_RECEIVE, P.WAREHOUSE_TRANSFER)] },
    { path: 'warehouse/sro/:uuid', component: SroDetailComponent,
      canActivate: [permissionGuard(P.GOODS_RECEIVE, P.WAREHOUSE_TRANSFER)] },

    // ── Logistics — Deliveries ────────────────────────────────────────────────
    // Guarded on DELIVERY_VIEW, not the legacy DELIVERY_TRACK: these screens read the rebuilt
    // delivery model, and a role granted only the old shipment screens should not inherit them.
    { path: 'logistics/deliveries', component: DeliveryListComponent,
      canActivate: [permissionGuard(P.DELIVERY_VIEW)] },
    // Ahead of the :uuid route below — otherwise the router reads "create" as a UUID and this
    // never matches.
    { path: 'logistics/deliveries/create', component: DeliveryCreateComponent,
      canActivate: [permissionGuard(P.DELIVERY_CREATE)] },
    { path: 'logistics/deliveries/:uuid', component: DeliveryDetailComponent,
      canActivate: [permissionGuard(P.DELIVERY_VIEW)] },
    // The dock screen. Guarded on DISPATCH because everything it does — packing, staging,
    // issuing — is gated on DISPATCH server-side; a viewer has no business opening it.
    { path: 'logistics/deliveries/:uuid/pack', component: PackStationComponent,
      canActivate: [permissionGuard(P.DISPATCH)] },

    // ── Logistics — Picking ───────────────────────────────────────────────────
    // PICKING, matching the server: confirming a pick writes quantities and hands stock back.
    { path: 'logistics/picking', component: PickListQueueComponent,
      canActivate: [permissionGuard(P.PICKING)] },
    { path: 'logistics/picking/:uuid', component: PickWalkComponent,
      canActivate: [permissionGuard(P.PICKING)] },

    // ── Logistics — Carriers ──────────────────────────────────────────────────
    { path: 'logistics/carriers', component: CarrierListComponent,
      canActivate: [permissionGuard(P.DELIVERY_TRACK)] },
    { path: 'logistics/carriers/create', component: CarrierCreateComponent,
      canActivate: [permissionGuard(P.DELIVERY_TRACK)] },
    // CARRIER_MANAGE, not DELIVERY_TRACK: this screen decides what money is spent and on whose
    // contract, and the credential panel inside it is narrower still (CARRIER_CREDENTIAL_MANAGE,
    // enforced server-side on those endpoints).
    { path: 'logistics/carriers/:uuid/accounts', component: CarrierAccountsComponent,
      canActivate: [permissionGuard(P.CARRIER_MANAGE)] },

    // ── Logistics — Rating ────────────────────────────────────────────────────
    // A tariff decides what carriage is deemed to cost and feeds Phase 4's invoice
    // reconciliation, so editing one is gated separately from seeing a price. The screen opens on
    // RATE_CARD_MANAGE because everything on it is editing; reading a card is available through
    // the consignment screen under SHIPMENT_RATE_VIEW.
    { path: 'logistics/carriers/:uuid/rate-cards', component: CarrierRateCardsComponent,
      canActivate: [permissionGuard(P.RATE_CARD_MANAGE)] },

    // A rule is applied without anybody looking at it, which makes changing one a larger act than
    // choosing a carrier for a single consignment.
    { path: 'logistics/shipping-rules', component: ShippingRulesComponent,
      canActivate: [permissionGuard(P.SHIPPING_RULE_MANAGE)] },

    // ── Logistics — Freight settlement ────────────────────────────────────────
    // FREIGHT_INVOICE_VIEW to open these. Recording a bill, matching a line and running the
    // comparison are each gated more narrowly server-side (FREIGHT_INVOICE_RECONCILE), so
    // somebody can see what carriers are charging without deciding what the company accepts.
    { path: 'logistics/settlement/carrier-invoices', component: CarrierInvoicesComponent,
      canActivate: [permissionGuard(P.FREIGHT_INVOICE_VIEW)] },
    { path: 'logistics/settlement/carrier-invoices/:uuid', component: CarrierInvoiceDetailComponent,
      canActivate: [permissionGuard(P.FREIGHT_INVOICE_VIEW)] },
    { path: 'logistics/settlement/match-queue', component: MatchQueueComponent,
      canActivate: [permissionGuard(P.FREIGHT_INVOICE_VIEW)] },

    // Cash a carrier is holding on our behalf, and what we owe carriers — the two sides of the
    // settlement ledger. Recording a collection, a remittance or a write-back is gated more
    // narrowly server-side, so a viewer can watch the balance without moving it.
    { path: 'logistics/settlement/cod', component: CodReconciliationComponent,
      canActivate: [permissionGuard(P.FREIGHT_INVOICE_VIEW)] },
    { path: 'logistics/settlement/freight-accruals', component: FreightAccrualsComponent,
      canActivate: [permissionGuard(P.SHIPMENT_RATE_VIEW)] },

    // ── Logistics — Visibility ────────────────────────────────────────────────
    // DELIVERY_VIEW opens both. The exception queue is what a despatch desk works from all day, so
    // walling it behind an edit right would mean nobody sees a problem until somebody who can fix
    // it happens to look — acting on one is gated DELIVERY_EDIT server-side. The proof-of-delivery
    // screen is readable the same way and every write on it needs POD_CAPTURE.
    { path: 'logistics/exceptions', component: ExceptionQueueComponent,
      canActivate: [permissionGuard(P.DELIVERY_VIEW)] },
    { path: 'logistics/proof-of-delivery', component: ProofOfDeliveryComponent,
      canActivate: [permissionGuard(P.DELIVERY_VIEW)] },

    // DELIVERY_VIEW opens the scorecard; the billing column needs FREIGHT_INVOICE_VIEW as well and
    // the server withholds it without one. Guarding the whole page on the narrower right would
    // hide on-time and exception figures from the people whose job they are.
    { path: 'logistics/carrier-scorecard', component: CarrierScorecardComponent,
      canActivate: [permissionGuard(P.DELIVERY_VIEW)] },

    // ── Logistics — Consignments ──────────────────────────────────────────────
    // DELIVERY_VIEW to open it: booking, the label and refreshing tracking are each gated more
    // narrowly server-side (SHIPMENT_BOOK, SHIPMENT_BOOK, DELIVERY_EDIT), so a viewer can watch
    // a consignment without being able to spend money on it.
    { path: 'logistics/consignments/:uuid', component: ConsignmentDetailComponent,
      canActivate: [permissionGuard(P.DELIVERY_VIEW)] },

    // ── Logistics — Shipments (legacy, read-only) ────────────────────────────
    // The old shipments table. New movements are Delivery → Consignment; creating a legacy shipment
    // was retired (it stayed outside that flow until the next startup backfill). Kept readable for history.
    { path: 'logistics/shipments', component: ShipmentListComponent,
      canActivate: [permissionGuard(P.DELIVERY_TRACK)] },
    { path: 'logistics/shipments/:uuid', component: ShipmentDetailComponent,
      canActivate: [permissionGuard(P.DELIVERY_TRACK)] },

    // ── Finance — Invoices ────────────────────────────────────────────────────
    // The list and the detail load through InvoicesController's GETs, which need INVOICE_VIEW alone — so
    // INVOICE_PROCESS without VIEW must not open a page that can only 403.
    { path: 'finance/invoices', component: InvoiceListComponent,
      canActivate: [permissionGuard(P.INVOICE_VIEW)] },
    { path: 'finance/invoices/create', component: InvoiceCreateComponent,
      canActivate: [permissionGuard(P.INVOICE_PROCESS)] },
    { path: 'finance/invoices/:uuid', component: InvoiceDetailComponent,
      canActivate: [permissionGuard(P.INVOICE_VIEW)] },

    // ── Finance — Payments (multi-invoice allocation, DRAFT→APPROVED→POSTED) ───
    { path: 'finance/payments', component: SupplierPaymentListComponent,
      canActivate: [permissionGuard(P.PAYMENT_VIEW, P.PAYMENT_PROCESS)] },
    { path: 'finance/payments/create', component: SupplierPaymentCreateComponent,
      canActivate: [permissionGuard(P.PAYMENT_PROCESS)] },
    { path: 'finance/payments/:uuid', component: SupplierPaymentDetailComponent,
      canActivate: [permissionGuard(P.PAYMENT_VIEW, P.PAYMENT_PROCESS)] },

    // ── Finance — Payments (legacy, read-only history) ──────────────────────────
    { path: 'finance/payments-legacy', component: PaymentListComponent,
      canActivate: [permissionGuard(P.PAYMENT_VIEW, P.PAYMENT_PROCESS)] },
    { path: 'finance/payments-legacy/:uuid', component: PaymentDetailComponent,
      canActivate: [permissionGuard(P.PAYMENT_VIEW, P.PAYMENT_PROCESS)] },

    // ── Finance — Master Payables Ledger (FSD Addendum 24, ML-002) ──────────────
    { path: 'finance/master-ledger', component: MasterLedgerComponent,
      canActivate: [permissionGuard(P.PAYMENT_VIEW, P.INVOICE_VIEW)] },

    // ── Finance — Receivables (Addendum 29 P9-08) ──────────────────────────────
    // What customers are billed and what they pay: sales invoices, customer payments, the customer ledger.
    // The server gates every action on its own SALES_INVOICE_* / CUSTOMER_* permission; a route admits
    // whoever can read or record, and each page hides what its user may not do.
    { path: 'finance/sales-invoices', component: SalesInvoiceListComponent,
      canActivate: [permissionGuard(P.SALES_INVOICE_VIEW, P.SALES_INVOICE_MANAGE)] },
    // A49 E-13 — manual service invoice; same code as POST api/sales-invoices/service.
    { path: 'finance/sales-invoices/service/new', loadComponent: () => import('./finance/sales-invoices/service-invoice/service-invoice.component').then(m => m.ServiceInvoiceComponent),
      canActivate: [permissionGuard(P.SALES_INVOICE_MANAGE)] },
    { path: 'finance/sales-invoices/:uuid', component: SalesInvoiceDetailComponent,
      canActivate: [permissionGuard(P.SALES_INVOICE_VIEW, P.SALES_INVOICE_MANAGE)] },
    // "new" comes before ":uuid", or it would be taken for a payment's id.
    { path: 'finance/customer-payments', component: CustomerPaymentListComponent,
      canActivate: [permissionGuard(P.CUSTOMER_PAYMENT_VIEW, P.CUSTOMER_PAYMENT_RECORD)] },
    { path: 'finance/customer-payments/new', component: CustomerPaymentFormComponent,
      canActivate: [permissionGuard(P.CUSTOMER_PAYMENT_RECORD)] },
    { path: 'finance/customer-payments/:uuid', component: CustomerPaymentDetailComponent,
      canActivate: [permissionGuard(P.CUSTOMER_PAYMENT_VIEW, P.CUSTOMER_PAYMENT_RECORD)] },
    { path: 'finance/customer-ledger', component: CustomerLedgerComponent,
      canActivate: [permissionGuard(P.CUSTOMER_LEDGER_VIEW)] },
    { path: 'finance/customer-ledger/:partnerId', component: CustomerLedgerComponent,
      canActivate: [permissionGuard(P.CUSTOMER_LEDGER_VIEW)] },
    // A35-E-06 — exchange differences register (API-CONTRACT.md §7.1, any of these codes).
    { path: 'finance/exchange-differences', component: ExchangeDifferencesComponent,
      canActivate: [permissionGuard(P.INVOICE_VIEW, P.SALES_INVOICE_VIEW, P.CUSTOMER_PAYMENT_VIEW, P.PAYMENT_VIEW, P.EXCHANGE_REVALUATION_RUN)] },

    // ── General Ledger (A42 D-26, docs/general-ledger/API-CONTRACT.md) — GL_VIEW / GL_ACCOUNT_MANAGE / GL_SETUP_MANAGE + FEATURE_GENERAL_LEDGER on every page;
    // writes are gated on the pages (GL_ACCOUNT_MANAGE / GL_SETUP_MANAGE) and by the server. The dashboard opens only once
    // setup is Complete (else the wizard, with a banner naming the next step — D-4).
    { path: 'finance/gl', component: GlDashboardComponent,
      canActivate: [permissionGuard(...GL_READ), glFeatureGuard, glSetupCompleteGuard] },
    { path: 'finance/gl/setup', component: GlSetupWizardComponent,
      canActivate: [permissionGuard(...GL_READ), glFeatureGuard] },
    { path: 'finance/gl/accounts', component: GlAccountsComponent,
      canActivate: [permissionGuard(...GL_READ), glFeatureGuard] },
    { path: 'finance/gl/fiscal-years', component: GlFiscalYearsComponent,
      canActivate: [permissionGuard(...GL_READ), glFeatureGuard] },
    { path: 'finance/gl/defaults', component: GlDefaultsComponent,
      canActivate: [permissionGuard(...GL_READ), glFeatureGuard] },
    { path: 'finance/gl/opening-balances', component: GlOpeningBalancesComponent,
      canActivate: [permissionGuard(...GL_READ), glFeatureGuard] },
    { path: 'finance/gl/integrations', component: GlIntegrationsComponent,
      canActivate: [permissionGuard(...GL_READ), glFeatureGuard] },
    { path: 'finance/gl/setup-status', component: GlSetupStatusComponent,
      canActivate: [permissionGuard(...GL_READ), glFeatureGuard] },
    // A44 D-30 / D-80 — the posting log serves the GL and QuickBooks targets: GL feature OR the integration module.
    { path: 'finance/gl/posting', component: GlPostingComponent,
      canActivate: [permissionGuard(...GL_READ, P.INTEGRATION_VIEW, P.INTEGRATION_MANAGE), postingFeatureGuard] },
    // A47 D-20 — journal engine pages, gated as their API reads are (contract §1–§6). "new" before ":uuid".
    { path: 'finance/gl/journal-entries', component: GlJournalEntriesComponent,
      canActivate: [permissionGuard(...JE_READ), glFeatureGuard] },
    { path: 'finance/gl/journal-entries/new', component: GlJournalEntryFormComponent,
      canActivate: [permissionGuard(P.GL_JOURNAL_CREATE), glFeatureGuard] },
    { path: 'finance/gl/journal-entries/:uuid', component: GlJournalEntryDetailComponent,
      canActivate: [permissionGuard(...JE_READ), glFeatureGuard] },
    { path: 'finance/gl/journal-entries/:uuid/edit', component: GlJournalEntryFormComponent,
      canActivate: [permissionGuard(P.GL_JOURNAL_EDIT), glFeatureGuard] },
    { path: 'finance/gl/journal-types', component: GlJournalTypesComponent,
      canActivate: [permissionGuard(...JE_READ), glFeatureGuard] },
    { path: 'finance/gl/reconciliation', component: GlReconciliationComponent,
      canActivate: [permissionGuard(P.GL_RECONCILE_VIEW, P.GL_RECONCILE_EXECUTE), glFeatureGuard] },
    { path: 'finance/gl/trial-balance', component: GlTrialBalanceComponent,
      canActivate: [permissionGuard(P.GL_REPORTS_VIEW), glFeatureGuard] },
    { path: 'finance/gl/period-close', component: GlPeriodCloseComponent,
      canActivate: [permissionGuard(P.GL_PERIOD_CLOSE_VIEW, P.GL_PERIOD_CLOSE_EXECUTE, P.GL_PERIOD_CLOSE_ADMIN), glFeatureGuard] },

    // ── AR & AP sub-ledgers (A48 D-18, docs/ar-ap-subledgers/API-CONTRACT.md) — D-14 codes, as the API reads are gated;
    // each page hides the actions its user may not take. "new" before ":uuid".
    { path: 'finance/ar', component: ArDashboardComponent, canActivate: [permissionGuard(...AR_READ)] },
    { path: 'finance/ar/credit', component: CreditControlComponent, canActivate: [permissionGuard(...CREDIT_READ)] },
    { path: 'finance/ar/credit/:uuid', component: CreditControlComponent, canActivate: [permissionGuard(...CREDIT_READ)] },
    { path: 'finance/ar/statements', component: CustomerStatementComponent, canActivate: [permissionGuard(...STATEMENT_READ)] },
    { path: 'finance/ar/credit-memos', component: CreditMemosComponent, canActivate: [permissionGuard(...CREDIT_MEMO_READ)] },
    { path: 'finance/ap/debit-memos', component: DebitMemosComponent, canActivate: [permissionGuard(...DEBIT_MEMO_READ)] },
    { path: 'finance/ar/dunning/procedures', component: DunningProceduresComponent, canActivate: [permissionGuard(...DUNNING_PROCEDURE_READ)] },
    { path: 'finance/ar/dunning/runs', component: DunningRunsComponent, canActivate: [permissionGuard(...DUNNING_RUN_READ)] },
    { path: 'finance/ap', component: ApDashboardComponent, canActivate: [permissionGuard(...AP_READ)] },
    { path: 'finance/ap/payment-schedules', component: PaymentSchedulesComponent, canActivate: [permissionGuard(...SCHEDULE_READ)] },
    { path: 'finance/ap/payment-runs', component: PaymentRunListComponent, canActivate: [permissionGuard(...PAYMENT_RUN_READ)] },
    { path: 'finance/ap/payment-runs/new', component: PaymentRunWizardComponent, canActivate: [permissionGuard('PAYMENT_RUN_PROPOSE')] },
    { path: 'finance/ap/payment-runs/:uuid', component: PaymentRunWizardComponent, canActivate: [permissionGuard(...PAYMENT_RUN_READ)] },
    { path: 'finance/ap/matching', component: MatchingListComponent, canActivate: [permissionGuard(...MATCH_READ)] },
    { path: 'finance/ap/matching/:uuid', component: InvoiceMatchingComponent, canActivate: [permissionGuard(...MATCH_READ)] },
    { path: 'finance/ap/settings', component: ApSettingsComponent, canActivate: [permissionGuard(...ARAP_SETTINGS_READ)] },
    { path: 'finance/ap/vendor-statement', component: VendorStatementComponent, canActivate: [permissionGuard(...VENDOR_STATEMENT_READ)] },
    { path: 'finance/ap/vendor-statement/:uuid', component: VendorStatementComponent, canActivate: [permissionGuard(...VENDOR_STATEMENT_READ)] },

    // ── Reports & Analytics ───────────────────────────────────────────────────
    { path: 'reports/kpi-dashboard', component: KpiDashboardComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW, P.REPORT_EXPORT)] },
    { path: 'reports/supplier-performance', component: SupplierPerformanceComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW, P.REPORT_EXPORT)] },
    { path: 'reports/po-reports', component: PoReportsComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW, P.REPORT_EXPORT)] },
    { path: 'reports/pending-approvals', component: PendingApprovalsComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW, P.REPORT_EXPORT)] },
    { path: 'reports/inventory-reports', component: InventoryReportsComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW, P.REPORT_EXPORT)] },
    { path: 'reports/grn-variance', component: GrnVarianceComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW, P.REPORT_EXPORT)] },
    { path: 'reports/finance-reports', component: FinanceReportsComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW, P.REPORT_EXPORT)] },
    // Addendum 29 P9-09 — the ten sales reports on one dashboard. Each report needs the reports permission
    // and the permission for the books it is made of; the page shows the ones this user may open.
    { path: 'reports/sales-reports', component: SalesReportsComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW, P.REPORT_EXPORT)] },
    { path: 'reports/sales-reports/:report', component: SalesReportsComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW, P.REPORT_EXPORT)] },
    { path: 'reports/audit-trail', component: AuditTrailComponent,
      canActivate: [permissionGuard(P.AUDIT_LOG_VIEW, P.REPORT_VIEW)] },
    { path: 'reports/user-activity', component: UserActivityComponent,
      canActivate: [permissionGuard(P.AUDIT_LOG_VIEW, P.REPORT_VIEW)] },

    // ── Material Reports ──────────────────────────────────────────────────────
    { path: 'reports/material-issue-register', component: MaterialIssueRegisterComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW)] },
    { path: 'reports/material-consumption-reports', component: MaterialConsumptionReportsComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW)] },
    { path: 'reports/stock-reports', component: StockReportsComponent,
      canActivate: [permissionGuard(P.INVENTORY_VIEW, P.REPORT_VIEW)] },
    { path: 'reports/material-ops-reports', component: MaterialOpsReportsComponent,
      canActivate: [permissionGuard(P.REPORT_VIEW)] },

    // ── Notifications (all authenticated users) ───────────────────────────────
    { path: 'notifications', component: NotificationsComponent },

    // ── Workflow Admin ────────────────────────────────────────────────────────
    { path: 'workflow-admin/workflows', component: WorkflowListComponent,
      canActivate: [permissionGuard(P.WORKFLOW_ADMIN)] },
    { path: 'workflow-admin/workflows/new', component: WorkflowFormComponent,
      canActivate: [permissionGuard(P.WORKFLOW_ADMIN)] },
    { path: 'workflow-admin/workflows/:id/edit', component: WorkflowFormComponent,
      canActivate: [permissionGuard(P.WORKFLOW_ADMIN)] },

    // ── Approval Inbox (all authenticated users) ──────────────────────────────
    { path: 'workflow-inbox',        component: ApprovalInboxComponent },
    { path: 'workflow-inbox/:uuid',  component: ApprovalDetailComponent },
    { path: 'documents/:id/history', component: DocumentHistoryComponent },

    // ── Material — Projects ───────────────────────────────────────────────────
    { path: 'material/projects', component: ProjectListComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },
    { path: 'material/projects/new', component: ProjectCreateComponent,
      canActivate: [permissionGuard(P.MATERIAL_MANAGE)] },
    { path: 'material/projects/:uuid/edit', component: ProjectCreateComponent,
      canActivate: [permissionGuard(P.MATERIAL_MANAGE)] },
    { path: 'material/projects/:uuid', component: ProjectDetailComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },

    // ── Material — Material Issue Requests ────────────────────────────────────
    { path: 'material/mir', component: MirListComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },
    { path: 'material/mir/create', component: MirCreateComponent,
      canActivate: [permissionGuard(P.MATERIAL_MANAGE)] },
    { path: 'material/mir/:uuid', component: MirDetailComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },

    // ── Material — Material Issue Vouchers ────────────────────────────────────
    { path: 'material/miv', component: MivListComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },
    { path: 'material/miv/create', component: MivCreateComponent,
      canActivate: [permissionGuard(P.MATERIAL_MANAGE)] },
    { path: 'material/miv/:uuid', component: MivDetailComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },

    // ── Material — Batch / Serial Trace ───────────────────────────────────────
    { path: 'material/batch-serial/trace', component: BatchSerialTraceComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },

    // ── Material — Department Cost Ledger ─────────────────────────────────────
    { path: 'material/cost-ledger/departments', component: DepartmentCostLedgerComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },

    // ── Material — Returns ────────────────────────────────────────────────────
    { path: 'material/returns', component: ReturnListComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },
    { path: 'material/returns/create', component: ReturnCreateComponent,
      canActivate: [permissionGuard(P.MATERIAL_MANAGE)] },
    { path: 'material/returns/:uuid', component: ReturnDetailComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },

    // ── Material — Wastage ────────────────────────────────────────────────────
    { path: 'material/wastage', component: WastageListComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },
    { path: 'material/wastage/:uuid', component: WastageDetailComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },

    // ── Material — Consumption Register ──────────────────────────────────────
    { path: 'material/consumption-register', component: ConsumptionRegisterComponent,
      canActivate: [permissionGuard(P.MATERIAL_VIEW, P.MATERIAL_MANAGE)] },

    // ── Point of Sale — back office (A38, docs/pos/API-CONTRACT.md §11). The /pos PWA lives outside the portal. ──
    { path: 'pos/stores', component: PosStoreListComponent,
      canActivate: [permissionGuard(P.POS_STORE_VIEW)] },
    { path: 'pos/stores/:uuid', component: PosStoreDetailComponent,
      canActivate: [permissionGuard(P.POS_STORE_VIEW)] },
    { path: 'pos/shifts', component: PosShiftListComponent,
      canActivate: [permissionGuard(P.POS_SHIFT_VIEW)] },
    { path: 'pos/shifts/:uuid', component: PosShiftDetailComponent,
      canActivate: [permissionGuard(P.POS_SHIFT_VIEW)] },
    { path: 'pos/orders', component: PosOrderListComponent,
      canActivate: [permissionGuard(P.POS_ORDER_VIEW)] },
    { path: 'pos/orders/:uuid', component: PosOrderDetailComponent,
      canActivate: [permissionGuard(P.POS_ORDER_VIEW)] },
    // A39 — returns, exchanges & store credit (docs/pos-returns/API-CONTRACT.md §8). "credit-notes" = POS store credit (CN-…).
    { path: 'pos/return-policy', component: PosReturnPolicyPageComponent,
      canActivate: [permissionGuard(P.POS_RETURN_POLICY_MANAGE)] },
    { path: 'pos/return-reasons', component: PosReturnReasonsComponent,
      canActivate: [permissionGuard(P.POS_RETURN_REASON_MANAGE)] },
    { path: 'pos/credit-notes', component: PosStoreCreditListComponent,
      canActivate: [permissionGuard(P.POS_CREDIT_NOTE_VIEW)] },
    { path: 'pos/credit-notes/:uuid', component: PosStoreCreditDetailComponent,
      canActivate: [permissionGuard(P.POS_CREDIT_NOTE_VIEW)] },

    { path: '**', redirectTo: '/notfound' }
] as Routes;
