import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import type { ApiResponse } from '../pages/service/auth.service';
import type { MedicineDetails } from '../shared/medicine';

// A51 Product Catalog. Super admin: api/system/product-catalog. Organization: api/product-catalog.

/** The API stores UTC and may send it without a zone; the browser would then read it as local time. */
export function asUtc(value: string | null | undefined): string | null {
  if (!value) return null;
  return /(z|[+-]\d{2}:?\d{2})$/i.test(value) ? value : `${value}Z`;
}

export interface CatalogPage<T> {
  data: T[];
  totalRecords: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface CatalogCategory {
  id: number;
  industryCode: string;
  categoryCode: string;
  categoryName: string;
  parentCategoryCode: string | null;
  description: string | null;
  iconName: string | null;
  productCount: number;
  isActive: boolean;
  sortOrder: number;
  /** D-39: setting up an organization copies this category's products by itself. */
  autoAddToNewOrganizations: boolean;
  /** The category's industry is a pharmacy one: its products carry medicine details. */
  hasMedicineFields?: boolean;
}

export interface CatalogCategoryRequest {
  industryCode: string;
  categoryCode: string;
  categoryName: string;
  parentCategoryCode: string | null;
  description: string | null;
  iconName: string | null;
  isActive: boolean;
  sortOrder: number;
  autoAddToNewOrganizations: boolean;
}

export interface CatalogProduct {
  id: number;
  catalogCategoryId: number;
  code: string;
  name: string;
  description: string | null;
  categoryName: string;
  industryCode: string;
  defaultUomCode: string;
  defaultSalePrice: number | null;
  defaultCostPrice: number | null;
  /** Printed maximum retail price, tax included, for one unit as sold (a pack). */
  mrp?: number | null;
  currencyCode: string | null;
  defaultTaxCode: string | null;
  defaultBarcode: string | null;
  brand: string | null;
  manufacturer: string | null;
  tags: string | null;
  defaultMinStock: number | null;
  defaultReorderQty: number | null;
  importCount: number;
  sourceTenantName: string | null;
  status: string;
  medicine?: MedicineDetails | null;
}

export type CatalogProductRequest = Omit<CatalogProduct, 'id' | 'categoryName' | 'industryCode' | 'importCount' | 'sourceTenantName'>;

export interface CatalogProductFilter {
  categoryId?: number | null;
  industryCode?: string | null;
  search?: string;
  status?: string;
  sortBy?: string;
  sortDesc?: boolean;
  page: number;
  pageSize: number;
}

export interface CatalogExcelResult { totalRows: number; imported: number; skipped: number; errors: string[]; }

export interface CatalogStats {
  totalCategories: number;
  totalProducts: number;
  totalImports: number;
  pendingSuggestions: number;
  topCategories: { categoryId: number; categoryName: string; industryCode: string; productCount: number; importCount: number }[];
  recentActivity: { kind: string; text: string; at: string }[];
}

export interface CatalogSuggestion {
  id: number;
  sourceOrgName: string;
  productName: string;
  productCode: string | null;
  productDescription: string | null;
  categoryCode: string | null;
  /** The organization's own category and sub-category names; empty on suggestions made before they were sent. */
  categoryName?: string | null;
  subCategoryName?: string | null;
  industryCode: string | null;
  uomCode: string | null;
  barcode: string | null;
  brand: string | null;
  suggestedCatalogCategoryId: number | null;
  status: string;
  createdAt: string;
  reviewedBy: string | null;
  reviewedAt: string | null;
  reviewNote: string | null;
  approvedCatalogProductId: number | null;
  hasPotentialDuplicate: boolean;
  duplicateMatchName: string | null;
  duplicateMatchId: number | null;
}

export interface SuggestionStats {
  pending: number;
  approvedThisMonth: number;
  rejectedThisMonth: number;
  topContributors: { orgName: string; count: number }[];
}

export interface BulkSuggestionResult { done: number; failures: string[]; }

/** A category organizations use that the catalog does not have yet. */
export interface SuggestedCategory {
  industryCode: string | null;
  categoryCode: string;
  categoryName: string;
  /** 0.8 to 1: how alike the closest catalog category's name is. */
  matchScore?: number;
  productCount: number;
  organizationCount: number;
  subCategories: { name: string; productCount: number }[];
  proposedCode: string;
  matchingCatalogCategoryId: number | null;
  matchingCatalogCategoryName: string | null;
}

export interface ApproveSuggestedCategoryRequest {
  industryCode: string | null;
  categoryCode: string;
  existingCatalogCategoryId?: number | null;
  newCategoryCode?: string | null;
  newCategoryName?: string | null;
  includeSubCategories?: boolean;
}

export interface ApproveSuggestedCategoryResult {
  catalogCategoryId: number;
  categoryCode: string;
  categoryName: string;
  created: boolean;
  subCategoriesCreated: number;
  suggestionsLinked: number;
}

/** A category that may sit under another one of the same industry. */
export interface InTree { industryCode: string; categoryCode: string; parentCategoryCode?: string | null; }

/**
 * Parents first, each followed by its children (depth 1). A category whose parent is not in the list stays at the top, so
 * nothing is ever hidden. The order within a level is the order given.
 */
export function inTreeOrder<T extends InTree>(rows: T[]): (T & { depth: number })[] {
  const key = (industry: string, code: string) => `${industry}|${code.toUpperCase()}`;
  const present = new Set(rows.map(r => key(r.industryCode, r.categoryCode)));
  const isChild = (r: T) => !!r.parentCategoryCode && present.has(key(r.industryCode, r.parentCategoryCode)) &&
    key(r.industryCode, r.parentCategoryCode) !== key(r.industryCode, r.categoryCode);
  const out: (T & { depth: number })[] = [];
  const add = (r: T, depth: number, seen: Set<string>) => {
    const k = key(r.industryCode, r.categoryCode);
    if (seen.has(k)) return;
    seen.add(k);
    out.push({ ...r, depth });
    rows.filter(c => isChild(c) && key(c.industryCode, c.parentCategoryCode!) === k).forEach(c => add(c, depth + 1, seen));
  };
  const seen = new Set<string>();
  rows.filter(r => !isChild(r)).forEach(r => add(r, 0, seen));
  rows.forEach(r => add(r, 1, seen));
  return out;
}

export interface TenantCatalogCategory {
  id: number;
  industryCode: string;
  categoryCode: string;
  categoryName: string;
  parentCategoryCode?: string | null;
  description: string | null;
  iconName: string | null;
  productCount: number;
  importedCount: number;
}

export interface CatalogIndustries {
  industries: { code: string; name: string }[];
  /** The organization's own industry, chosen in setup. */
  defaultIndustryCode: string | null;
}

export interface CatalogPreviewProduct {
  catalogProductId: number;
  code: string;
  name: string;
  description: string | null;
  brand: string | null;
  uomCode: string;
  suggestedSalePrice: number | null;
  suggestedCostPrice: number | null;
  currencyCode: string | null;
  pricesWillBeCopied: boolean;
  alreadyImported: boolean;
  tenantProductId: number | null;
  nameInUse: boolean;
  /** Sent only to an organization with the Pharmacy module. */
  medicine?: MedicineDetails | null;
}

/** A catalogue product whose details fill in a new product. */
export interface CatalogFound {
  catalogProductId: number;
  name: string;
  description: string | null;
  brand: string | null;
  uomCode: string;
  mrp: number | null;
  medicine: MedicineDetails | null;
}

/** One page of a category's preview, with the whole category's counts beside it. */
export interface CatalogPreviewPage {
  items: CatalogPreviewProduct[];
  /** How many products match the search (the whole category without one). */
  total: number;
  page: number;
  pageSize: number;
  categoryTotal: number;
  importedTotal: number;
}

export interface CatalogImportResult {
  totalSelected: number;
  imported: number;
  skipped: number;
  importedProductNames: string[];
  skippedItems: { catalogProductId: number; name: string; reason: string }[];
}

/** What the super admin sends into an organization: one catalog category, optionally narrowed. */
export interface CatalogSyncRequest {
  organizationId: string;
  catalogCategoryId: number;
  manufacturer?: string | null;
  search?: string | null;
  catalogProductIds?: number[] | null;
}

export interface CatalogSyncPreview {
  total: number;
  new: number;
  update: number;
  unchanged: number;
  /** Copies with values the organization changed, which are kept. */
  keptOwnEdits: number;
  skipped: number;
  /** Copies whose catalog price changed; the organization's price is not touched. */
  priceChanges: number;
  pricesWillBeCopied: boolean;
  /** At most 50, the ones needing a look first. */
  samples: { code: string; name: string; action: 'New' | 'Update' | 'Unchanged' | 'Skip'; note: string | null }[];
}

export interface CatalogSyncRun {
  id: number;
  organizationId: string;
  catalogCategoryId: number;
  categoryName: string;
  status: 'Queued' | 'Running' | 'Completed' | 'Failed';
  total: number;
  processed: number;
  created: number;
  updated: number;
  unchanged: number;
  skipped: number;
  messages: string[];
  requestedBy: string;
  createdAt: string;
  startedAt: string | null;
  finishedAt: string | null;
}

export interface CatalogImportHistoryRow {
  importedAt: string;
  importedBy: string;
  categoryName: string;
  productName: string;
  tenantProductId: number;
  tenantSku: string;
}

@Injectable({ providedIn: 'root' })
export class ProductCatalogAdminService {
  private readonly base = `${environment.apiUrl}/system/product-catalog`;

  constructor(private http: HttpClient) {}

  stats(): Observable<ApiResponse<CatalogStats>> {
    return this.http.get<ApiResponse<CatalogStats>>(`${this.base}/stats`);
  }

  categories(industryCode?: string | null): Observable<ApiResponse<CatalogCategory[]>> {
    const params = industryCode ? new HttpParams().set('industryCode', industryCode) : new HttpParams();
    return this.http.get<ApiResponse<CatalogCategory[]>>(`${this.base}/categories`, { params });
  }

  createCategory(body: CatalogCategoryRequest): Observable<ApiResponse<CatalogCategory>> {
    return this.http.post<ApiResponse<CatalogCategory>>(`${this.base}/categories`, body);
  }

  updateCategory(id: number, body: CatalogCategoryRequest): Observable<ApiResponse<CatalogCategory>> {
    return this.http.put<ApiResponse<CatalogCategory>>(`${this.base}/categories/${id}`, body);
  }

  deleteCategory(id: number): Observable<ApiResponse<boolean>> {
    return this.http.delete<ApiResponse<boolean>>(`${this.base}/categories/${id}`);
  }

  products(filter: CatalogProductFilter): Observable<ApiResponse<CatalogPage<CatalogProduct>>> {
    let params = new HttpParams().set('page', filter.page).set('pageSize', filter.pageSize);
    if (filter.categoryId) params = params.set('categoryId', filter.categoryId);
    if (filter.industryCode) params = params.set('industryCode', filter.industryCode);
    if (filter.search) params = params.set('search', filter.search);
    if (filter.status) params = params.set('status', filter.status);
    if (filter.sortBy) params = params.set('sortBy', filter.sortBy).set('sortDesc', !!filter.sortDesc);
    return this.http.get<ApiResponse<CatalogPage<CatalogProduct>>>(`${this.base}/products`, { params });
  }

  createProduct(body: CatalogProductRequest): Observable<ApiResponse<CatalogProduct>> {
    return this.http.post<ApiResponse<CatalogProduct>>(`${this.base}/products`, body);
  }

  updateProduct(id: number, body: CatalogProductRequest): Observable<ApiResponse<CatalogProduct>> {
    return this.http.put<ApiResponse<CatalogProduct>>(`${this.base}/products/${id}`, body);
  }

  deleteProduct(id: number): Observable<ApiResponse<boolean>> {
    return this.http.delete<ApiResponse<boolean>>(`${this.base}/products/${id}`);
  }

  restoreProduct(id: number): Observable<ApiResponse<CatalogProduct>> {
    return this.http.post<ApiResponse<CatalogProduct>>(`${this.base}/products/${id}/restore`, {});
  }

  exportCategory(categoryId: number): Observable<Blob> {
    return this.http.get(`${this.base}/products/export`, { params: new HttpParams().set('categoryId', categoryId), responseType: 'blob' });
  }

  importExcel(categoryId: number, file: File): Observable<ApiResponse<CatalogExcelResult>> {
    const form = new FormData();
    form.append('categoryId', String(categoryId));
    form.append('file', file, file.name);
    return this.http.post<ApiResponse<CatalogExcelResult>>(`${this.base}/products/import`, form);
  }

  syncManufacturers(categoryId: number): Observable<ApiResponse<string[]>> {
    return this.http.get<ApiResponse<string[]>>(`${this.base}/sync/manufacturers`, { params: new HttpParams().set('categoryId', categoryId) });
  }

  syncPreview(request: CatalogSyncRequest): Observable<ApiResponse<CatalogSyncPreview>> {
    return this.http.post<ApiResponse<CatalogSyncPreview>>(`${this.base}/sync/preview`, request);
  }

  /** 409 while a run for the organization is still going. */
  startSync(request: CatalogSyncRequest): Observable<ApiResponse<CatalogSyncRun>> {
    return this.http.post<ApiResponse<CatalogSyncRun>>(`${this.base}/sync`, request);
  }

  /** The latest 50 runs, newest first. */
  syncRuns(organizationId: string): Observable<ApiResponse<CatalogSyncRun[]>> {
    return this.http.get<ApiResponse<CatalogSyncRun[]>>(`${this.base}/sync/runs`, { params: new HttpParams().set('organizationId', organizationId) });
  }

  syncRun(id: number): Observable<ApiResponse<CatalogSyncRun>> {
    return this.http.get<ApiResponse<CatalogSyncRun>>(`${this.base}/sync/runs/${id}`);
  }

  suggestions(status: string, page: number, pageSize: number): Observable<ApiResponse<CatalogPage<CatalogSuggestion>>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (status) params = params.set('status', status);
    return this.http.get<ApiResponse<CatalogPage<CatalogSuggestion>>>(`${this.base}/suggestions`, { params });
  }

  suggestedCategories(): Observable<ApiResponse<SuggestedCategory[]>> {
    return this.http.get<ApiResponse<SuggestedCategory[]>>(`${this.base}/suggestions/categories`);
  }

  approveSuggestedCategory(request: ApproveSuggestedCategoryRequest): Observable<ApiResponse<ApproveSuggestedCategoryResult>> {
    return this.http.post<ApiResponse<ApproveSuggestedCategoryResult>>(`${this.base}/suggestions/categories/approve`, request);
  }

  suggestionStats(): Observable<ApiResponse<SuggestionStats>> {
    return this.http.get<ApiResponse<SuggestionStats>>(`${this.base}/suggestions/stats`);
  }

  approve(id: number, catalogCategoryId: number, defaultUomCode: string | null, reviewNote: string | null): Observable<ApiResponse<CatalogProduct>> {
    return this.http.post<ApiResponse<CatalogProduct>>(`${this.base}/suggestions/${id}/approve`, { catalogCategoryId, defaultUomCode, reviewNote });
  }

  reject(id: number, reviewNote: string): Observable<ApiResponse<boolean>> {
    return this.http.post<ApiResponse<boolean>>(`${this.base}/suggestions/${id}/reject`, { reviewNote });
  }

  markDuplicate(id: number, existingCatalogProductId: number): Observable<ApiResponse<boolean>> {
    return this.http.post<ApiResponse<boolean>>(`${this.base}/suggestions/${id}/duplicate`, { existingCatalogProductId });
  }

  ignore(id: number): Observable<ApiResponse<boolean>> {
    return this.http.post<ApiResponse<boolean>>(`${this.base}/suggestions/${id}/ignore`, {});
  }

  bulkApprove(suggestionIds: number[], catalogCategoryId: number): Observable<ApiResponse<BulkSuggestionResult>> {
    return this.http.post<ApiResponse<BulkSuggestionResult>>(`${this.base}/suggestions/bulk-approve`, { suggestionIds, catalogCategoryId });
  }

  bulkReject(suggestionIds: number[], reason: string): Observable<ApiResponse<BulkSuggestionResult>> {
    return this.http.post<ApiResponse<BulkSuggestionResult>>(`${this.base}/suggestions/bulk-reject`, { suggestionIds, reason });
  }
}

@Injectable({ providedIn: 'root' })
export class ProductCatalogService {
  private readonly base = `${environment.apiUrl}/product-catalog`;

  constructor(private http: HttpClient) {}

  /** By name or salt, in every category the organization can see. Nothing is copied by finding it. */
  find(search: string): Observable<ApiResponse<CatalogFound[]>> {
    return this.http.get<ApiResponse<CatalogFound[]>>(`${this.base}/find`, { params: { search } });
  }

  industries(): Observable<ApiResponse<CatalogIndustries>> {
    return this.http.get<ApiResponse<CatalogIndustries>>(`${this.base}/industries`);
  }

  categories(): Observable<ApiResponse<TenantCatalogCategory[]>> {
    return this.http.get<ApiResponse<TenantCatalogCategory[]>>(`${this.base}/categories`);
  }

  /** Paged and searched on the server: a category can hold tens of thousands of products. */
  preview(categoryId: number, search = '', page = 1, pageSize = 100): Observable<ApiResponse<CatalogPreviewPage>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (search) params = params.set('search', search);
    return this.http.get<ApiResponse<CatalogPreviewPage>>(`${this.base}/categories/${categoryId}/products`, { params });
  }

  /** `catalogProductIds` null imports every product of the category that is not imported yet. */
  import(catalogCategoryId: number, catalogProductIds: number[] | null): Observable<ApiResponse<CatalogImportResult>> {
    return this.http.post<ApiResponse<CatalogImportResult>>(`${this.base}/import`, { catalogCategoryId, catalogProductIds });
  }

  history(): Observable<ApiResponse<CatalogImportHistoryRow[]>> {
    return this.http.get<ApiResponse<CatalogImportHistoryRow[]>>(`${this.base}/import-history`);
  }

  settings(): Observable<ApiResponse<{ shareSuggestions: boolean }>> {
    return this.http.get<ApiResponse<{ shareSuggestions: boolean }>>(`${this.base}/settings`);
  }

  saveSettings(shareSuggestions: boolean): Observable<ApiResponse<{ shareSuggestions: boolean }>> {
    return this.http.put<ApiResponse<{ shareSuggestions: boolean }>>(`${this.base}/settings`, { shareSuggestions });
  }
}
