import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import type { PricingSummary } from './purchase-pricing.service';

const BASE = environment.apiUrl;

// ── Shared wrappers ───────────────────────────────────────────────────────────

export interface ApiResponse<T = null> {
  success: boolean;
  message: string;
  result: T;
}

export interface PaginatedResponse<T> {
  data: T[];
  totalRecords: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

// ═══════════════════════════════════════════════════════════════════════════════
// PURCHASE REQUISITION
// ═══════════════════════════════════════════════════════════════════════════════

export interface CreatePrLineRequest {
  productId?: string;
  itemDescription: string;
  specification?: string;
  unitOfMeasure?: string;
  quantity: number;
  estimatedUnitPrice: number;
  preferredSupplierId?: string;
  requiresQuotation: boolean;
  requiredDate?: string;
  lineNotes?: string;
  budgetCode?: string;
}

export interface CreatePrRequest {
  prTitle: string;
  department?: string;
  requestedDate: string;
  priority?: string;
  prType?: string;
  requiresQuotation?: boolean;
  justification?: string;
  warehouseUuid?: string;
  notes?: string;
  lines: CreatePrLineRequest[];
  // Client-generated id so attachments uploaded before save can be linked via the same
  // DocumentId — becomes the PR's own UUID on save.
  prUuid?: string;
}

export interface PatchPrRequest {
  prTitle?: string;
  department?: string;
  requestedDate?: string;
  priority?: string;
  prType?: string;
  requiresQuotation?: boolean;
  justification?: string;
  warehouseUuid?: string;
  clearWarehouse?: boolean;
  notes?: string;
  lines?: CreatePrLineRequest[];
}

export interface PrListFilter {
  status?: string;
  department?: string;
  requesterId?: number;
  dateFrom?: string;
  dateTo?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface PrListItemModel {
  uuid: string;
  prNumber: string;
  prTitle: string;
  department?: string;
  status: string;
  requestedDate: string;
  estimatedTotal: number;
  requesterId: number;
  createdDate: string;
}

export interface PrLineModel {
  uuid: string;
  lineNo: number;
  // Holds the selected variant's uuid (legacy field name, predates PV-001 variants).
  productId?: string;
  // Resolved display fields — batch-resolved server-side, absent if productId is unset.
  productUuid?: string;
  variantSku?: string;
  variantName?: string;
  productName?: string;
  productImageUrl?: string;
  itemDescription: string;
  specification?: string;
  unitOfMeasure?: string;
  quantity: number;
  estimatedUnitPrice: number;
  lineTotal: number;
  preferredSupplierId?: string;
  requiresQuotation: boolean;
  quotationStatus?: string;
  lineStatus?: string;
  requiredDate?: string;
  lineNotes?: string;
  budgetCode?: string;
  disbursedQty: number;
}

export interface LinkedAwardedQuotationInfo {
  quotationNumber: string;
  awardedSupplierId: string;
  awardedSupplierName: string;
}

export interface PrDetailModel {
  uuid: string;
  prNumber: string;
  prTitle: string;
  department?: string;
  requesterId: number;
  requestedDate: string;
  priority?: string;
  prType?: string;
  requiresQuotation: boolean;
  justification?: string;
  estimatedTotal: number;
  warehouseUuid?: string;
  status: string;
  approvedBy?: number;
  approvedAt?: string;
  rejectionReason?: string;
  notes?: string;
  createdDate: string;
  createdBy: number;
  linkedAwardedQuotation?: LinkedAwardedQuotationInfo;
  lines: PrLineModel[];
}

export interface ConvertPrToPoRequest {
  supplierId: string;
  supplierName: string;
  deliveryDate?: string;
  notes?: string;
}

export interface PrLineVendorAssignment {
  prLineUuid: string;
  supplierId: string;
  supplierName: string;
}

export interface ConvertPrSplitRequest {
  lines: PrLineVendorAssignment[];
  deliveryDate?: string;
  notes?: string;
}

// ═══════════════════════════════════════════════════════════════════════════════
// QUOTATION / RFQ
// ═══════════════════════════════════════════════════════════════════════════════

export interface CreateQuotationLineRequest {
  sourcePrLineUuid?: string;
  sourcePoLineUuid?: string;
  productId?: string;
  itemDescription: string;
  specification?: string;
  unitOfMeasure?: string;
  quantity: number;
  requiredDate?: string;
  lineNotes?: string;
  budgetCode?: string;
}

export interface CreateQuotationRequest {
  title: string;
  sourceType: string;
  sourceId?: string;
  dueDate?: string;
  notes?: string;
  lines: CreateQuotationLineRequest[];
  // Client-generated id so attachments uploaded before save can be linked via the same
  // DocumentId — becomes the Quotation's own UUID on save.
  quotationUuid?: string;
}

export interface PatchQuotationRequest {
  title?: string;
  dueDate?: string;
  notes?: string;
  lines?: CreateQuotationLineRequest[];
}

export interface InviteSupplierRequest {
  supplierId: string;
  supplierName: string;
}

export interface SendQuotationRequest {
  suppliers: InviteSupplierRequest[];
}

export interface SupplierContactPairRequest {
  supplierId: string;
  supplierName: string;
  contactId: number;
  supplierEmail?: string;
  contactMobileNumber?: string;
}

export interface SendWithLinkRequest {
  suppliers: SupplierContactPairRequest[];
}

export interface GeneratedLinkModel {
  supplierId: string;
  contactId: number;
  linkUrl: string;
  expiresAt: string;
}

export interface SendWithLinkResult {
  links: GeneratedLinkModel[];
  emailWarning?: string;
  whatsAppWarning?: string;
}

export interface VendorResponseLineRequest {
  quotationLineUuid: string;
  netUnitPrice: number;
  quantity: number;
  leadTimeDays?: number;
  notes?: string;
  canSupply: boolean;
}

export interface RecordVendorResponseRequest {
  supplierId: string;
  supplierName: string;
  responseDate?: string;
  notes?: string;
  lines: VendorResponseLineRequest[];
}

export interface AwardQuotationRequest {
  vendorResponseUuid: string;
}

export interface QuotationListFilter {
  status?: string;
  sourceType?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface QuotationListItemModel {
  uuid: string;
  quotationNumber: string;
  title: string;
  sourceType: string;
  sourceId?: string;
  status: string;
  dueDate?: string;
  responseCount: number;
  createdDate: string;
}

export interface QuotationLineModel {
  uuid: string;
  lineNo: number;
  sourcePrLineUuid?: string;
  sourcePoLineUuid?: string;
  // Holds the selected variant's uuid (legacy field name, predates PV-001 variants).
  productId?: string;
  // Resolved display fields — batch-resolved server-side, absent if productId is unset.
  productUuid?: string;
  variantSku?: string;
  variantName?: string;
  productName?: string;
  productImageUrl?: string;
  itemDescription: string;
  specification?: string;
  unitOfMeasure?: string;
  quantity: number;
  requiredDate?: string;
  budgetCode?: string;
}

export interface QuotationInvitedSupplierModel {
  supplierId: string;
  supplierName: string;
  invitedAt: string;
}

export interface VendorResponseLineModel {
  uuid: string;
  quotationLineUuid: string;
  itemDescription: string;
  netUnitPrice: number;
  quantity: number;
  lineTotal: number;
  leadTimeDays?: number;
  notes?: string;
  canSupply: boolean;
}

export interface VendorResponseModel {
  uuid: string;
  supplierId: string;
  supplierName: string;
  status: string;
  totalAmount: number;
  responseDate?: string;
  notes?: string;
  createdDate: string;
  lines: VendorResponseLineModel[];
}

export interface RfqAccessLinkModel {
  linkId: number;
  supplierId: string;
  supplierName: string;
  contactId: number;
  supplierEmail?: string;
  status: string;
  generatedAt: string;
  expiresAt: string;
  emailSentAt?: string;
  whatsAppSentAt?: string;
  whatsAppStatus?: string;
  firstOpenedAt?: string;
  consumedAt?: string;
}

export interface QuotationDetailModel {
  uuid: string;
  quotationNumber: string;
  title: string;
  sourceType: string;
  sourceId?: string;
  status: string;
  dueDate?: string;
  notes?: string;
  cancellationReason?: string;
  createdBy: number;
  createdDate: string;
  submittedResponseCount: number;
  bidsOpenedAt?: string;
  bidsOpenedBy?: number;
  lines: QuotationLineModel[];
  invitedSuppliers: QuotationInvitedSupplierModel[];
}

// ═══════════════════════════════════════════════════════════════════════════════
// PURCHASE ORDER
// ═══════════════════════════════════════════════════════════════════════════════

export interface CreatePoLineRequest {
  sourcePrLineUuid?: string;
  variantUuid?: string;
  itemDescription: string;
  specification?: string;
  unitOfMeasure?: string;
  quantity: number;
  unitPrice: number;
  // RC-004 — accepted volume-discount suggestion, stored for reference only.
  lineDiscountPct?: number;
  requiredDate?: string;
  lineNotes?: string;
  budgetCode?: string;
  warehouseId?: string;
  warehouseName?: string;
  requiresInspection?: boolean;
  // A45 — price provenance (0 Manual, 1 Pricelist, 2 Override, 3 RFQ). The server re-validates it (D-10).
  priceSource?: number;
  systemResolvedPrice?: number;
  supplierPricelistUuid?: string;
  priceOverrideReason?: string;
}

export interface CreatePoRequest {
  supplierId: string;
  supplierName: string;
  prIds?: string[];
  lines?: CreatePoLineRequest[];
  deliveryDate?: string;
  deliveryWarehouseId?: string;
  deliveryWarehouseName?: string;
  title?: string;
  notes?: string;
  internalNotes?: string;
  // Client-generated id so attachments uploaded before save can be linked via the same
  // DocumentId — becomes the PO's own UUID on save.
  poUuid?: string;
  /** A46 C1 — yyyy-MM-dd; omitted = today on the server. Only editable while DRAFT. */
  orderDate?: string;
  /** A35 — the PO currency (global lookups.Currencies id); omitted = supplier default → purchase base (D-14). */
  currencyId?: string;
  // A31-C3/C9 — one of the backend's PurchaseOrderSources values (e.g. "PRODUCTION"). Defaults to
  // MANUAL server-side when left unset, matching every caller before this addendum.
  source?: string;
}

/** A46-0152: what a PO edit did to each line's price (top-level `pricing` of the PATCH response). */
export interface PoPricingOffer {
  kind: 'KEEP_OR_UPDATE' | 'KEEP_OR_APPLY';
  systemPrice: number;
  yourPrice: number;
  qty: number;
}
export interface PoPricingLine {
  lineUuid: string;
  lineNo: number;
  priceSource: number;
  priceSourceName: string;
  unitPrice: number;
  systemResolvedPrice?: number | null;
  resolvedChanged: boolean;
  warning?: string | null;
  currencyMismatchWarning: boolean;
  offer?: PoPricingOffer | null;
}
export interface PoPricingResult {
  lines: PoPricingLine[];
  pricedCount: number;
  unpricedCount: number;
  warnings: string[];
}

export interface PatchPoRequest {
  /** A46 C1 — yyyy-MM-dd (DRAFT only; the server answers 400 otherwise). */
  orderDate?: string;
  supplierName?: string;
  supplierId?: string;
  title?: string;
  deliveryDate?: string;
  deliveryWarehouseId?: string;
  deliveryWarehouseName?: string;
  notes?: string;
  lines?: CreatePoLineRequest[];
  /** A35 — changeable until the PO is approved (the rate locks then). */
  currencyId?: string;
}

export interface PoListFilter {
  status?: string;
  supplierId?: string;
  dateFrom?: string;
  dateTo?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface PoListItemModel {
  uuid: string;
  poNumber: string;
  title?: string;
  supplierId: string;
  supplierName: string;
  status: string;
  totalAmount: number;
  deliveryDate?: string;
  createdDate: string;
  // A35 (API-CONTRACT.md §6) — optional for older servers.
  currencyCode?: string | null;
  totalAmountBase?: number | null;
}

export interface PoSearchItemModel {
  uuid: string;
  poNumber: string;
  supplierName: string;
  status: string;
  grandTotal: number;
  currency?: string;
  qtyPending: number;
}

export interface PoLineModel {
  uuid: string;
  lineNo: number;
  sourcePrLineUuid?: string;
  variantUuid?: string;
  productUuid?: string;
  variantSku?: string;
  variantName?: string;
  productName?: string;
  productImageUrl?: string;
  itemDescription: string;
  specification?: string;
  unitOfMeasure?: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
  qtyReceived: number;
  qtyInvoiced: number;
  qtyPending: number;
  qtyPendingInvoice: number;
  requiredDate?: string;
  lineNotes?: string;
  budgetCode?: string;
  warehouseId?: string;
  warehouseName?: string;
  effectiveWarehouseId?: string;
  effectiveWarehouseName?: string;
  requiresInspection: boolean;
  // A35 — in the purchase base; null until the rate is locked at approval.
  unitPriceBase?: number | null;
  lineTotalBase?: number | null;
  // A45 — optional for older servers.
  priceSource?: number | null;
  systemResolvedPrice?: number | null;
  supplierPricelistUuid?: string | null;
  priceOverrideReason?: string | null;
  /** 'OrderDate' | 'DeliveryDate' when the server returns it; otherwise unknown (re-lookup on date change skipped). */
  pricingDateBasis?: string | null;
  // A46 C10 — server-owned: the pricelist price/currency/rate before conversion into the PO currency.
  originalCurrencyId?: string | null;
  originalCurrencyCode?: string | null;
  originalCurrencyPrice?: number | null;
  exchangeRateUsed?: number | null;
  exchangeRateDate?: string | null;
  /** A46 C10 — set when the last resolve found a price but no exchange rate to convert it. */
  currencyMismatchWarning?: boolean | null;
  pricingWarning?: string | null;
}

export interface PoDetailModel {
  uuid: string;
  poNumber: string;
  title?: string;
  supplierId: string;
  supplierName: string;
  status: string;
  totalAmount: number;
  deliveryDate?: string;
  /** A46 C1 — yyyy-MM-dd. */
  orderDate?: string;
  deliveryWarehouseId?: string;
  deliveryWarehouseName?: string;
  notes?: string;
  createdBy: number;
  createdDate: string;
  lines: PoLineModel[];
  linkedPrUuids: LinkedPrModel[];
  // A35 (API-CONTRACT.md §6, D-10..D-12) — POs have a total only (no tax/subtotal). Base fields null until APPROVED.
  currencyId?: string | null;
  currencyCode?: string | null;
  /** Units of the purchase base per 1 unit of the PO currency. */
  exchangeRate?: number | null;
  baseCurrencyId?: string | null;
  baseCurrencyCode?: string | null;
  rateLockedAt?: string | null;
  totalAmountBase?: number | null;
}

export interface LinkedPrModel {
  uuid: string;
  prNumber: string;
  prTitle: string;
}

// ═══════════════════════════════════════════════════════════════════════════════
// SERVICE
// ═══════════════════════════════════════════════════════════════════════════════

/** An item as the order screen needs it (GET api/purchase-orders/items). */
export interface OrderItem {
  variantUuid: string;
  productUuid: string;
  name: string;
  sku: string;
  barcode?: string | null;
  unit?: string | null;
  packSize?: string | null;
  specification?: string | null;
  onHand: number;
  reorderPoint?: number | null;
  reorderQty?: number | null;
  lastPrice?: number | null;
}

@Injectable({ providedIn: 'root' })
export class DemandService {
  constructor(private http: HttpClient) {}

  // ── Purchase Requisitions ─────────────────────────────────────────────────

  createPr(req: CreatePrRequest): Observable<ApiResponse<string>> {
    return this.http.post<ApiResponse<string>>(`${BASE}/requisitions`, req);
  }

  getPrs(filter: PrListFilter): Observable<ApiResponse<PaginatedResponse<PrListItemModel>>> {
    let params = new HttpParams();
    if (filter.status)      params = params.set('status',      filter.status);
    if (filter.department)  params = params.set('department',  filter.department);
    if (filter.requesterId) params = params.set('requesterId', filter.requesterId);
    if (filter.dateFrom)    params = params.set('dateFrom',    filter.dateFrom);
    if (filter.dateTo)      params = params.set('dateTo',      filter.dateTo);
    if (filter.search)      params = params.set('search',      filter.search);
    params = params.set('page',     filter.page     ?? 1);
    params = params.set('pageSize', filter.pageSize ?? 20);
    return this.http.get<ApiResponse<PaginatedResponse<PrListItemModel>>>(`${BASE}/requisitions`, { params });
  }

  getPrById(uuid: string): Observable<ApiResponse<PrDetailModel>> {
    return this.http.get<ApiResponse<PrDetailModel>>(`${BASE}/requisitions/${uuid}`);
  }

  patchPr(uuid: string, req: PatchPrRequest): Observable<ApiResponse<null>> {
    return this.http.patch<ApiResponse<null>>(`${BASE}/requisitions/${uuid}`, req);
  }

  submitPr(uuid: string): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/requisitions/${uuid}/submit`, {});
  }

  approvePr(uuid: string): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/requisitions/${uuid}/approve`, {});
  }

  rejectPr(uuid: string, rejectionReason: string): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/requisitions/${uuid}/reject`, { rejectionReason });
  }

  convertPrToSingleVendorPo(uuid: string, req: ConvertPrToPoRequest): Observable<ApiResponse<string> & { pricingSummary?: PricingSummary | null }> {
    return this.http.post<ApiResponse<string> & { pricingSummary?: PricingSummary | null }>(`${BASE}/requisitions/${uuid}/convert`, req);
  }

  convertPrToSplitPos(uuid: string, req: ConvertPrSplitRequest): Observable<ApiResponse<string[]> & { pricingSummary?: PricingSummary | null }> {
    return this.http.post<ApiResponse<string[]> & { pricingSummary?: PricingSummary | null }>(`${BASE}/requisitions/${uuid}/convert-split`, req);
  }

  // ── Quotations ────────────────────────────────────────────────────────────

  createQuotation(req: CreateQuotationRequest): Observable<ApiResponse<string>> {
    return this.http.post<ApiResponse<string>>(`${BASE}/quotations`, req);
  }

  getQuotations(filter: QuotationListFilter): Observable<ApiResponse<PaginatedResponse<QuotationListItemModel>>> {
    let params = new HttpParams();
    if (filter.status)     params = params.set('status',     filter.status);
    if (filter.sourceType) params = params.set('sourceType', filter.sourceType);
    if (filter.search)     params = params.set('search',     filter.search);
    params = params.set('page',     filter.page     ?? 1);
    params = params.set('pageSize', filter.pageSize ?? 20);
    return this.http.get<ApiResponse<PaginatedResponse<QuotationListItemModel>>>(`${BASE}/quotations`, { params });
  }

  getQuotationById(uuid: string): Observable<ApiResponse<QuotationDetailModel>> {
    return this.http.get<ApiResponse<QuotationDetailModel>>(`${BASE}/quotations/${uuid}`);
  }

  sendQuotation(uuid: string, req: SendQuotationRequest): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/quotations/${uuid}/send`, req);
  }

  sendWithLink(uuid: string, req: SendWithLinkRequest): Observable<ApiResponse<SendWithLinkResult>> {
    return this.http.post<ApiResponse<SendWithLinkResult>>(`${BASE}/quotations/${uuid}/send-with-link`, req);
  }

  recordVendorResponse(uuid: string, req: RecordVendorResponseRequest): Observable<ApiResponse<string>> {
    return this.http.post<ApiResponse<string>>(`${BASE}/quotations/${uuid}/responses`, req);
  }

  getQuotationComparison(uuid: string): Observable<ApiResponse<VendorResponseModel[]>> {
    return this.http.get<ApiResponse<VendorResponseModel[]>>(`${BASE}/quotations/${uuid}/comparison`);
  }

  openBids(uuid: string): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/quotations/${uuid}/open-bids`, {});
  }

  awardQuotation(uuid: string, req: AwardQuotationRequest): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/quotations/${uuid}/award`, req);
  }

  cancelQuotation(uuid: string, reason: string): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/quotations/${uuid}/cancel`, { reason });
  }

  getAccessLinks(uuid: string): Observable<ApiResponse<RfqAccessLinkModel[]>> {
    return this.http.get<ApiResponse<RfqAccessLinkModel[]>>(`${BASE}/quotations/${uuid}/access-links`);
  }

  resendAccessLink(uuid: string, linkId: number): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/quotations/${uuid}/access-links/${linkId}/resend`, {});
  }

  // ── Purchase Orders ───────────────────────────────────────────────────────


  createPo(req: CreatePoRequest): Observable<ApiResponse<string>> {
    return this.http.post<ApiResponse<string>>(`${BASE}/purchase-orders`, req);
  }

  getPos(filter: PoListFilter): Observable<ApiResponse<PaginatedResponse<PoListItemModel>>> {
    let params = new HttpParams();
    if (filter.status)     params = params.set('status',     filter.status);
    if (filter.supplierId) params = params.set('supplierId', filter.supplierId);
    if (filter.dateFrom)   params = params.set('dateFrom',   filter.dateFrom);
    if (filter.dateTo)     params = params.set('dateTo',     filter.dateTo);
    if (filter.search)     params = params.set('search',     filter.search);
    params = params.set('page',     filter.page     ?? 1);
    params = params.set('pageSize', filter.pageSize ?? 20);
    return this.http.get<ApiResponse<PaginatedResponse<PoListItemModel>>>(`${BASE}/purchase-orders`, { params });
  }

  /** Items to put on an order: typed text, one scanned barcode, or the variants already on it. */
  findOrderItems(by: { search?: string; barcode?: string; ids?: string[] }): Observable<ApiResponse<OrderItem[]>> {
    let params = new HttpParams();
    if (by.search)  params = params.set('search', by.search);
    if (by.barcode) params = params.set('barcode', by.barcode);
    for (const id of by.ids ?? []) params = params.append('ids', id);
    return this.http.get<ApiResponse<OrderItem[]>>(`${BASE}/purchase-orders/items`, { params });
  }

  /** What this supplier delivers and is running low. */
  lowStockOf(supplierUuid: string, supplierId?: number | null): Observable<ApiResponse<OrderItem[]>> {
    let params = new HttpParams().set('supplierUuid', supplierUuid);
    if (supplierId) params = params.set('supplierId', String(supplierId));
    return this.http.get<ApiResponse<OrderItem[]>>(`${BASE}/purchase-orders/low-stock`, { params });
  }

  searchPosForGrn(q?: string, receivableOnly?: boolean): Observable<ApiResponse<PoSearchItemModel[]>> {
    let params = new HttpParams();
    if (receivableOnly) params = params.set('status', 'receivable');
    if (q)              params = params.set('q', q);
    return this.http.get<ApiResponse<PoSearchItemModel[]>>(`${BASE}/purchase-orders/search`, { params });
  }

  getPoById(uuid: string): Observable<ApiResponse<PoDetailModel>> {
    return this.http.get<ApiResponse<PoDetailModel>>(`${BASE}/purchase-orders/${uuid}`);
  }

  // A46-0152: the PATCH also answers with a top-level `pricing` (optional - older servers omit it).
  patchPo(uuid: string, req: PatchPoRequest): Observable<ApiResponse<null> & { pricing?: PoPricingResult | null }> {
    return this.http.patch<ApiResponse<null> & { pricing?: PoPricingResult | null }>(`${BASE}/purchase-orders/${uuid}`, req);
  }

  submitPo(uuid: string): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/purchase-orders/${uuid}/submit`, {});
  }

  approvePo(uuid: string): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/purchase-orders/${uuid}/approve`, {});
  }

  rejectPo(uuid: string, reason: string): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/purchase-orders/${uuid}/reject`, { rejectionReason: reason });
  }

  sendPo(uuid: string, supplierContactMobile?: string): Observable<ApiResponse<null>> {
    return this.http.post<ApiResponse<null>>(`${BASE}/purchase-orders/${uuid}/send`, { supplierContactMobile: supplierContactMobile ?? null });
  }

  downloadPoPdf(uuid: string): Observable<Blob> {
    return this.http.get(`${BASE}/purchase-orders/${uuid}/pdf`, { responseType: 'blob' });
  }

  patchQuotation(uuid: string, req: PatchQuotationRequest): Observable<ApiResponse<null>> {
    return this.http.patch<ApiResponse<null>>(`${BASE}/quotations/${uuid}`, req);
  }
}
