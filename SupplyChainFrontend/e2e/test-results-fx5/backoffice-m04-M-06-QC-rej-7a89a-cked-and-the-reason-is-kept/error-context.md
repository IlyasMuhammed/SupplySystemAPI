# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: backoffice\m04.spec.ts >> M-06 QC reject: nothing is stocked and the reason is kept
- Location: tests\backoffice\m04.spec.ts:120:1

# Error details

```
Error: BO-2: QC reject reason is kept on the GRN

expect(received).toContain(expected) // indexOf

Expected substring: "Damaged packaging - BO reject reason"
Received string:    "{\"uuid\":\"bd69e016-c076-4c4d-ac3d-c6686cf7cd66\",\"traceId\":\"d30ddf32-382f-4a1f-891e-64a895a152ae\",\"grnNumber\":\"GRN-2026-00012\",\"poUuid\":\"5f99f7e3-ce99-444f-8bbe-5e700330a682\",\"poNumber\":\"PO-2026-00008\",\"supplierId\":\"af08c297-2252-4c36-bdfa-c41d007b2775\",\"supplierName\":\"BO Supplier Ltd\",\"warehouseUuid\":\"53482f2d-eef4-44fd-ad09-a04347ae9a69\",\"receivedAt\":\"2026-12-17T19:29:32.382\",\"deliveryNoteNo\":null,\"vehicleNo\":null,\"driverName\":null,\"status\":\"REJECTED\",\"qcPassed\":false,\"qcNotes\":null,\"qcDoneBy\":null,\"qcConfirmedBy\":null,\"qcConfirmedAt\":null,\"financeApprovalRequired\":false,\"financeApprovedBy\":null,\"financeApprovedAt\":null,\"receivedBy\":75,\"approvedBy\":null,\"approvedAt\":null,\"approvalDeadline\":null,\"rejectionReason\":null,\"invoiceNo\":null,\"notes\":null,\"requiresInspection\":true,\"inspectionCompletedAt\":null,\"inspectionComplete\":false,\"inspectedLineCount\":0,\"totalLineCount\":1,\"allocationRunAt\":null,\"allocationRunBy\":null,\"isPartialReceipt\":false,\"createdBy\":75,\"createdDate\":\"2026-12-17T19:29:32.7769381\",\"lines\":[{\"uuid\":\"15678ccb-1728-4fe2-b430-6f982dd4dca1\",\"poLineUuid\":\"58b14708-fe21-418a-b764-19fa9be06cae\",\"requiresInspection\":true,\"variantUuid\":\"4a0fca22-1c5a-4e21-a07b-53034d0b7d6b\",\"productUuid\":\"e83ae5d6-3585-44f1-9c6f-1a44be00fcfc\",\"variantSku\":\"PRD-2026-00014-1\",\"variantName\":\"BO Zyrtec 10 mg Tablet\",\"productName\":\"BO Zyrtec 10 mg Tablet\",\"productImageUrl\":null,\"lineNo\":1,\"itemDescription\":\"BO Zyrtec 10 mg Tablet\",\"unitOfMeasure\":\"EA\",\"qtyOrdered\":40,\"qtyReceived\":40,\"qtyAccepted\":40,\"qtyRejected\":0,\"rejectionReason\":null,\"binUuid\":null,\"batchNumber\":\"BO-REJ\",\"expiryDate\":\"2027-07-05T00:00:00\",\"requiresBatch\":true,\"unitCost\":40,\"hasVariance\":false,\"qcResult\":\"PASS\",\"inspectionResult\":null,\"inspectorRemarks\":null,\"inspectedBy\":null,\"inspectedAt\":null}]}"
```

# Page snapshot

```yaml
- generic [ref=e4]:
  - generic [ref=e5]:
    - generic [ref=e6]:
      - button "" [ref=e7] [cursor=pointer]
      - link:
        - /url: portal/dashboard
      - navigation "Breadcrumb" [ref=e9]:
        - strong [ref=e10]: Home
    - button " Search anything... Ctrl K" [ref=e12] [cursor=pointer]:
      - generic [ref=e13]: 
      - generic [ref=e14]: Search anything...
      - generic [ref=e15]: Ctrl K
    - generic [ref=e16]:
      - generic [ref=e17]:
        - button "" [ref=e18] [cursor=pointer]
        - generic: "73"
      - generic [ref=e20]:
        - button "Appearance" [ref=e21] [cursor=pointer]:
          - generic [ref=e22]: 
        - text:    
      - generic [ref=e24]:
        - button "EA " [ref=e25] [cursor=pointer]:
          - generic [ref=e26]: EA
          - generic [ref=e28]: 
        - text:   
  - generic [ref=e29]:
    - generic [ref=e30]:
      - generic [ref=e31]: 
      - generic [ref=e33]:
        - generic [ref=e34]: SupplyChain MS
        - generic [ref=e35]: E2E Pharmacy (test) (E2EPHARMA)
    - list [ref=e37]:
      - listitem [ref=e38]:
        - button "Home " [expanded] [ref=e39] [cursor=pointer]:
          - generic [ref=e40]: Home
          - generic [ref=e41]: 
        - list [ref=e42]:
          - listitem [ref=e43]:
            - link " Dashboard" [ref=e44] [cursor=pointer]:
              - /url: portal/dashboard
              - generic [ref=e45]: 
              - generic [ref=e46]: Dashboard
          - listitem [ref=e47]:
            - link " My Inbox" [ref=e48] [cursor=pointer]:
              - /url: portal/pages/workflow-inbox
              - generic [ref=e49]: 
              - generic [ref=e50]: My Inbox
          - listitem [ref=e51]:
            - link " KPI Dashboard" [ref=e52] [cursor=pointer]:
              - /url: portal/pages/reports/kpi-dashboard
              - generic [ref=e53]: 
              - generic [ref=e54]: KPI Dashboard
      - listitem [ref=e55]:
        - button "Sales " [ref=e56] [cursor=pointer]:
          - generic [ref=e57]: Sales
          - generic [ref=e58]: 
        - list:
          - listitem [ref=e59]:
            - link " Customers" [ref=e60] [cursor=pointer]:
              - /url: portal/pages/customers
              - generic [ref=e61]: 
              - generic [ref=e62]: Customers
          - listitem [ref=e63]:
            - link " Inquiries" [ref=e64] [cursor=pointer]:
              - /url: portal/pages/sales/inquiries
              - generic [ref=e65]: 
              - generic [ref=e66]: Inquiries
          - listitem [ref=e67]:
            - link " Customer Quotations" [ref=e68] [cursor=pointer]:
              - /url: portal/pages/sales/quotations
              - generic [ref=e69]: 
              - generic [ref=e70]: Customer Quotations
          - listitem [ref=e71]:
            - generic [ref=e72] [cursor=pointer]:
              - generic [ref=e73]: 
              - generic [ref=e74]: Sale Orders
              - generic [ref=e75]: 
            - list:
              - listitem [ref=e76]:
                - link " All Sale Orders" [ref=e77] [cursor=pointer]:
                  - /url: portal/pages/sales/orders
                  - generic [ref=e78]: 
                  - generic [ref=e79]: All Sale Orders
      - listitem [ref=e80]:
        - button "Lead Management " [ref=e81] [cursor=pointer]:
          - generic [ref=e82]: Lead Management
          - generic [ref=e83]: 
        - list:
          - listitem [ref=e84]:
            - link " Leads" [ref=e85] [cursor=pointer]:
              - /url: portal/pages/crm/leads
              - generic [ref=e86]: 
              - generic [ref=e87]: Leads
          - listitem [ref=e88]:
            - link " Opportunities" [ref=e89] [cursor=pointer]:
              - /url: portal/pages/crm/opportunities
              - generic [ref=e90]: 
              - generic [ref=e91]: Opportunities
          - listitem [ref=e92]:
            - link " Activities" [ref=e93] [cursor=pointer]:
              - /url: portal/pages/crm/activities
              - generic [ref=e94]: 
              - generic [ref=e95]: Activities
      - listitem [ref=e96]:
        - button "Point of Sale " [ref=e97] [cursor=pointer]:
          - generic [ref=e98]: Point of Sale
          - generic [ref=e99]: 
        - list:
          - listitem [ref=e100]:
            - link " Stores" [ref=e101] [cursor=pointer]:
              - /url: portal/pages/pos/stores
              - generic [ref=e102]: 
              - generic [ref=e103]: Stores
          - listitem [ref=e104]:
            - link " Shifts" [ref=e105] [cursor=pointer]:
              - /url: portal/pages/pos/shifts
              - generic [ref=e106]: 
              - generic [ref=e107]: Shifts
          - listitem [ref=e108]:
            - link " POS Orders" [ref=e109] [cursor=pointer]:
              - /url: portal/pages/pos/orders
              - generic [ref=e110]: 
              - generic [ref=e111]: POS Orders
          - listitem [ref=e112]:
            - link " Store credit" [ref=e113] [cursor=pointer]:
              - /url: portal/pages/pos/credit-notes
              - generic [ref=e114]: 
              - generic [ref=e115]: Store credit
          - listitem [ref=e116]:
            - link " Return reasons" [ref=e117] [cursor=pointer]:
              - /url: portal/pages/pos/return-reasons
              - generic [ref=e118]: 
              - generic [ref=e119]: Return reasons
          - listitem [ref=e120]:
            - link " Return policy" [ref=e121] [cursor=pointer]:
              - /url: portal/pages/pos/return-policy
              - generic [ref=e122]: 
              - generic [ref=e123]: Return policy
          - listitem [ref=e124]:
            - link " Open POS" [ref=e125] [cursor=pointer]:
              - /url: pos
              - generic [ref=e126]: 
              - generic [ref=e127]: Open POS
      - listitem [ref=e128]:
        - button "Procurement " [ref=e129] [cursor=pointer]:
          - generic [ref=e130]: Procurement
          - generic [ref=e131]: 
        - list:
          - listitem [ref=e132]:
            - generic [ref=e133] [cursor=pointer]:
              - generic [ref=e134]: 
              - generic [ref=e135]: Requisitions
              - generic [ref=e136]: 
            - list:
              - listitem [ref=e137]:
                - link " New Requisition" [ref=e138] [cursor=pointer]:
                  - /url: portal/pages/demand/requisitions/create
                  - generic [ref=e139]: 
                  - generic [ref=e140]: New Requisition
              - listitem [ref=e141]:
                - link " All Requisitions" [ref=e142] [cursor=pointer]:
                  - /url: portal/pages/demand/requisitions
                  - generic [ref=e143]: 
                  - generic [ref=e144]: All Requisitions
          - listitem [ref=e145]:
            - generic [ref=e146] [cursor=pointer]:
              - generic [ref=e147]: 
              - generic [ref=e148]: Supplier Quotes (RFQ)
              - generic [ref=e149]: 
            - list:
              - listitem [ref=e150]:
                - link " New RFQ" [ref=e151] [cursor=pointer]:
                  - /url: portal/pages/demand/quotations/create
                  - generic [ref=e152]: 
                  - generic [ref=e153]: New RFQ
              - listitem [ref=e154]:
                - link " All Supplier Quotes" [ref=e155] [cursor=pointer]:
                  - /url: portal/pages/demand/quotations
                  - generic [ref=e156]: 
                  - generic [ref=e157]: All Supplier Quotes
          - listitem [ref=e158]:
            - generic [ref=e159] [cursor=pointer]:
              - generic [ref=e160]: 
              - generic [ref=e161]: Purchase Orders
              - generic [ref=e162]: 
            - list:
              - listitem [ref=e163]:
                - link " New Purchase Order" [ref=e164] [cursor=pointer]:
                  - /url: portal/pages/demand/purchase-orders/create
                  - generic [ref=e165]: 
                  - generic [ref=e166]: New Purchase Order
              - listitem [ref=e167]:
                - link " All Purchase Orders" [ref=e168] [cursor=pointer]:
                  - /url: portal/pages/demand/purchase-orders
                  - generic [ref=e169]: 
                  - generic [ref=e170]: All Purchase Orders
          - listitem [ref=e171]:
            - link " Supplier Pricelists" [ref=e172] [cursor=pointer]:
              - /url: portal/pages/demand/supplier-pricelists
              - generic [ref=e173]: 
              - generic [ref=e174]: Supplier Pricelists
          - listitem [ref=e175]:
            - generic [ref=e176] [cursor=pointer]:
              - generic [ref=e177]: 
              - generic [ref=e178]: Suppliers
              - generic [ref=e179]: 
            - list:
              - listitem [ref=e180]:
                - link " New Supplier" [ref=e181] [cursor=pointer]:
                  - /url: portal/pages/suppliers/supplier-create
                  - generic [ref=e182]: 
                  - generic [ref=e183]: New Supplier
              - listitem [ref=e184]:
                - link " All Suppliers" [ref=e185] [cursor=pointer]:
                  - /url: portal/pages/suppliers/supplier-list
                  - generic [ref=e186]: 
                  - generic [ref=e187]: All Suppliers
              - listitem [ref=e188]:
                - link " Supplier Scorecard" [ref=e189] [cursor=pointer]:
                  - /url: portal/pages/suppliers/supplier-scorecard
                  - generic [ref=e190]: 
                  - generic [ref=e191]: Supplier Scorecard
              - listitem [ref=e192]:
                - link " Supplier Price Lists" [ref=e193] [cursor=pointer]:
                  - /url: portal/pages/suppliers/rate-cards
                  - generic [ref=e194]: 
                  - generic [ref=e195]: Supplier Price Lists
              - listitem [ref=e196]:
                - link " New Business Partner" [ref=e197] [cursor=pointer]:
                  - /url: portal/pages/suppliers/partner-create
                  - generic [ref=e198]: 
                  - generic [ref=e199]: New Business Partner
              - listitem [ref=e200]:
                - link " Business Partners" [ref=e201] [cursor=pointer]:
                  - /url: portal/pages/suppliers/partner-list
                  - generic [ref=e202]: 
                  - generic [ref=e203]: Business Partners
      - listitem [ref=e204]:
        - button "Warehouse & Inventory " [ref=e205] [cursor=pointer]:
          - generic [ref=e206]: Warehouse & Inventory
          - generic [ref=e207]: 
        - list:
          - listitem [ref=e208]:
            - generic [ref=e209] [cursor=pointer]:
              - generic [ref=e210]: 
              - generic [ref=e211]: Products
              - generic [ref=e212]: 
            - list:
              - listitem [ref=e213]:
                - link " New Product" [ref=e214] [cursor=pointer]:
                  - /url: portal/pages/inventory/products/new
                  - generic [ref=e215]: 
                  - generic [ref=e216]: New Product
              - listitem [ref=e217]:
                - link " All Products" [ref=e218] [cursor=pointer]:
                  - /url: portal/pages/inventory/products
                  - generic [ref=e219]: 
                  - generic [ref=e220]: All Products
              - listitem [ref=e221]:
                - link " Import from Catalog" [ref=e222] [cursor=pointer]:
                  - /url: portal/pages/inventory/catalog
                  - generic [ref=e223]: 
                  - generic [ref=e224]: Import from Catalog
              - listitem [ref=e225]:
                - link " Categories" [ref=e226] [cursor=pointer]:
                  - /url: portal/pages/inventory/categories
                  - generic [ref=e227]: 
                  - generic [ref=e228]: Categories
              - listitem [ref=e229]:
                - link " Sub-Categories" [ref=e230] [cursor=pointer]:
                  - /url: portal/pages/inventory/sub-categories
                  - generic [ref=e231]: 
                  - generic [ref=e232]: Sub-Categories
          - listitem [ref=e233]:
            - generic [ref=e234] [cursor=pointer]:
              - generic [ref=e235]: 
              - generic [ref=e236]: Allocations
              - generic [ref=e237]: 
            - list:
              - listitem [ref=e238]:
                - link " Allocation Dashboard" [ref=e239] [cursor=pointer]:
                  - /url: portal/pages/inventory/allocations
                  - generic [ref=e240]: 
                  - generic [ref=e241]: Allocation Dashboard
          - listitem [ref=e242]:
            - generic [ref=e243] [cursor=pointer]:
              - generic [ref=e244]: 
              - generic [ref=e245]: Warehouses
              - generic [ref=e246]: 
            - list:
              - listitem [ref=e247]:
                - link " New Warehouse" [ref=e248] [cursor=pointer]:
                  - /url: portal/pages/inventory/warehouses?action=create
                  - generic [ref=e249]: 
                  - generic [ref=e250]: New Warehouse
              - listitem [ref=e251]:
                - link " All Warehouses" [ref=e252] [cursor=pointer]:
                  - /url: portal/pages/inventory/warehouses
                  - generic [ref=e253]: 
                  - generic [ref=e254]: All Warehouses
          - listitem [ref=e255]:
            - generic [ref=e256] [cursor=pointer]:
              - generic [ref=e257]: 
              - generic [ref=e258]: Goods Receipts
              - generic [ref=e259]: 
            - list:
              - listitem [ref=e260]:
                - link " New GRN" [ref=e261] [cursor=pointer]:
                  - /url: portal/pages/warehouse/grn/create
                  - generic [ref=e262]: 
                  - generic [ref=e263]: New GRN
              - listitem [ref=e264]:
                - link " All GRNs" [ref=e265] [cursor=pointer]:
                  - /url: portal/pages/warehouse/grn
                  - generic [ref=e266]: 
                  - generic [ref=e267]: All GRNs
          - listitem [ref=e268]:
            - generic [ref=e269] [cursor=pointer]:
              - generic [ref=e270]: 
              - generic [ref=e271]: Supplier Returns
              - generic [ref=e272]: 
            - list:
              - listitem [ref=e273]:
                - link " New Return Order" [ref=e274] [cursor=pointer]:
                  - /url: portal/pages/warehouse/sro/create
                  - generic [ref=e275]: 
                  - generic [ref=e276]: New Return Order
              - listitem [ref=e277]:
                - link " All Return Orders" [ref=e278] [cursor=pointer]:
                  - /url: portal/pages/warehouse/sro
                  - generic [ref=e279]: 
                  - generic [ref=e280]: All Return Orders
          - listitem [ref=e281]:
            - link " Stock Adjustments" [ref=e282] [cursor=pointer]:
              - /url: portal/pages/inventory/stock-adjustments
              - generic [ref=e283]: 
              - generic [ref=e284]: Stock Adjustments
          - listitem [ref=e285]:
            - link " Reorder Alerts" [ref=e286] [cursor=pointer]:
              - /url: portal/pages/inventory/reorder-alerts
              - generic [ref=e287]: 
              - generic [ref=e288]: Reorder Alerts
          - listitem [ref=e289]:
            - link " Expiry Stock" [ref=e290] [cursor=pointer]:
              - /url: portal/pages/inventory/expiry-stock
              - generic [ref=e291]: 
              - generic [ref=e292]: Expiry Stock
      - listitem [ref=e293]:
        - button "Finance " [ref=e294] [cursor=pointer]:
          - generic [ref=e295]: Finance
          - generic [ref=e296]: 
        - list:
          - listitem [ref=e297]:
            - generic [ref=e298] [cursor=pointer]:
              - generic [ref=e299]: Invoices
              - generic [ref=e300]: 
            - list:
              - listitem [ref=e301]:
                - link " New Invoice" [ref=e302] [cursor=pointer]:
                  - /url: portal/pages/finance/invoices/create
                  - generic [ref=e303]: 
                  - generic [ref=e304]: New Invoice
              - listitem [ref=e305]:
                - link " All Invoices" [ref=e306] [cursor=pointer]:
                  - /url: portal/pages/finance/invoices
                  - generic [ref=e307]: 
                  - generic [ref=e308]: All Invoices
          - listitem [ref=e309]:
            - generic [ref=e310] [cursor=pointer]:
              - generic [ref=e311]: 
              - generic [ref=e312]: Payments
              - generic [ref=e313]: 
            - list:
              - listitem [ref=e314]:
                - link " Record Payment" [ref=e315] [cursor=pointer]:
                  - /url: portal/pages/finance/payments/create
                  - generic [ref=e316]: 
                  - generic [ref=e317]: Record Payment
              - listitem [ref=e318]:
                - link " All Payments" [ref=e319] [cursor=pointer]:
                  - /url: portal/pages/finance/payments
                  - generic [ref=e320]: 
                  - generic [ref=e321]: All Payments
          - listitem [ref=e322]:
            - link " Sales Invoices" [ref=e323] [cursor=pointer]:
              - /url: portal/pages/finance/sales-invoices
              - generic [ref=e324]: 
              - generic [ref=e325]: Sales Invoices
          - listitem [ref=e326]:
            - link " New Service Invoice" [ref=e327] [cursor=pointer]:
              - /url: portal/pages/finance/sales-invoices/service/new
              - generic [ref=e328]: 
              - generic [ref=e329]: New Service Invoice
          - listitem [ref=e330]:
            - generic [ref=e331] [cursor=pointer]:
              - generic [ref=e332]: 
              - generic [ref=e333]: Customer Payments
              - generic [ref=e334]: 
            - list:
              - listitem [ref=e335]:
                - link " Record Payment" [ref=e336] [cursor=pointer]:
                  - /url: portal/pages/finance/customer-payments/new
                  - generic [ref=e337]: 
                  - generic [ref=e338]: Record Payment
              - listitem [ref=e339]:
                - link " All Customer Payments" [ref=e340] [cursor=pointer]:
                  - /url: portal/pages/finance/customer-payments
                  - generic [ref=e341]: 
                  - generic [ref=e342]: All Customer Payments
          - listitem [ref=e343]:
            - generic [ref=e344] [cursor=pointer]:
              - generic [ref=e345]: 
              - generic [ref=e346]: Receivables (AR)
              - generic [ref=e347]: 
            - list:
              - listitem [ref=e348]:
                - link " AR Dashboard" [ref=e349] [cursor=pointer]:
                  - /url: portal/pages/finance/ar
                  - generic [ref=e350]: 
                  - generic [ref=e351]: AR Dashboard
              - listitem [ref=e352]:
                - link " Credit Control" [ref=e353] [cursor=pointer]:
                  - /url: portal/pages/finance/ar/credit
                  - generic [ref=e354]: 
                  - generic [ref=e355]: Credit Control
              - listitem [ref=e356]:
                - link " Customer Statements" [ref=e357] [cursor=pointer]:
                  - /url: portal/pages/finance/ar/statements
                  - generic [ref=e358]: 
                  - generic [ref=e359]: Customer Statements
              - listitem [ref=e360]:
                - link " Credit Memos" [ref=e361] [cursor=pointer]:
                  - /url: portal/pages/finance/ar/credit-memos
                  - generic [ref=e362]: 
                  - generic [ref=e363]: Credit Memos
              - listitem [ref=e364]:
                - link " Dunning Runs" [ref=e365] [cursor=pointer]:
                  - /url: portal/pages/finance/ar/dunning/runs
                  - generic [ref=e366]: 
                  - generic [ref=e367]: Dunning Runs
              - listitem [ref=e368]:
                - link " Dunning Procedures" [ref=e369] [cursor=pointer]:
                  - /url: portal/pages/finance/ar/dunning/procedures
                  - generic [ref=e370]: 
                  - generic [ref=e371]: Dunning Procedures
          - listitem [ref=e372]:
            - generic [ref=e373] [cursor=pointer]:
              - generic [ref=e374]: 
              - generic [ref=e375]: Payables (AP)
              - generic [ref=e376]: 
            - list:
              - listitem [ref=e377]:
                - link " AP Dashboard" [ref=e378] [cursor=pointer]:
                  - /url: portal/pages/finance/ap
                  - generic [ref=e379]: 
                  - generic [ref=e380]: AP Dashboard
              - listitem [ref=e381]:
                - link " Invoice Matching" [ref=e382] [cursor=pointer]:
                  - /url: portal/pages/finance/ap/matching
                  - generic [ref=e383]: 
                  - generic [ref=e384]: Invoice Matching
              - listitem [ref=e385]:
                - link " Payment Schedules" [ref=e386] [cursor=pointer]:
                  - /url: portal/pages/finance/ap/payment-schedules
                  - generic [ref=e387]: 
                  - generic [ref=e388]: Payment Schedules
              - listitem [ref=e389]:
                - link " Payment Runs" [ref=e390] [cursor=pointer]:
                  - /url: portal/pages/finance/ap/payment-runs
                  - generic [ref=e391]: 
                  - generic [ref=e392]: Payment Runs
              - listitem [ref=e393]:
                - link " Vendor Statements" [ref=e394] [cursor=pointer]:
                  - /url: portal/pages/finance/ap/vendor-statement
                  - generic [ref=e395]: 
                  - generic [ref=e396]: Vendor Statements
              - listitem [ref=e397]:
                - link " Debit Memos" [ref=e398] [cursor=pointer]:
                  - /url: portal/pages/finance/ap/debit-memos
                  - generic [ref=e399]: 
                  - generic [ref=e400]: Debit Memos
          - listitem [ref=e401]:
            - link " AR & AP Settings" [ref=e402] [cursor=pointer]:
              - /url: portal/pages/finance/ap/settings
              - generic [ref=e403]: 
              - generic [ref=e404]: AR & AP Settings
          - listitem [ref=e405]:
            - generic [ref=e406] [cursor=pointer]:
              - generic [ref=e407]: 
              - generic [ref=e408]: General Ledger
              - generic [ref=e409]: 
            - list:
              - listitem [ref=e410]:
                - link " Dashboard" [ref=e411] [cursor=pointer]:
                  - /url: portal/pages/finance/gl
                  - generic [ref=e412]: 
                  - generic [ref=e413]: Dashboard
              - listitem [ref=e414]:
                - link " Chart of Accounts" [ref=e415] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/accounts
                  - generic [ref=e416]: 
                  - generic [ref=e417]: Chart of Accounts
              - listitem [ref=e418]:
                - link " Journal Entries" [ref=e419] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/journal-entries
                  - generic [ref=e420]: 
                  - generic [ref=e421]: Journal Entries
              - listitem [ref=e422]:
                - link " Journal Types" [ref=e423] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/journal-types
                  - generic [ref=e424]: 
                  - generic [ref=e425]: Journal Types
              - listitem [ref=e426]:
                - link " Reconciliation" [ref=e427] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/reconciliation
                  - generic [ref=e428]: 
                  - generic [ref=e429]: Reconciliation
              - listitem [ref=e430]:
                - link " Trial Balance" [ref=e431] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/trial-balance
                  - generic [ref=e432]: 
                  - generic [ref=e433]: Trial Balance
              - listitem [ref=e434]:
                - link " Period Close" [ref=e435] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/period-close
                  - generic [ref=e436]: 
                  - generic [ref=e437]: Period Close
              - listitem [ref=e438]:
                - link " Fiscal Years" [ref=e439] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/fiscal-years
                  - generic [ref=e440]: 
                  - generic [ref=e441]: Fiscal Years
              - listitem [ref=e442]:
                - link " Defaults" [ref=e443] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/defaults
                  - generic [ref=e444]: 
                  - generic [ref=e445]: Defaults
              - listitem [ref=e446]:
                - link " Opening Balances" [ref=e447] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/opening-balances
                  - generic [ref=e448]: 
                  - generic [ref=e449]: Opening Balances
              - listitem [ref=e450]:
                - link " Integrations" [ref=e451] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/integrations
                  - generic [ref=e452]: 
                  - generic [ref=e453]: Integrations
              - listitem [ref=e454]:
                - link " Posting" [ref=e455] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/posting
                  - generic [ref=e456]: 
                  - generic [ref=e457]: Posting
              - listitem [ref=e458]:
                - link " Setup Status" [ref=e459] [cursor=pointer]:
                  - /url: portal/pages/finance/gl/setup-status
                  - generic [ref=e460]: 
                  - generic [ref=e461]: Setup Status
      - listitem [ref=e462]:
        - button "Reports & Analytics " [ref=e463] [cursor=pointer]:
          - generic [ref=e464]: Reports & Analytics
          - generic [ref=e465]: 
        - list:
          - listitem [ref=e466]:
            - generic [ref=e467] [cursor=pointer]:
              - generic [ref=e468]: 
              - generic [ref=e469]: Sales
              - generic [ref=e470]: 
            - list:
              - listitem [ref=e471]:
                - link " Sales Reports" [ref=e472] [cursor=pointer]:
                  - /url: portal/pages/reports/sales-reports
                  - generic [ref=e473]: 
                  - generic [ref=e474]: Sales Reports
          - listitem [ref=e475]:
            - generic [ref=e476] [cursor=pointer]:
              - generic [ref=e477]: 
              - generic [ref=e478]: Procurement
              - generic [ref=e479]: 
            - list:
              - listitem [ref=e480]:
                - link " Supplier Performance" [ref=e481] [cursor=pointer]:
                  - /url: portal/pages/reports/supplier-performance
                  - generic [ref=e482]: 
                  - generic [ref=e483]: Supplier Performance
              - listitem [ref=e484]:
                - link " PO Summary & Spend" [ref=e485] [cursor=pointer]:
                  - /url: portal/pages/reports/po-reports
                  - generic [ref=e486]: 
                  - generic [ref=e487]: PO Summary & Spend
              - listitem [ref=e488]:
                - link " Approval Backlog (All)" [ref=e489] [cursor=pointer]:
                  - /url: portal/pages/reports/pending-approvals
                  - generic [ref=e490]: 
                  - generic [ref=e491]: Approval Backlog (All)
          - listitem [ref=e492]:
            - generic [ref=e493] [cursor=pointer]:
              - generic [ref=e494]: 
              - generic [ref=e495]: Inventory & Warehouse
              - generic [ref=e496]: 
            - list:
              - listitem [ref=e497]:
                - link " Stock Levels & Valuation" [ref=e498] [cursor=pointer]:
                  - /url: portal/pages/reports/inventory-reports
                  - generic [ref=e499]: 
                  - generic [ref=e500]: Stock Levels & Valuation
              - listitem [ref=e501]:
                - link " Master Product Ledger" [ref=e502] [cursor=pointer]:
                  - /url: portal/pages/inventory/master-product-ledger
                  - generic [ref=e503]: 
                  - generic [ref=e504]: Master Product Ledger
              - listitem [ref=e505]:
                - link "GRN Variance" [ref=e506] [cursor=pointer]:
                  - /url: portal/pages/reports/grn-variance
          - listitem [ref=e508]:
            - generic [ref=e509] [cursor=pointer]:
              - generic [ref=e510]: 
              - generic [ref=e511]: Finance
              - generic [ref=e512]: 
            - list:
              - listitem [ref=e513]:
                - link "Invoice Aging & Payments" [ref=e514] [cursor=pointer]:
                  - /url: portal/pages/reports/finance-reports
              - listitem [ref=e516]:
                - link " Master Payables Ledger" [ref=e517] [cursor=pointer]:
                  - /url: portal/pages/finance/master-ledger
                  - generic [ref=e518]: 
                  - generic [ref=e519]: Master Payables Ledger
              - listitem [ref=e520]:
                - link " Customer Ledger" [ref=e521] [cursor=pointer]:
                  - /url: portal/pages/finance/customer-ledger
                  - generic [ref=e522]: 
                  - generic [ref=e523]: Customer Ledger
              - listitem [ref=e524]:
                - link " Exchange Differences" [ref=e525] [cursor=pointer]:
                  - /url: portal/pages/finance/exchange-differences
                  - generic [ref=e526]: 
                  - generic [ref=e527]: Exchange Differences
          - listitem [ref=e528]:
            - generic [ref=e529] [cursor=pointer]:
              - generic [ref=e530]: 
              - generic [ref=e531]: Audit & Compliance
              - generic [ref=e532]: 
            - list:
              - listitem [ref=e533]:
                - link " Audit Trail" [ref=e534] [cursor=pointer]:
                  - /url: portal/pages/reports/audit-trail
                  - generic [ref=e535]: 
                  - generic [ref=e536]: Audit Trail
              - listitem [ref=e537]:
                - link " User Activity" [ref=e538] [cursor=pointer]:
                  - /url: portal/pages/reports/user-activity
                  - generic [ref=e539]: 
                  - generic [ref=e540]: User Activity
      - listitem [ref=e541]:
        - button "Administration " [ref=e542] [cursor=pointer]:
          - generic [ref=e543]: Administration
          - generic [ref=e544]: 
        - list:
          - listitem [ref=e545]:
            - generic [ref=e546] [cursor=pointer]:
              - generic [ref=e547]: 
              - generic [ref=e548]: Users & Access
              - generic [ref=e549]: 
            - list:
              - listitem [ref=e550]:
                - link " Users" [ref=e551] [cursor=pointer]:
                  - /url: portal/pages/users
                  - generic [ref=e552]: 
                  - generic [ref=e553]: Users
              - listitem [ref=e554]:
                - link " Roles" [ref=e555] [cursor=pointer]:
                  - /url: portal/pages/admin/roles
                  - generic [ref=e556]: 
                  - generic [ref=e557]: Roles
          - listitem [ref=e558]:
            - generic [ref=e559] [cursor=pointer]:
              - generic [ref=e560]: 
              - generic [ref=e561]: Master Data
              - generic [ref=e562]: 
            - list:
              - listitem [ref=e563]:
                - link " Countries" [ref=e564] [cursor=pointer]:
                  - /url: portal/pages/countries
                  - generic [ref=e565]: 
                  - generic [ref=e566]: Countries
              - listitem [ref=e567]:
                - link " Cities" [ref=e568] [cursor=pointer]:
                  - /url: portal/pages/cities/cities-list
                  - generic [ref=e569]: 
                  - generic [ref=e570]: Cities
          - listitem [ref=e571]:
            - generic [ref=e572] [cursor=pointer]:
              - generic [ref=e573]: 
              - generic [ref=e574]: Settings
              - generic [ref=e575]: 
            - list:
              - listitem [ref=e576]:
                - generic [ref=e577] [cursor=pointer]:
                  - generic [ref=e578]: 
                  - generic [ref=e579]: Organization
                  - generic [ref=e580]: 
                - list:
                  - listitem [ref=e581]:
                    - link " Setup Wizard" [ref=e582] [cursor=pointer]:
                      - /url: portal/pages/onboarding/setup
                      - generic [ref=e583]: 
                      - generic [ref=e584]: Setup Wizard
                  - listitem [ref=e585]:
                    - link " Default Data" [ref=e586] [cursor=pointer]:
                      - /url: portal/pages/onboarding/default-data
                      - generic [ref=e587]: 
                      - generic [ref=e588]: Default Data
                  - listitem [ref=e589]:
                    - link " Data Import" [ref=e590] [cursor=pointer]:
                      - /url: portal/pages/settings/import
                      - generic [ref=e591]: 
                      - generic [ref=e592]: Data Import
                  - listitem [ref=e593]:
                    - link " Document Templates" [ref=e594] [cursor=pointer]:
                      - /url: portal/pages/onboarding/document-templates
                      - generic [ref=e595]: 
                      - generic [ref=e596]: Document Templates
                  - listitem [ref=e597]:
                    - link " Email Templates" [ref=e598] [cursor=pointer]:
                      - /url: portal/pages/onboarding/email-templates
                      - generic [ref=e599]: 
                      - generic [ref=e600]: Email Templates
                  - listitem [ref=e601]:
                    - link " Sample Data" [ref=e602] [cursor=pointer]:
                      - /url: portal/pages/onboarding/sample-data
                      - generic [ref=e603]: 
                      - generic [ref=e604]: Sample Data
              - listitem [ref=e605]:
                - generic [ref=e606] [cursor=pointer]:
                  - generic [ref=e607]: 
                  - generic [ref=e608]: Sales & Fulfilment
                  - generic [ref=e609]: 
                - list:
                  - listitem [ref=e610]:
                    - link " Sale Order Settings" [ref=e611] [cursor=pointer]:
                      - /url: portal/pages/sale-order-settings
                      - generic [ref=e612]: 
                      - generic [ref=e613]: Sale Order Settings
                  - listitem [ref=e614]:
                    - link " Lead Time Defaults" [ref=e615] [cursor=pointer]:
                      - /url: portal/pages/lead-time-defaults
                      - generic [ref=e616]: 
                      - generic [ref=e617]: Lead Time Defaults
                  - listitem [ref=e618]:
                    - link " Rejection Reasons" [ref=e619] [cursor=pointer]:
                      - /url: portal/pages/sales/rejection-reasons
                      - generic [ref=e620]: 
                      - generic [ref=e621]: Rejection Reasons
                  - listitem [ref=e622]:
                    - link " Lead Management Settings" [ref=e623] [cursor=pointer]:
                      - /url: portal/pages/crm/settings
                      - generic [ref=e624]: 
                      - generic [ref=e625]: Lead Management Settings
              - listitem [ref=e626]:
                - generic [ref=e627] [cursor=pointer]:
                  - generic [ref=e628]: 
                  - generic [ref=e629]: Finance Setup
                  - generic [ref=e630]: 
                - list:
                  - listitem [ref=e631]:
                    - link " Tax Codes" [ref=e632] [cursor=pointer]:
                      - /url: portal/pages/finance-setup/tax-codes
                      - generic [ref=e633]: 
                      - generic [ref=e634]: Tax Codes
                  - listitem [ref=e635]:
                    - link " Currencies" [ref=e636] [cursor=pointer]:
                      - /url: portal/pages/finance-setup/currencies
                      - generic [ref=e637]: 
                      - generic [ref=e638]: Currencies
                  - listitem [ref=e639]:
                    - link " Exchange Rates" [ref=e640] [cursor=pointer]:
                      - /url: portal/pages/finance-setup/exchange-rates
                      - generic [ref=e641]: 
                      - generic [ref=e642]: Exchange Rates
                  - listitem [ref=e643]:
                    - link " Currency Configuration" [ref=e644] [cursor=pointer]:
                      - /url: portal/pages/finance-setup/currency-configuration
                      - generic [ref=e645]: 
                      - generic [ref=e646]: Currency Configuration
              - listitem [ref=e647]:
                - generic [ref=e648] [cursor=pointer]:
                  - generic [ref=e649]: 
                  - generic [ref=e650]: Documents
                  - generic [ref=e651]: 
                - list:
                  - listitem [ref=e652]:
                    - link " Purchase Order Templates" [ref=e653] [cursor=pointer]:
                      - /url: portal/pages/po-document-template
                      - generic [ref=e654]: 
                      - generic [ref=e655]: Purchase Order Templates
              - listitem [ref=e656]:
                - generic [ref=e657] [cursor=pointer]:
                  - generic [ref=e658]: 
                  - generic [ref=e659]: System
                  - generic [ref=e660]: 
                - list:
                  - listitem [ref=e661]:
                    - link " Modules" [ref=e662] [cursor=pointer]:
                      - /url: portal/pages/settings/modules
                      - generic [ref=e663]: 
                      - generic [ref=e664]: Modules
                  - listitem [ref=e665]:
                    - link " Data Import" [ref=e666] [cursor=pointer]:
                      - /url: portal/pages/settings/import
                      - generic [ref=e667]: 
                      - generic [ref=e668]: Data Import
          - listitem [ref=e669]:
            - generic [ref=e670] [cursor=pointer]:
              - generic [ref=e671]: 
              - generic [ref=e672]: Workflow Engine
              - generic [ref=e673]: 
            - list:
              - listitem [ref=e674]:
                - link " Workflow Definitions" [ref=e675] [cursor=pointer]:
                  - /url: portal/pages/workflow-admin/workflows
                  - generic [ref=e676]: 
                  - generic [ref=e677]: Workflow Definitions
              - listitem [ref=e678]:
                - link " New Workflow" [ref=e679] [cursor=pointer]:
                  - /url: portal/pages/workflow-admin/workflows/new
                  - generic [ref=e680]: 
                  - generic [ref=e681]: New Workflow
  - generic [ref=e682]:
    - generic [ref=e685]:
      - toolbar "Commands" [ref=e686]:
        - button "Refresh" [disabled] [ref=e688]
      - generic [ref=e696]:
        - generic [ref=e698]:
          - generic [ref=e699]:
            - heading " Get started" [level=2] [ref=e700]:
              - generic [ref=e701]: 
              - text: Get started
            - generic [ref=e702]: 6 of 8 done
          - progressbar "6 of 8 steps done" [ref=e703]
          - list [ref=e705]:
            - listitem [ref=e706]:
              - generic [aria-hidden] [ref=e707]: 
              - generic [ref=e708]:
                - generic [ref=e709]: Complete the setup wizard
                - generic [ref=e710]: Country, chart of accounts, taxes and defaults.
            - listitem [ref=e711]:
              - generic [aria-hidden] [ref=e712]: 
              - generic [ref=e713]:
                - generic [ref=e714]: Add your first customer
                - generic [ref=e715]: Customers you sell to.
            - listitem [ref=e716]:
              - generic [aria-hidden] [ref=e717]: 
              - generic [ref=e718]:
                - generic [ref=e719]: Add your first product
                - generic [ref=e720]: The items you buy, stock and sell.
            - listitem [ref=e721]:
              - generic [aria-hidden] [ref=e722]: 
              - generic [ref=e723]:
                - generic [ref=e724]: Add your first supplier
                - generic [ref=e725]: The vendors you buy from.
            - listitem [ref=e726]:
              - generic [aria-hidden] [ref=e727]: 
              - generic [ref=e728]:
                - link "Create your first sale order" [ref=e729] [cursor=pointer]:
                  - /url: portal/pages/sales/orders
                - generic [ref=e730]: Take an order from a customer.
              - generic [ref=e731]:
                - link "Do this now " [ref=e732] [cursor=pointer]:
                  - /url: portal/pages/sales/orders
                  - text: Do this now
                  - generic [ref=e733]: 
                - button "Mark Create your first sale order as done" [ref=e734] [cursor=pointer]: Mark done
            - listitem [ref=e735]:
              - generic [aria-hidden] [ref=e736]: 
              - generic [ref=e737]:
                - generic [ref=e738]: Create your first purchase order
                - generic [ref=e739]: Order stock from a supplier.
            - listitem [ref=e740]:
              - generic [aria-hidden] [ref=e741]: 
              - generic [ref=e742]:
                - generic [ref=e743]: Invite your team members
                - generic [ref=e744]: Add the people who will work in the system.
            - listitem [ref=e745]:
              - generic [aria-hidden] [ref=e746]: 
              - generic [ref=e747]:
                - link "Import your existing data" [ref=e748] [cursor=pointer]:
                  - /url: portal/pages/settings/import
                - generic [ref=e749]: Bring customers, products and opening balances from a spreadsheet.
              - generic [ref=e750]:
                - link "Do this now " [ref=e751] [cursor=pointer]:
                  - /url: portal/pages/settings/import
                  - text: Do this now
                  - generic [ref=e752]: 
                - button "Mark Import your existing data as done" [ref=e753] [cursor=pointer]: Mark done
          - button "I'll handle this myself" [ref=e756] [cursor=pointer]
        - generic [ref=e759]:
          - generic [ref=e760]: Friday, 18 December 2026
          - heading "Supply Chain Dashboard" [level=1] [ref=e761]
    - generic [ref=e792]:
      - text: All Rights Reserved To
      - link "Loading" [ref=e793] [cursor=pointer]:
        - /url: https://primeng.org/
```

# Test source

```ts
  40  |     st.c = await approvedPo([{ pKey: 'P3', qty: 30, price: 45 }]);    // M-07
  41  |     st.an = await poNo(st.a.po); st.bn = await poNo(st.b.po); st.cn = await poNo(st.c.po);
  42  |     writeFileSync(SF, JSON.stringify(st));
  43  | });
  44  | 
  45  | test('M-07 expired date on a GRN line is refused before any stock is posted', async ({ page }) => {
  46  |     await openGrnCreate(page, st.cn);
  47  |     await fillGrnLine(page, 30, 'BO-EXP-1', '01 Jan 2026');
  48  |     await page.getByRole('button', { name: 'Create GRN' }).click();
  49  |     await page.waitForTimeout(6000);
  50  |     const created = /grn\/[0-9a-f-]{36}/.test(page.url()) || (await toast(page).allInnerTexts()).join(' ').includes('GRN Created');
  51  |     console.log('M-07 draft with past expiry accepted at create:', created);
  52  |     let stage = 'create';
  53  |     if (created) {
  54  |         const l = okr(await as('admin', 'GET', 'grns?poUuid=' + st.c.po), 'list').data ?? [];
  55  |         const g = (okr(await as('admin', 'GET', 'grns?poUuid=' + st.c.po), 'list').data ?? [])[0]?.uuid;
  56  |         const gd = okr(await as('admin', 'GET', 'grns/' + g), 'g');
  57  |         const lu = gd.lines[0].uuid;
  58  |         const patch = await as('admin', 'PATCH', 'grns/' + g + '/lines/' + lu, { variantUuid: d.products.P3.variantUuid, qtyReceived: 30, qtyAccepted: 30, qtyRejected: 0, batchNumber: 'BO-EXP-1', expiryDate: '2026-01-01', unitCost: 45, qcResult: 'PASS' });
  59  |         console.log('M-07 line patch', patch.status, JSON.stringify(patch.body).slice(0, 200));
  60  |         stage = 'line-save';
  61  |         if (patch.status < 300) {
  62  |             const sub = await as('admin', 'POST', 'grns/' + g + '/submit'); stage = 'submit'; console.log('M-07 submit', sub.status, JSON.stringify(sub.body).slice(0, 200));
  63  |             if (sub.status < 300) {
  64  |                 await as('wh', 'POST', 'grns/' + g + '/lines/' + lu + '/inspect', { inspectionResult: 'Pass', qtyAccepted: 30, qtyRejected: 0 });
  65  |                 const qc = await as('wh', 'POST', 'grns/' + g + '/qc-confirm', { qcNotes: 'x' }); stage = 'qc'; console.log('M-07 qc', qc.status, JSON.stringify(qc.body).slice(0, 200));
  66  |                 if (qc.status < 300) { const ap = await as('inv', 'POST', 'grns/' + g + '/approve', { qcPassed: true }); stage = 'approve'; console.log('M-07 approve', ap.status, JSON.stringify(ap.body).slice(0, 300)); expect(ap.status).toBeGreaterThanOrEqual(400); }
  67  |             } else { expect(sub.status).toBeGreaterThanOrEqual(400); }
  68  |         }
  69  |     }
  70  |     console.log('M-07 refused/ended at stage:', stage);
  71  |     expect(await batches('P3')).toHaveLength(0);
  72  | });
  73  | 
  74  | test('M-04 GRN: batch and expiry are required for a medicine, then saved', async ({ page }) => {
  75  |     await openGrnCreate(page, st.an);
  76  |     await expect(page.locator('.lines-table-wrap tbody tr').first()).toContainText('BO Amoxil');
  77  |     await expect(page.getByTestId('grn-batch-required')).toBeVisible();   // UI flags batch as required before typing it
  78  |     await fillGrnLine(page, 100, 'BO-M4', '30 Dec 2027');
  79  |     await page.getByRole('button', { name: 'Create GRN' }).click();
  80  |     await expect(page).toHaveURL(/grn\/[0-9a-f-]{36}/, { timeout: 90_000 });
  81  |     st.grn1 = page.url().split('/').pop();
  82  |     const g = okr(await as('admin', 'GET', `grns/${st.grn1}`), 'g');
  83  |     expect(g.status).toBe('DRAFT');
  84  |     expect(g.lines[0].batchNumber).toBe('BO-M4');
  85  |     expect(String(g.lines[0].expiryDate)).toMatch(/^2027-12-(29|30)/);
  86  |     st.line1 = g.lines[0].uuid; writeFileSync(SF, JSON.stringify(st));
  87  | });
  88  | test('M-05 GRN cannot skip QC: no stock after submit, none after QC confirm, stock only after final approval', async ({ page, browser }) => {
  89  |     const status0 = okr(await as('admin', 'GET', `grns/${st.grn1}`), 'g').status;   // resumable
  90  |     if (status0 === 'DRAFT') {
  91  |         okr(await as('admin', 'PATCH', `grns/${st.grn1}/lines/${st.line1}`, { variantUuid: d.products.P1.variantUuid, qtyReceived: 100, qtyAccepted: 100, qtyRejected: 0, batchNumber: 'BO-M4', expiryDate: '2027-12-30', unitCost: 60, qcResult: 'PASS' }), 'line');
  92  |         await page.goto(`/portal/pages/warehouse/grn/${st.grn1}`);
  93  |         await page.getByRole('button', { name: /Submit for QC/ }).click({ timeout: 90_000 });
  94  |         await expect(page.locator('body')).toContainText(/Pending QC|PENDING_QC/i, { timeout: 90_000 });
  95  |         expect(await qtyOf('P1', 'BO-M4')).toBe(0);
  96  |     }
  97  |     if (status0 === 'DRAFT' || status0 === 'PENDING_QC') {
  98  |         okr(await as('wh', 'POST', `grns/${st.grn1}/lines/${st.line1}/inspect`, { inspectionResult: 'Pass', qtyAccepted: 100, qtyRejected: 0 }), 'inspect');
  99  |         const wh = await pageFor(browser, 'bo-wh@e2epharmacy.test');
  100 |         await wh.goto(`/portal/pages/warehouse/grn/${st.grn1}`);
  101 |         await wh.getByRole('button', { name: /QC Confirm/ }).click({ timeout: 90_000 });
  102 |         await wh.getByRole('button', { name: 'Confirm QC Pass' }).click();
  103 |         await expect.poll(async () => okr(await as('admin', 'GET', `grns/${st.grn1}`), 'g').status, { timeout: 90_000 }).toBe('PENDING_APPROVAL');
  104 |         expect(await qtyOf('P1', 'BO-M4')).toBe(0);                              // QC pass alone adds no stock
  105 |         await wh.context().close();
  106 |     }
  107 |     if (status0 !== 'APPROVED') {
  108 |         const inv = await pageFor(browser, 'bo-inv@e2epharmacy.test');
  109 |         await inv.goto(`/portal/pages/warehouse/grn/${st.grn1}`);
  110 |         await inv.getByRole('button', { name: /Approve GRN/ }).click({ timeout: 90_000 });
  111 |         await inv.getByRole('button', { name: 'Approve & Post Stock' }).click();
  112 |         await expect.poll(async () => okr(await as('admin', 'GET', `grns/${st.grn1}`), 'g').status, { timeout: 90_000 }).toBe('APPROVED');
  113 |         await inv.context().close();
  114 |     }
  115 |     await expect.poll(() => qtyOf('P1', 'BO-M4'), { timeout: 60_000 }).toBeGreaterThanOrEqual(1);
  116 |     const b = (await batches('P1')).find(x => x.batchNumber === 'BO-M4')!;
  117 |     expect(String(b.expiryDate)).toMatch(/^2027-12-(29|30)/);
  118 | });
  119 | 
  120 | test('M-06 QC reject: nothing is stocked and the reason is kept', async ({ page, browser }) => {
  121 |     const existing = (okr(await as('admin', 'GET', 'grns?poUuid=' + st.b.po), 'list').data as any[])[0];
  122 |     let g = existing?.uuid as string;
  123 |     if (!g) {
  124 |         g = okr(await as('admin', 'POST', 'grns', { poUuid: st.b.po, warehouseUuid: d.wh1.uuid, receivedAt: new Date().toISOString(), receivedDate: new Date().toISOString(), lines: [{ poLineUuid: st.b.poLines[0].uuid, qtyReceived: 40, qtyAccepted: 40, qtyRejected: 0, batchNumber: 'BO-REJ', expiryDate: day(200) }] }), 'grn2');
  125 |         const lu = okr(await as('admin', 'GET', 'grns/' + g), 'g').lines[0].uuid;
  126 |         await readyGrn(g, 'P2', { uuid: lu, qty: 40, batch: 'BO-REJ', expiry: day(200), cost: 40 });
  127 |         okr(await as('admin', 'POST', 'grns/' + g + '/submit'), 'submit');
  128 |     }
  129 |     if (existing?.status !== 'REJECTED') {
  130 |         const wh = await pageFor(browser, 'bo-wh@e2epharmacy.test');
  131 |         await wh.goto('/portal/pages/warehouse/grn/' + g);
  132 |         await wh.getByRole('button', { name: /QC Reject/ }).click({ timeout: 90_000 });
  133 |         await wh.locator('p-dialog textarea').fill('Damaged packaging - BO reject reason');
  134 |         await wh.locator('p-dialog button:has-text("Reject")').last().click();
  135 |         await expect.poll(async () => okr(await as('admin', 'GET', 'grns/' + g), 'g').status, { timeout: 90_000 }).toBe('REJECTED');
  136 |         await wh.context().close();
  137 |     }
  138 |     const got = okr(await as('admin', 'GET', 'grns/' + g), 'g');
  139 |     expect(got.status).toBe('REJECTED');
> 140 |     expect.soft(JSON.stringify(got), 'BO-2: QC reject reason is kept on the GRN').toContain('Damaged packaging - BO reject reason');
      |                                                                                   ^ Error: BO-2: QC reject reason is kept on the GRN
  141 |     expect(await qtyOf('P2', 'BO-REJ')).toBe(0);
  142 | });
  143 | 
```